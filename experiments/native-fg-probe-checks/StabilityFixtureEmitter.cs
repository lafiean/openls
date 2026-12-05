using System.Text.Json;

namespace NativeFgProbe;

// Produces C11 restart-stability sample records through the real classifier and
// the shared journal serializer. The PowerShell producer-to-reader check splices
// these records into the full restart fixture and runs Get-ProbeJournalStats, so
// a hand-authored fixture cannot mask a producer label regression.
internal static class StabilityFixtureEmitter
{
    public static IReadOnlyList<string> EmitSamples(string templatePath)
    {
        long frequency = 0;
        int? step = null;
        long restartReturnedQpc = 0;
        long deadlineQpc = 0;
        WindowObservation? target = null;
        WindowObservation? originalTarget = null;
        WindowObservation? foreground = null;
        WindowObservation? engineForeground = null;
        long beforeSequence = 0;
        long watermark = 0;
        CallbackObservation? latest = null;
        var tail = new List<CallbackObservation>();

        foreach (string line in File.ReadLines(templatePath))
        {
            using var document = JsonDocument.Parse(line);
            JsonElement root = document.RootElement;
            if (!root.TryGetProperty("kind", out JsonElement kindElement)) continue;
            string kind = kindElement.GetString() ?? "";
            if (!root.TryGetProperty("data", out JsonElement data)) continue;
            if (kind == "session")
            {
                frequency = (long)data.GetProperty("frequency").GetDouble();
                continue;
            }
            if (kind != "restart_stability_sample" || step is not null) continue;
            string code = data.GetProperty("code").GetString() ?? "";
            if (code != "stability-pending" && code != "stability-confirmed") continue;
            step = data.GetProperty("step").GetInt32();
            restartReturnedQpc = data.GetProperty("restartReturnedQpc").GetInt64();
            deadlineQpc = data.GetProperty("deadlineQpc").GetInt64();
            target = ReadWindow(data.GetProperty("target"));
            originalTarget = ReadWindow(data.GetProperty("originalTarget"));
            foreground = ReadWindow(data.GetProperty("foreground"));
            engineForeground = ReadWindow(data.GetProperty("engineForeground"));
            beforeSequence = data.GetProperty("beforeSequence").GetInt64();
            watermark = data.GetProperty("watermark").GetInt64();
            latest = ReadCallback(data.GetProperty("callback"));
            foreach (JsonElement entry in data.GetProperty("tail").EnumerateArray())
                tail.Add(ReadCallback(entry));
        }

        if (step is null || target is null || originalTarget is null || foreground is null ||
            engineForeground is null || latest is null || frequency <= 0 || tail.Count == 0)
            throw new InvalidOperationException("The template has no complete accepted stability sample.");

        var observation = new FocusObservation(
            target.Pid, foreground.Pid, 0, target, foreground, engineForeground, null, latest);
        long minimumSeparation = RestartStabilityObservation.MinimumSeparationQpc(frequency);
        long interval = frequency * RestartStabilityObservation.SampleMilliseconds / 1000;
        long firstStart = restartReturnedQpc + frequency / 1000;
        long intervalLength = Math.Max(1, frequency / 10000);
        long lastEnd = firstStart + interval * (RestartStabilityObservation.RequiredSamples - 1) + intervalLength;
        if (lastEnd >= deadlineQpc)
            throw new InvalidOperationException("The template deadline cannot hold the required samples.");
        // The native restart start precedes both the returned call and the fresh
        // callback; derive it so the fixture's retained tail stays ordered.
        long callStarted = Math.Max(1, Math.Min(restartReturnedQpc, tail[0].Qpc) - frequency / 1000);

        var state = RestartStabilityState.Initial;
        var lines = new List<string>();
        for (int index = 0; index < RestartStabilityObservation.RequiredSamples; index++)
        {
            long start = firstStart + interval * index;
            long end = start + intervalLength;
            RestartStabilityStep decision = RestartStabilityObservation.Evaluate(
                state, observation, originalTarget, tail, beforeSequence, watermark,
                callStarted, start, end, deadlineQpc, 0, false, true, minimumSeparation);
            state = decision.State;
            lines.Add(RestartStabilityJournal.Serialize(RestartStabilityJournal.Record(
                "restart_stability_sample", RestartStabilityJournal.Sample(
                    step.Value, index + 1, start, end, restartReturnedQpc, deadlineQpc,
                    (end - restartReturnedQpc) * 1000.0 / frequency, decision, state, observation,
                    originalTarget, beforeSequence, watermark, latest, tail, 0, 0, 0, false, 0), 0)));
        }
        if (state.ConsecutiveSamples != RestartStabilityObservation.RequiredSamples)
            throw new InvalidOperationException(
                $"The producer emitted {state.ConsecutiveSamples} consecutive samples; the fixture is not representative.");
        return lines;
    }

    private static WindowObservation ReadWindow(JsonElement element) => new(
        element.GetProperty("hwnd").GetInt64(), element.GetProperty("pid").GetInt32(),
        element.GetProperty("isWindow").GetBoolean(), element.GetProperty("isVisible").GetBoolean(),
        element.GetProperty("rootHwnd").GetInt64(), element.GetProperty("rootOwnerHwnd").GetInt64(),
        element.GetProperty("className").GetString() ?? "");

    private static CallbackObservation ReadCallback(JsonElement element) => new(
        element.GetProperty("status").ValueKind == JsonValueKind.Null
            ? null : element.GetProperty("status").GetInt32(),
        element.GetProperty("error").ValueKind == JsonValueKind.Null
            ? null : element.GetProperty("error").GetInt32(),
        element.GetProperty("hwnd").GetInt64(),
        element.TryGetProperty("ageMs", out JsonElement age) ? (long)age.GetDouble() : 0,
        element.GetProperty("qpc").GetInt64(), element.GetProperty("sequence").GetInt64());
}
