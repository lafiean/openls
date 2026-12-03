using OpenLs.Telemetry;

static class DeliveryChecks
{
    // Explicit provisional budget; AtRead has no silent default (R-5).
    private const double ProvisionalAge = .1;

    public static int Run()
    {
        int passed = 0;
        void Check(bool value, string name) { if (!value) throw new Exception(name); passed++; }
        void Throws(Action action) { try { action(); } catch (ArgumentException) { passed++; return; } throw new Exception("invalid delivery options accepted"); }
        var options = new TelemetryOptions(MeasurementDelaySeconds: 1.25);
        foreach (int n in new[] { -1, 1, 9, 1001 }) Throws(() => new DeliveryOptions(ExplicitFlushMilliseconds: n).Validate(options));
        foreach (double n in new[] { double.NaN, double.PositiveInfinity, 0, .01, 2 })
            Throws(() => new DeliveryOptions(MaximumDeliverySeconds: n).Validate(options));
        Throws(() => new DeliveryOptions(DrainMilliseconds: 0).Validate(options));
        Throws(() => new DeliveryOptions(ProvisionalPublishMilliseconds: 101).Validate(options));
        Throws(() => new DeliveryOptions(BufferKilobytes: 65).Validate(options));
        // R-6: explicit flushing is primary; the automatic timer is a fallback. The
        // documented Windows comparison runs automatic-only (`--flush-ms 0`); that is
        // a supported confirmed-only diagnostic configuration and must not require the
        // provisional tolerance to cover the one-second automatic period.
        new DeliveryOptions(ExplicitFlushMilliseconds: 0).Validate(options); passed++;
        new DeliveryOptions(ExplicitFlushMilliseconds: 0, BufferKilobytes: 4).Validate(options); passed++;
        new DeliveryOptions(ExplicitFlushMilliseconds: 0, DrainMilliseconds: 100, ProvisionalPublishMilliseconds: 100)
            .Validate(options); passed++;
        new DeliveryOptions(ExplicitFlushMilliseconds: 1000).Validate(options); passed++;
        // R-3/D-036: the 100 ms provisional tolerance is independent of the 1.25 s holdback.
        new DeliveryOptions(MaximumDeliverySeconds: .1).Validate(options); passed++;
        // Every documented flush/buffer/confirmed-delay comparison is accepted.
        foreach (int flush in new[] { 0, 10, 20, 50, 100 })
            foreach (int buffer in new[] { 4, 16, 32, 64 })
            {
                new DeliveryOptions(ExplicitFlushMilliseconds: flush, BufferKilobytes: buffer)
                    .Validate(new TelemetryOptions(MeasurementDelaySeconds: 1.25)); passed++;
            }

        var clock = new DeliveryClock();
        TargetIdentity Target(long gen) => new(gen, gen, new(10, 100), new(20, 200));
        DeliveryMeasurements Make(int capacity = 32768, PipelineDiagnostics? diagnostics = null)
        {
            clock.Now = 0;
            var p = new DeliveryMeasurements(clock, options with { HistoryCapacity = capacity }, diagnostics: diagnostics);
            p.Begin(Target(1)); return p;
        }
        void Feed(DeliveryMeasurements p, int from, int to)
        {
            for (int ms = from + 1; ms <= to; ms++)
            {
                clock.Now = ms * 1000L;
                p.LossChecked(clock.Now);
                if (ms % 10 == 0) p.Add(new(1, PresentStream.Native, clock.Now, clock.Now));
                if (ms % 25 == 0) p.Publish(ms % 100 == 0);
            }
        }
        var p = Make(); Feed(p, 0, 2000);
        var s = p.Publish();
        Check(s.Provisional?.Native.PresentsPerSecond == 100, "immediate fast rate");
        Check(s.Provisional!.Confidence == MeasurementConfidence.Provisional, "fast telemetry claimed confirmation");
        Check(s.Short.Native.PresentsPerSecond == 100 && s.MeasurementTimestamp == 750_000, "confirmed delayed endpoint");
        Check(s.Provisional.Output.Status == ProvisionalStatus.Unsupported, "missing output attributed");
        var retained = s;
        clock.Now = 2_100_001;
        var read = TelemetryFreshness.AtRead(s, clock, 2, ProvisionalAge);
        Check(read.Provisional!.Native.PresentsPerSecond == null, "fast publication stall accepted");
        Check(retained.Provisional.Native.PresentsPerSecond == 100, "fast read mutated snapshot");
        Check(read.Short.Native.PresentsPerSecond == 100, "fast expiry changed confirmed freshness");
        clock.Now = 2_020_000;
        var oldQuery = s with { Provisional = s.Provisional with { LossCheckAgeSeconds = .09 } };
        Check(TelemetryFreshness.AtRead(oldQuery, clock, 2, ProvisionalAge).Provisional!.Native.PresentsPerSecond == null,
            "loss-check age frozen at read");
        Check(TelemetryFreshness.AtRead(s with { MeasurementTimestamp = s.Timestamp + 1 }, clock, 2, ProvisionalAge)
            .Provisional!.Native.Status == ProvisionalStatus.Fault, "confirmed clock fault left fast rate available");

        foreach (int deliveryMs in new[] { 0, 20, 80, 250, 1000 })
        {
            p = Make();
            var scheduled = new List<(int Arrival, int Event)>();
            for (int ms = 10; ms <= 6000; ms += 10)
                if (ms < 2000 || ms >= 4000 || ms % 50 == 0)
                    scheduled.Add(((ms + deliveryMs + 19) / 20 * 20, ms));
            int next = 0, lastConfirmed = 0;
            int? firstDrop = null, firstRecovery = null, confirmedDrop = null;
            bool uncertainSeen = false;
            for (int ms = 1; ms <= 6000; ms++)
            {
                clock.Now = ms * 1000L;
                while (next < scheduled.Count && scheduled[next].Arrival <= ms)
                {
                    var e = scheduled[next++];
                    p.Add(new(1, PresentStream.Native, e.Event * 1000L, clock.Now));
                }
                if (ms % 20 == 0) p.LossChecked(clock.Now);
                if (ms % 25 != 0) continue;
                bool confirmed = ms - lastConfirmed >= 100;
                s = p.Publish(confirmed);
                if (confirmed) lastConfirmed = ms;
                var fast = s.Provisional!;
                Check(s.Health == TelemetryHealth.Running, "delivery simulation invalidated confirmed epoch");
                if (ms >= 2000 && ms < 4000 && fast.Native.PresentsPerSecond < 50) firstDrop ??= ms - 2000;
                // An uncorrected provisional count has an undelivered tail. Recovery must
                // use confirmation; here only check return toward its delivered baseline.
                double recoveryFloor = deliveryMs > 20 ? 60 : 90;
                if (ms >= 4000 && fast.Native.PresentsPerSecond >= recoveryFloor) firstRecovery ??= ms - 4000;
                if (ms >= 2000 && ms < 4000 && s.Short.Native.PresentsPerSecond < 50) confirmedDrop ??= ms - 2000;
                uncertainSeen |= fast.Native.Status == ProvisionalStatus.DeliveryUncertain;
            }
            if (deliveryMs <= 80)
            {
                Check(firstDrop is <= 250, "protective simulated drop exceeded target");
                Check(firstRecovery is <= 400, "simulated recovery hidden");
            }
            else Check(firstDrop == null && uncertainSeen, "delayed delivery supplied a misleading fast rate");
            Check(confirmedDrop is >= 1250 || deliveryMs == 1000, "confirmed stream silently became fast");
            Check(s.Short.Native.PresentsPerSecond == 100, "confirmed recovery");
            Console.WriteLine($"SIMULATION delivery={deliveryMs}ms burst=20ms fast-below50={firstDrop?.ToString() ?? "unavailable"}ms return-toward-baseline={firstRecovery?.ToString() ?? "unavailable"}ms confirmed-below50={confirmedDrop?.ToString() ?? "unavailable"}ms");
        }

        // A 50ms dip remains visible at a lower magnitude; recovery is not a policy decision here.
        p = Make(); Feed(p, 0, 2000);
        for (int ms = 2001; ms <= 2050; ms++) { clock.Now = ms * 1000L; p.LossChecked(clock.Now); if (ms % 25 == 0) p.Publish(false); }
        Check(p.Latest.Provisional!.Native.PresentsPerSecond == 80, "short dip lost");
        Feed(p, 2050, 2350); Check(p.Publish().Provisional!.Native.PresentsPerSecond == 100, "dip recovery");

        p = Make(); clock.Now = 100_000; p.LossChecked(clock.Now);
        p.Add(new(1, PresentStream.Native, 90_000, 100_000));
        p.Add(new(1, PresentStream.Native, 80_000, 100_000));
        Check(p.Publish().Provisional!.ReorderedEvents == 1 && p.Latest.Health == TelemetryHealth.Running, "bounded reordering not accepted");
        for (int ms = 125; ms <= 1500; ms += 25) { clock.Now = ms * 1000L; p.LossChecked(clock.Now); p.Publish(); }
        Check(p.Latest.Health == TelemetryHealth.Running && p.Latest.Short.Native.Samples == 2, "reordered confirmation incorrect");
        clock.Now = 1_510_000; p.Add(new(1, PresentStream.Native, 100_000, clock.Now));
        Check(p.Latest.Health == TelemetryHealth.EventLoss && p.Latest.Provisional!.LateEvents == 1, "late confirmation revised silently");

        p = Make(); clock.Now = 100_000;
        p.Add(new(1, PresentStream.Native, 80_000, clock.Now));
        p.Add(new(1, PresentStream.Native, 80_000, clock.Now));
        Check(p.Latest.Health == TelemetryHealth.EventLoss && p.Latest.Provisional!.AmbiguousEvents == 1, "duplicate ambiguity counted twice");
        p = Make(); clock.Now = 100_000; p.Add(new(1, PresentStream.Native, 100_001, clock.Now));
        Check(p.Latest.Health == TelemetryHealth.ClockError, "future event accepted");
        p = Make(); Feed(p, 0, 2000); clock.Now--;
        Check(p.Publish().Health == TelemetryHealth.ClockError, "pipeline clock reversal");

        p = Make(); Feed(p, 0, 2000);
        clock.Now = 2_500_000; p.LossChecked(clock.Now);
        Check(p.Publish().Provisional!.Native.Status == ProvisionalStatus.DeliveryUncertain, "scheduling stall supplied zero");
        Feed(p, 2500, 2800);
        Check(p.Latest.Provisional!.Native.Status == ProvisionalStatus.Available, "stall never recovered after fresh full window");
        clock.Now = 2_950_000; p.Add(new(1, PresentStream.Native, clock.Now, clock.Now));
        Check(p.Publish(false).Provisional!.Native.Status == ProvisionalStatus.DeliveryUncertain, "stale loss query accepted");
        p.LossChecked(clock.Now);
        Check(p.Publish(false, queueBacklog: true).Provisional!.Native.Status == ProvisionalStatus.DeliveryUncertain, "queue backlog accepted");

        var queue = new PresentEventQueue(16); p = Make(); clock.Now = 100_000;
        for (int i = 0; i < 32; i++) queue.TryWrite(new(1, PresentStream.Native, i + 1, 100_000));
        Check(queue.Count == 16 && queue.Dropped == 16, "queue saturation accounting");
        p.ReportLoss(queue.Dropped);
        while (queue.TryRead(out var e)) p.Add(e);
        Check(p.Publish().Provisional!.Native.PresentsPerSecond == null && p.Latest.Health == TelemetryHealth.EventLoss, "queue loss fast rate");
        p = Make(16); clock.Now = 100_000;
        for (int i = 1; i <= 17; i++) p.Add(new(1, PresentStream.Native, i * 1000, clock.Now));
        Check(p.Latest.Health == TelemetryHealth.EventLoss && p.Latest.Provisional!.PendingEvents <= 32, "pending storage unbounded");

        p = Make(); Feed(p, 0, 2000); p.SetHealth(TelemetryHealth.TraceFailure);
        Check(p.Latest.Provisional!.Native.Status == ProvisionalStatus.Fault && p.Latest.Short.Native.PresentsPerSecond == null, "trace failure became zero");
        p.SetHealth(TelemetryHealth.Running);
        Check(p.Latest.Health == TelemetryHealth.TraceFailure, "trace failure recovered in same epoch");

        // R-7: health/loss publications must drain eligible records to one frozen
        // endpoint before publishing. Latching first would strand them behind the
        // advanced endpoint and later count them as loss.
        void FeedFast(DeliveryMeasurements target, int toMs)
        {
            for (int t = 1; t <= toMs; t++)
            {
                clock.Now = t * 1000L;
                target.LossChecked(clock.Now);
                if (t % 10 == 0) target.Add(new(1, PresentStream.Native, clock.Now, clock.Now));
                if (t % 100 == 0) target.Publish();
            }
        }
        clock.Now = 0;
        var health = new DeliveryMeasurements(clock, new TelemetryOptions());
        health.Begin(Target(1));
        FeedFast(health, 1900);
        clock.Now = 2_000_000;
        health.Add(new(1, PresentStream.Native, 1_950_000, clock.Now));
        Check(health.Publish(confirmed: false).Provisional!.PendingEvents == 1,
            "eligible record not pending before health publication");
        health.SetHealth(TelemetryHealth.TraceFailure);
        Check(health.Latest.Health == TelemetryHealth.TraceFailure, "health latch lost");
        Check(health.Latest.Provisional!.PendingEvents == 0, "health publication stranded a pending record");
        Check(health.Latest.Provisional.LateEvents == 0, "health publication converted a pending record into loss");
        Check(health.Latest.MeasurementTimestamp == 2_000_000 && health.Latest.Short.Native.Samples == 16,
            "health publication did not publish its drained endpoint");
        clock.Now = 0;
        var reversal = new DeliveryMeasurements(clock, new TelemetryOptions());
        reversal.Begin(Target(1));
        FeedFast(reversal, 1500);
        clock.Now = 1_000_000;
        reversal.Add(new(1, PresentStream.Native, 1_400_000, 1_500_000));
        Check(reversal.Publish().Health == TelemetryHealth.ClockError, "clock reversal not latched");
        Check(reversal.Latest.MeasurementTimestamp == 1_500_000, "clock fault advanced the confirmed endpoint");
        clock.Now = 0;
        var lossReport = new DeliveryMeasurements(clock, new TelemetryOptions());
        lossReport.Begin(Target(1));
        FeedFast(lossReport, 1900);
        clock.Now = 2_000_000;
        lossReport.Add(new(1, PresentStream.Native, 1_950_000, clock.Now));
        Check(lossReport.Publish(confirmed: false).Provisional!.PendingEvents == 1,
            "eligible record not pending before loss publication");
        lossReport.ReportLoss(3, 1);
        Check(lossReport.Latest.Health == TelemetryHealth.EventLoss &&
            lossReport.Latest.Provisional!.PendingEvents == 0 && lossReport.Latest.Provisional.LateEvents == 0,
            "loss report stranded a pending record");
        p.Begin(Target(2)); clock.Now += 1000;
        p.Add(new(1, PresentStream.Native, clock.Now, clock.Now));
        Check(p.Publish().Provisional!.PendingEvents == 0, "old generation accepted");
        p.Add(new(2, PresentStream.Native, 1000, clock.Now));
        Check(p.Publish().Provisional!.PendingEvents == 0, "pre-binding event accepted");
        p.Stop(); Check(p.Latest.Target == null && p.Latest.Provisional!.Native.PresentsPerSecond == null, "stop fast invalidation");

        // Review correction: automatic-only delivery is a confirmed-only diagnostic mode.
        // It is accepted, but the fast view never claims a rate (the 100 ms tolerance
        // cannot be met by a one-second automatic flush) and its tolerance is not widened.
        clock.Now = 0;
        var automatic = new DeliveryMeasurements(clock, new TelemetryOptions(),
            new DeliveryOptions(ExplicitFlushMilliseconds: 0));
        automatic.Begin(Target(1));
        for (int t = 1; t <= 2000; t++)
        {
            clock.Now = t * 1000L;
            automatic.LossChecked(clock.Now);
            if (t % 10 == 0) automatic.Add(new(1, PresentStream.Native, clock.Now, clock.Now));
            if (t % 100 == 0) automatic.Publish();
        }
        var automaticSnapshot = automatic.Latest;
        Check(!new DeliveryOptions(ExplicitFlushMilliseconds: 0).ExplicitFlushingEnabled &&
            new DeliveryOptions().ExplicitFlushingEnabled, "flush ownership flag wrong");
        Check(automaticSnapshot.Provisional!.Native.Status == ProvisionalStatus.AutomaticOnly,
            "automatic-only delivery claimed a provisional mode");
        Check(automaticSnapshot.Provisional.Confidence == MeasurementConfidence.Unavailable &&
            automaticSnapshot.Provisional.Native.PresentsPerSecond == null, "automatic-only delivery published a fast rate");
        Check(TelemetryFreshness.AtRead(automaticSnapshot, clock, 2, ProvisionalAge)
            .Provisional!.Native.PresentsPerSecond == null, "automatic-only read exposed a fast rate");
        Check(automaticSnapshot.Short.Native.PresentsPerSecond == 100 &&
            automaticSnapshot.Short.Native.Validity == MeasurementValidity.Valid,
            "automatic-only confirmed measurement unavailable");

        // Simulated 1000 seconds: steady retained/pending storage and zero normal event allocations.
        p = Make(); Feed(p, 0, 2000);
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 1; i <= 1000; i++)
        {
            clock.Now += 1000; p.Add(new(1, PresentStream.Native, clock.Now, clock.Now));
        }
        Check(GC.GetAllocatedBytesForCurrentThread() == bytes, "normal dual-path Add allocated");
        for (int ms = 3001; ms <= 1_000_000; ms++)
        {
            clock.Now = ms * 1000L; p.LossChecked(clock.Now);
            p.Add(new(1, PresentStream.Native, clock.Now, clock.Now));
            if (ms % 25 == 0) p.Publish(ms % 100 == 0);
        }
        s = p.Publish();
        Check(s.Health == TelemetryHealth.Running && s.RetainedEvents <= 10000 && s.Provisional!.PendingEvents <= 1500,
            "long-run storage/loss");

