using OpenLs.Policy;

namespace OpenLs.Controller;

/// <summary>Policy-owned frame-generation intent. Bypass is a desired state, not a native operation.</summary>
public sealed record FgDesired(
    bool Generate, int FrameGeneration, int Lsfg2Mode, int Lsfg3Mode,
    float Multiplier, float Target, int FlowScale, int Size)
{
    public static FgDesired Bypass { get; } = new(false, 0, 0, 0, 2f, 144f, 50, 0);
}

/// <summary>
/// Immutable, validated projection of the legacy profile
/// (openls/Profile.cs at 598f3b9). It is a value object, not a native contract: the
/// production actuator rebuilds a <c>Profile</c> from it and submits through
/// <c>Profile.Apply</c>, so argument order and marshaling stay in one place.
/// Only the FG-relevant fields are controller-owned; every other field is user-owned
/// and is carried through unchanged.
/// </summary>
public sealed record ProfileSnapshot
{
    // User-owned (never rewritten by the controller).
    public int ScalingMode { get; init; }
    public int ScalingFitMode { get; init; }
    public float ScaleFactor { get; init; } = 1.5f;
    public bool ResizeBeforeScaling { get; init; }
    public int ScalingType { get; init; }
    public int FsrType { get; init; }
    public int Ls1Type { get; init; }
    public int LsfgFlowScale { get; init; } = 50;
    public int LsfgSize { get; init; }
    public int Anime4kType { get; init; }
    public int Sharpness { get; init; } = 4;
    public int Ls1Sharpness { get; init; } = 1;
    public bool Vrs { get; init; }
    public bool ClipCursor { get; init; } = true;
    public bool AdjustCursorSpeed { get; init; }
    public bool HideCursor { get; init; }
    public bool ScaleCursor { get; init; }
    public int SyncMode { get; init; } = 1;
    public int MaxFrameLatency { get; init; } = 3;
    public bool Gsync { get; init; } = true;
    public bool Hdr { get; init; }
    public int CaptureApi { get; init; } = 1;
    public int QueueTarget { get; init; } = 1;
    public bool DrawFps { get; init; } = true;
    public int GpuId { get; init; }
    public int DisplayId { get; init; }
    public int CropLeft { get; init; }
    public int CropTop { get; init; }
    public int CropRight { get; init; }
    public int CropBottom { get; init; }
    public bool MultiDisplayMode { get; init; }
    public int SetupPhase { get; init; } // Q-007 unresolved: must stay 0.

    // Controller-owned FG intent (the only fields WithFg writes).
    public int FrameGeneration { get; init; } = 1;
    public int Lsfg2Mode { get; init; }
    public int Lsfg3Mode { get; init; }
    public float Lsfg3Multiplier { get; init; } = 2f;
    public float Lsfg3Target { get; init; } = 144f;

    /// <summary>Mirror of the derivation in openls/Profile.Apply (source-verified).</summary>
    public int DerivedSubtype => ScalingType switch { 2 => FsrType, 1 => Ls1Type, 6 => Anime4kType, _ => 0 };
    public int DerivedSharpness => ScalingType == 1 ? Ls1Sharpness : Sharpness;
    public int DerivedFgMode => FrameGeneration == 1 ? Lsfg3Mode : Lsfg2Mode;

    /// <summary>
    /// Diagnostic projection only. Production must rebuild a legacy <c>Profile</c> and
    /// call <c>Profile.Apply</c> so the 33-argument order exists in exactly one place.
    /// </summary>
    public NativeArguments ToNativeArguments() => new(
        ScalingMode, ScalingFitMode, ScalingType, DerivedSubtype,
        ScaleFactor, ResizeBeforeScaling,
        DerivedSharpness, Vrs,
        FrameGeneration, LsfgSize, DerivedFgMode,
        Lsfg3Multiplier, Lsfg3Target, LsfgFlowScale,
        ClipCursor, AdjustCursorSpeed, HideCursor, ScaleCursor,
        SyncMode, MaxFrameLatency, Gsync, Hdr,
        CaptureApi, QueueTarget, DrawFps,
        GpuId, DisplayId,
        CropLeft, CropTop, CropRight, CropBottom,
        MultiDisplayMode, SetupPhase);

    /// <summary>FG-relevant structural equality (DESIGN §6). Non-FG fields never participate.</summary>
    public bool FgRelevantEquals(ProfileSnapshot other) =>
        FrameGeneration == other.FrameGeneration && Lsfg3Mode == other.Lsfg3Mode &&
        Lsfg2Mode == other.Lsfg2Mode && Lsfg3Multiplier.Equals(other.Lsfg3Multiplier) &&
        Lsfg3Target.Equals(other.Lsfg3Target) && LsfgFlowScale == other.LsfgFlowScale &&
        LsfgSize == other.LsfgSize;

