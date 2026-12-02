namespace OpenLs.Telemetry;

// Header-only classification. Payload layout and swap-chain attribution are deliberately
// unsupported until version-scoped Windows evidence exists. PresentStop is never counted.
public static class PresentFilter
{
    public static readonly Guid DxgiProvider = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    public static bool Matches(Guid provider, int eventId) => provider == DxgiProvider && eventId == 42;
}
