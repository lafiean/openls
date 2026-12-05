namespace OpenLs;
// No Windows API or native engine call is allowed by this portable regression runner.
internal static class Native
{
    public static int WindowPid(IntPtr hwnd) => throw new Exception("Unexpected native identity lookup");
}