    /// <summary>True when the multiplier is not an integer value.</summary>
    public bool RequiresFractionalMultiplier =>
        Math.Abs(Lsfg3Multiplier - MathF.Round(Lsfg3Multiplier)) > 1e-6f;

    /// <summary>
    /// Bypass is unrepresentable without FrameGeneration=0; the remaining FG fields are
    /// left at their user-owned values because they are inert while generation is off.
    /// A generating intent writes only the controller-owned FG fields.
    /// </summary>
    public ProfileSnapshot WithFg(FgDesired desired) => desired.Generate
        ? this with
        {
            FrameGeneration = desired.FrameGeneration,
            Lsfg2Mode = desired.Lsfg2Mode,
            Lsfg3Mode = desired.Lsfg3Mode,
            Lsfg3Multiplier = desired.Multiplier,
            Lsfg3Target = desired.Target,
            LsfgFlowScale = desired.FlowScale,
            LsfgSize = desired.Size
        }
        : this with { FrameGeneration = 0 };

    /// <summary>
    /// Complete structural validation. Ranges are only those documented by the source
    /// or the policy (multiplier/target); everything else is a positivity/integer/enum
    /// sanity check whose native acceptance is unverified and must not be claimed.
    /// </summary>
    public void Validate()
    {
        static bool Range(float v, float min, float max) => float.IsFinite(v) && v >= min && v <= max;
        static void Enum(int value, int max, string name)
        {
            if (value < 0 || value > max)
                throw new ArgumentOutOfRangeException(name, "Profile value outside the documented enum.");
        }
        Enum(ScalingMode, 1, nameof(ScalingMode));
        Enum(ScalingFitMode, 1, nameof(ScalingFitMode));
        Enum(ScalingType, 10, nameof(ScalingType));
        Enum(FsrType, 1, nameof(FsrType));
        Enum(Ls1Type, 1, nameof(Ls1Type));
        Enum(Anime4kType, 4, nameof(Anime4kType));
        Enum(Lsfg2Mode, 2, nameof(Lsfg2Mode));
        Enum(Lsfg3Mode, 1, nameof(Lsfg3Mode));
        Enum(LsfgSize, 1, nameof(LsfgSize));
        Enum(FrameGeneration, 5, nameof(FrameGeneration));
        Enum(SyncMode, 5, nameof(SyncMode));
        Enum(CaptureApi, 2, nameof(CaptureApi));
        if (!float.IsFinite(ScaleFactor) || ScaleFactor <= 0)
            throw new ArgumentOutOfRangeException(nameof(ScaleFactor), "Scale factor must be finite and positive.");
        // PolicySettings documents the maximum effective multiplier range 1..10. That is
        // the policy's abstract cap domain, not a verified native accepted-value list.
        if (FrameGeneration == 1 && !Range(Lsfg3Multiplier, 1, 10))
            throw new ArgumentOutOfRangeException(nameof(Lsfg3Multiplier), "LSFG3 multiplier outside the policy-documented 1..10 domain.");
        if (!float.IsFinite(Lsfg3Multiplier) || Lsfg3Multiplier < 0)
            throw new ArgumentOutOfRangeException(nameof(Lsfg3Multiplier), "Multiplier must be finite and non-negative.");
        if (!Range(Lsfg3Target, 1, 1000))
            throw new ArgumentOutOfRangeException(nameof(Lsfg3Target), "Target outside the policy-documented 1..1000 domain.");
        if (LsfgFlowScale < 0) throw new ArgumentOutOfRangeException(nameof(LsfgFlowScale));
        if (Sharpness < 0 || Ls1Sharpness < 0) throw new ArgumentOutOfRangeException(nameof(Sharpness));
        if (MaxFrameLatency < 0) throw new ArgumentOutOfRangeException(nameof(MaxFrameLatency));
        if (QueueTarget < 0) throw new ArgumentOutOfRangeException(nameof(QueueTarget));
        if (GpuId < 0 || DisplayId < 0) throw new ArgumentOutOfRangeException(nameof(GpuId));
        if (CropLeft < 0 || CropTop < 0 || CropRight < 0 || CropBottom < 0)
            throw new ArgumentOutOfRangeException(nameof(CropLeft), "Crop offsets must be non-negative.");
        if (SetupPhase != 0)
            throw new ArgumentOutOfRangeException(nameof(SetupPhase), "Q-007 is unresolved; setupPhase must stay 0.");
    }

    public sealed record SnapshotCheck(bool Ok, string? Reason);
    public static readonly SnapshotCheck Accepted = new(true, null);