        var diag = new PipelineDiagnostics(clock.Frequency, 16);
        for (int i = 1; i <= 1000; i++) diag.EventToCallback.Record(i * 1000L);
        var stats = diag.EventToCallback.Read();
        Check(stats.MedianUpperMs == 500 && stats.P95UpperMs == 950 && stats.P99UpperMs == 990 && stats.MaximumMs == 1000, "diagnostic percentiles");
        diag.FlushDuration.Record(11_000_000);
        Check(diag.FlushDuration.Read().OverflowAbove10Seconds == 1 && diag.FlushDuration.Read().P99UpperMs == null, "histogram overflow claimed precision");
        var boundaryHistogram = new LatencyHistogram(clock.Frequency);
        boundaryHistogram.Record(9_999_001); boundaryHistogram.Record(10_000_000);
        Check(boundaryHistogram.Read().OverflowAbove10Seconds == 0, "histogram overflow before 10 seconds");
        diag.CallbackToQueue.Record(1);
        Check(diag.CallbackToQueue.Read().P99UpperMs == null, "insufficient percentile evidence");
        for (int i = 0; i < 17; i++) diag.Consumed(i);
        diag.Published(1000);
        Check(diag.DiagnosticDrops == 1 && diag.ConsumedToProvisional.Read().Count == 16, "diagnostic queue bound");
        Throws(() => new LatencyHistogram(0));
        p = Make(diagnostics: new PipelineDiagnostics(clock.Frequency, 8192));
        Feed(p, 0, 2000);
        bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            clock.Now += 1000;
            p.Add(new(1, PresentStream.Native, clock.Now, clock.Now));
        }
        Check(GC.GetAllocatedBytesForCurrentThread() == bytes, "instrumented normal Add allocated");

        // Unlike a fixed FakeClock, real QPC advances during Add/Publish itself. The
        // confirmed endpoint must stay at exactly the horizon already drained.
        var advancing = new AdvancingClock();
        var live = new DeliveryMeasurements(advancing, options);
        live.Begin(Target(1));
        for (int i = 0; i < 2000; i++)
        {
            advancing.Now += 1000;
            long timestamp = advancing.Timestamp;
            live.Add(new(1, PresentStream.Native, timestamp, timestamp));
            live.LossChecked(advancing.Timestamp);
            if (i % 25 == 0) Check(live.Publish().Health == TelemetryHealth.Running, "clock advance stranded pending event");
        }
        Check(live.Latest.Short.Native.PresentsPerSecond > 0, "advancing-clock confirmation missing");
        diag.ObserveRead(live.Latest, advancing.Now);
        diag.ObserveRead(live.Latest with { PublishedTimestamp = 1, Provisional = null }, advancing.Now);
        diag.ObserveRead(live.Latest, advancing.Now);
        Check(diag.ConfirmedPublicationToRead.Read().Count == 1 && diag.ProvisionalPublicationToRead.Read().Count == 1,
            "old concurrent read renewed publication diagnostics");
        var trial = new ResponseTrial(1000, true, 50, 1000);
        trial.Observe(950, 950, 100, true);
        trial.Observe(1100, 900, 20, true);
        Check(trial.ResponseTicks == null, "pre-step endpoint credited as step response");
        trial.Observe(1150, 1100, 20, true);
        Check(trial.ResponseTicks == 150, "diagnostic response time");
        trial = new ResponseTrial(1000, true, 50, 1000);
        trial.Observe(950, 950, 40, true); trial.Observe(1050, 1050, 20, true);
        Check(trial.Eligible == false && trial.ResponseTicks == null, "already crossed baseline credited");
        trial = new ResponseTrial(1000, false, 90, 1000);
        trial.Observe(950, 950, 20, true); trial.Observe(1050, 1050, 100, false);
        Check(trial.ResponseTicks == null, "invalid recovery observation credited");
        trial.Observe(1100, 1100, 100, true);
        Check(trial.ResponseTicks == 100, "recovery response");
        trial = new ResponseTrial(1000, true, 50, 1000);
        trial.Observe(800, 800, 100, true); trial.Observe(1100, 1100, 20, true);
        Check(trial.Eligible == false, "old baseline credited");
        Throws(() => new ResponseTrial(1, true, double.NaN, 1000));
        return passed;
    }
    private sealed class DeliveryClock : IMonotonicClock
    {
        public long Now;
        public long Frequency => 1_000_000;
        public long Timestamp => Now;
    }
    private sealed class AdvancingClock : IMonotonicClock
    {
        public long Now;
        public long Frequency => 1_000_000;
        public long Timestamp => Now += 100;
    }
}
