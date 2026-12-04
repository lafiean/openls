using System.Text.Json;
using System.Text.RegularExpressions;

namespace OpenLs.Controller;

public enum CapabilityVerdict { Unknown, Supported, Unsupported }

/// <summary>
/// Engine- and operation-scoped authorization to attempt. It is never an adoption claim.
/// Any missing/unreadable/mismatched input degrades to <see cref="CapabilityVerdict.Unknown"/>,
/// which is non-actuatable exactly like <see cref="CapabilityVerdict.Unsupported"/>.
/// </summary>
public sealed partial class CapabilityGate
{
    private readonly IReadOnlyDictionary<string, CapabilityVerdict> _operations;

    private CapabilityGate(IReadOnlyDictionary<string, CapabilityVerdict> operations,
        string? engineSha256, string? fileVersion, string? captureApi, string? diagnostic)
    {
        _operations = operations;
        EngineSha256 = engineSha256;
        FileVersion = fileVersion;
        CaptureApi = captureApi;
        Diagnostic = diagnostic;
    }

    public string? EngineSha256 { get; }
    public string? FileVersion { get; }
    public string? CaptureApi { get; }
    /// <summary>Non-null when the gate is closed wholesale; also useful for run logs.</summary>
    public string? Diagnostic { get; }
    public bool AnySupported => _operations.Values.Any(v => v == CapabilityVerdict.Supported);

    public static CapabilityGate Empty { get; } = Closed("no-capability-manifest");

    private static CapabilityGate Closed(string diagnostic) =>
        new(new Dictionary<string, CapabilityVerdict>(), null, null, null, diagnostic);

    public CapabilityVerdict Verdict(CapabilityOperation operation) => Verdict(CapabilityOperations.Name(operation));

    public CapabilityVerdict Verdict(string operation) =>
        _operations.TryGetValue(operation, out var verdict) ? verdict : CapabilityVerdict.Unknown;

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    private static partial Regex Sha256Pattern();

    /// <summary>
    /// Loads a manifest and binds it to the currently loaded engine. A hash, version or
    /// capture-API mismatch closes the gate wholesale: capability is engine-scoped.
    /// </summary>
    public static CapabilityGate Load(string? path, string? loadedEngineSha256,
        string? loadedFileVersion, string? loadedCaptureApi, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(path)) { error = "no-capability-manifest"; return Closed(error); }
        if (string.IsNullOrWhiteSpace(loadedEngineSha256) || !Sha256Pattern().IsMatch(loadedEngineSha256))
        { error = "loaded-engine-hash-unavailable"; return Closed(error); }
        if (string.IsNullOrWhiteSpace(loadedCaptureApi))
        { error = "loaded-capture-api-unavailable"; return Closed(error); }
        if (!File.Exists(path))
        { error = "manifest-missing"; return Closed(error); }

        JsonDocument document;
        string text;
        try { text = File.ReadAllText(path); }
        catch (IOException) { error = "manifest-unreadable"; return Closed(error); }
        catch (UnauthorizedAccessException) { error = "manifest-unreadable"; return Closed(error); }
        try { document = JsonDocument.Parse(text); }
        catch (JsonException) { error = "manifest-malformed"; return Closed(error); }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.Number ||
                !schema.TryGetInt32(out int schemaVersion) || schemaVersion != 1)
            { error = "manifest-schema-unsupported"; return Closed(error); }

            if (!root.TryGetProperty("engine", out var engine) || engine.ValueKind != JsonValueKind.Object ||
                !engine.TryGetProperty("sha256", out var hash) || hash.ValueKind != JsonValueKind.String)
            { error = "manifest-engine-missing"; return Closed(error); }

            string sha = hash.GetString() ?? "";
            if (!Sha256Pattern().IsMatch(sha)) { error = "manifest-engine-hash-invalid"; return Closed(error); }
            if (!string.Equals(sha, loadedEngineSha256, StringComparison.OrdinalIgnoreCase))
            { error = "engine-hash-mismatch"; return Closed(error); }

            string? version = engine.TryGetProperty("fileVersion", out var versionElement) &&
                versionElement.ValueKind == JsonValueKind.String ? versionElement.GetString() : null;
            if (version is not null && loadedFileVersion is not null &&
                !string.Equals(version, loadedFileVersion, StringComparison.Ordinal))
            { error = "engine-version-mismatch"; return Closed(error); }

            if (!root.TryGetProperty("captureApi", out var api) || api.ValueKind != JsonValueKind.String)
            { error = "manifest-capture-api-missing"; return Closed(error); }
            string? captureApi = api.GetString()?.Trim().ToLowerInvariant() switch
            {
                "wgc" => "wgc",
                "dxgi" => "dxgi",
                "gdi" => "gdi",
                _ => null
            };
            if (captureApi is null) { error = "manifest-capture-api-invalid"; return Closed(error); }
            if (!string.Equals(captureApi, loadedCaptureApi, StringComparison.OrdinalIgnoreCase))
            { error = "capture-api-mismatch"; return Closed(error); }

            var operations = new Dictionary<string, CapabilityVerdict>(StringComparer.Ordinal);
            if (root.TryGetProperty("operations", out var ops) && ops.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in ops.EnumerateObject())
                {
                    // Any value other than the two explicit verdicts is unknown, and an
                    // unknown value must never be treated as supported.
                    CapabilityVerdict verdict = CapabilityVerdict.Unknown;
                    if (property.Value.ValueKind == JsonValueKind.String)
                    {
                        verdict = property.Value.GetString() switch
                        {
                            "supported" => CapabilityVerdict.Supported,
                            "unsupported" => CapabilityVerdict.Unsupported,
                            _ => CapabilityVerdict.Unknown
                        };
                    }
                    operations[property.Name] = verdict;
                }
            }

            error = null;
            return new CapabilityGate(operations, sha, version, captureApi, null);
        }
    }
}