    /// <summary>
    /// Capability-scoped check. A fractional multiplier is structurally valid but is only
    /// actuatable when the manifest records fractional acceptance. Multiplier one is
    /// never used to generate: it is unverified bypass semantics (Q-005).
    /// </summary>
    public SnapshotCheck ValidateCapability(CapabilityGate gate)
    {
        ArgumentNullException.ThrowIfNull(gate);
        if (FrameGeneration == 0) return Accepted;
        if (Lsfg3Multiplier <= 1f + 1e-6f)
            return new(false, "multiplier-one-unverified");
        if (RequiresFractionalMultiplier && gate.Verdict(CapabilityOperation.MultiplierFractional) != CapabilityVerdict.Supported)
            return new(false, "fractional-multiplier-unsupported");
        return Accepted;
    }

    /// <summary>Deterministic identity digest (FNV-1a over every native argument).</summary>
    public ulong Digest()
    {
        ulong hash = 14695981039346656037UL;
        void Mix(ulong value)
        {
            for (int i = 0; i < 8; i++)
            {
                hash ^= (value >> (i * 8)) & 0xFF;
                hash *= 1099511628211UL;
            }
        }
        void MixInt(int v) => Mix(unchecked((ulong)(uint)v));
        void MixBool(bool v) => Mix(v ? 1UL : 0UL);
        void MixFloat(float v) => Mix(BitConverter.SingleToUInt32Bits(v));

        var a = ToNativeArguments();
        MixInt(a.ScalingMode); MixInt(a.ScalingFitMode); MixInt(a.ScalingType); MixInt(a.Subtype);
        MixFloat(a.ScaleFactor); MixBool(a.ResizeBeforeScaling); MixInt(a.Sharpness); MixBool(a.Vrs);
        MixInt(a.FrameGeneration); MixInt(a.LsfgSize); MixInt(a.FgMode);
        MixFloat(a.Lsfg3Multiplier); MixFloat(a.Lsfg3Target); MixInt(a.LsfgFlowScale);
        MixBool(a.ClipCursor); MixBool(a.AdjustCursorSpeed); MixBool(a.HideCursor); MixBool(a.ScaleCursor);
        MixInt(a.SyncMode); MixInt(a.MaxFrameLatency); MixBool(a.Gsync); MixBool(a.Hdr);
        MixInt(a.CaptureApi); MixInt(a.QueueTarget); MixBool(a.DrawFps);
        MixInt(a.GpuId); MixInt(a.DisplayId);
        MixInt(a.CropLeft); MixInt(a.CropTop); MixInt(a.CropRight); MixInt(a.CropBottom);
        MixBool(a.MultiDisplayMode); MixInt(a.SetupPhase);
        return hash;
    }
}

/// <summary>The 33 native arguments in the exact order consumed by Native.ApplySettings.</summary>
public sealed record NativeArguments(
    int ScalingMode, int ScalingFitMode, int ScalingType, int Subtype, float ScaleFactor,
    bool ResizeBeforeScaling, int Sharpness, bool Vrs, int FrameGeneration, int LsfgSize,
    int FgMode, float Lsfg3Multiplier, float Lsfg3Target, int LsfgFlowScale,
    bool ClipCursor, bool AdjustCursorSpeed, bool HideCursor, bool ScaleCursor,
    int SyncMode, int MaxFrameLatency, bool Gsync, bool Hdr, int CaptureApi, int QueueTarget,
    bool DrawFps, int GpuId, int DisplayId, int CropLeft, int CropTop, int CropRight,
    int CropBottom, bool MultiDisplayMode, int SetupPhase);

/// <summary>
/// Initial profiles for the S3 pre-activation apply. Two candidates are produced because
/// the choice is an open product decision (see README "Open decisions"):
/// <list type="bullet">
/// <item><c>Desired</c> matches the startup policy state (Bypassed → FG off).</item>
/// <item><c>StaticCli</c> preserves the legacy FG configuration but with the CLI target
/// applied and the whole snapshot validated. It is not "adaptive before telemetry" by
/// accident; it is the user's static request.</item>
/// </list>
/// Both are derived once and immutable; CLI values never mutate them later.
/// </summary>
public sealed record InitialProfiles(ProfileSnapshot Desired, ProfileSnapshot StaticCli)
{
    public static InitialProfiles Create(ProfileSnapshot legacyBase, float cliTarget)
    {
        ArgumentNullException.ThrowIfNull(legacyBase);
        if (!float.IsFinite(cliTarget) || cliTarget is < 1 or > 1000)
            throw new ArgumentOutOfRangeException(nameof(cliTarget));
        var desired = legacyBase.WithFg(FgDesired.Bypass) with { Lsfg3Target = cliTarget };
        var staticCli = legacyBase with { Lsfg3Target = cliTarget };
        desired.Validate();
        staticCli.Validate();
        return new(desired, staticCli);
    }
}
