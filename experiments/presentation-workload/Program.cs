using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace PresentationWorkload;

/// <summary>
/// Controlled DXGI presentation workload for WIN-001. It renders animated content with
/// paced Present calls, logs the actual pre-Present QPC ticks, writes timestamped FPS
/// transition markers for the telemetry utility, and supports complete presentation
/// pauses plus optional CPU/GPU pressure. It never loads or configures Lossless.dll.
/// </summary>
internal static class Program
{
    private static volatile bool _cancel;
    private static IntPtr _window;
    private static readonly List<Thread> LoadThreads = new();

    public static int Main(string[] args)
    {
        Options options;
        try { options = Options.Parse(args); }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
        if (options.Help) { PrintUsage(); return 0; }

        Timeline timeline;
        try
        {
            timeline = options.Config is null
                ? TimelineLoader.Constant(options.Fps, options.Seconds)
                : TimelineLoader.Load(options.Config);
            TimelineLoader.Validate(timeline);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Invalid workload configuration: " + ex.Message);
            return 2;
        }

        if (options.ValidateOnly)
        {
            Console.WriteLine($"Timeline '{timeline.Name}': {TimelineLoader.Describe(timeline)}");
            Console.WriteLine($"Total seconds: {timeline.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)}");
            Console.WriteLine("Configuration is valid. Graphics was not initialized.");
            return 0;
        }

        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            Console.Error.WriteLine("The presentation workload requires native Windows x64.");
            return 2;
        }

        try { return Run(options, timeline); }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Workload failure: " + ex);
            _cancel = true;
            return 3;
        }
    }

    private static int Run(Options options, Timeline timeline)
    {
        Evidence evidence;
        try { evidence = new Evidence(options.Output, Environment.ProcessId); }
        catch (IOException ex)
        {
            Console.Error.WriteLine("Refusing to overwrite existing evidence: " + ex.Message);
            return 2;
        }

        D3D.Renderer? renderer = null;
        IntPtr className = IntPtr.Zero;
        WndProc? wndProc = null;
        int exitCode = 3;
        try
        {
            TryDpi();
            wndProc = WindowProc;
            IntPtr instance = GetModuleHandleW(null);
            string title = options.Title ?? $"OpenLS WIN-001 Workload [{Environment.ProcessId}]";
            className = Marshal.StringToHGlobalUni("OpenLS-WIN001-Workload-" + Environment.ProcessId);
            var windowClass = new WndClassEx
            {
                cbSize = (uint)Marshal.SizeOf<WndClassEx>(),
                style = 0x0002 /* CS_HREDRAW */ | 0x0001 /* CS_VREDRAW */,
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(wndProc),
                hInstance = instance,
                hCursor = LoadCursorW(IntPtr.Zero, new IntPtr(32512) /* IDC_ARROW */),
                lpszClassName = className
            };
            if (RegisterClassExW(ref windowClass) == 0)
                throw new InvalidOperationException($"RegisterClassExW failed ({Marshal.GetLastWin32Error()}).");

            // Fixed-size frame: resizing would leave the swap chain at the old size.
            uint style = options.Borderless ? 0x80000000u /* WS_POPUP */ : 0x00CA0000u /* caption+sysmenu+minimize */;
            var rect = new Rect { Left = 0, Top = 0, Right = options.Width, Bottom = options.Height };
            if (!options.Borderless) AdjustWindowRect(ref rect, style, false);
            int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
            _window = CreateWindowExW(0, className, title, style | 0x10000000u /* WS_VISIBLE */,
                options.X, options.Y, width, height, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
            if (_window == IntPtr.Zero)
                throw new InvalidOperationException($"CreateWindowExW failed ({Marshal.GetLastWin32Error()}).");

            ShowWindow(_window, 5 /* SW_SHOW */);
            UpdateWindow(_window);
            if (options.Foreground) SetForegroundWindow(_window);
            string actualTitle = $"{title} HWND {_window.ToInt64()}";
            SetWindowTextW(_window, actualTitle);

            renderer = new D3D.Renderer();
            renderer.Create(_window, options.Width, options.Height, options.GpuLoad);

            long frequency = Stopwatch.Frequency;
            var info = new
            {
                schema = 1,
                kind = "presentation-workload",
                pid = Environment.ProcessId,
                hwnd = _window.ToInt64(),
                hwndHex = "0x" + _window.ToInt64().ToString("X", CultureInfo.InvariantCulture),
                title = actualTitle,
                startedUtc = DateTimeOffset.UtcNow,
                qpcFrequency = frequency,
                os = RuntimeInformation.OSDescription,
                runtime = RuntimeInformation.FrameworkDescription,
                window = new { options.X, options.Y, options.Width, options.Height, options.Borderless },
                pressure = new { cpuThreads = options.CpuLoad, gpuClearPasses = options.GpuLoad },
                timeline = timeline.Segments.Select(s => new
                {
                    name = s.Name, seconds = s.Seconds, fps = s.Fps, marker = s.Marker, thresholdFps = s.ThresholdFps
                }),
                outputs = new
                {
                    folder = evidence.Directory,
                    presents = evidence.PresentsPath,
                    presentsDetailed = evidence.DetailedPath,
                    steps = evidence.StepsPath,
                    journal = evidence.JournalPath
                },
                rendererWarning = renderer.Warning,
                note = "Present QPC is sampled immediately before IDXGISwapChain::Present; steps.csv marks deliberate rate transitions only. No engine settings are read or changed."
            };
            evidence.WriteInfo(info);
            evidence.Session(info);

            Console.WriteLine($"PID={Environment.ProcessId}");
            Console.WriteLine($"HWND={_window.ToInt64()}");
            Console.WriteLine($"TITLE={actualTitle}");
            Console.WriteLine($"QPC_FREQUENCY={frequency}");
            Console.WriteLine($"OUTPUT={evidence.Directory}");
            if (renderer.Warning is not null) Console.WriteLine("WARNING=" + renderer.Warning);
            Console.WriteLine($"TIMELINE={TimelineLoader.Describe(timeline)}");
            Console.WriteLine("Focus the workload window. Ctrl+C or closing the window stops the run cleanly.");

            timeBeginPeriod(1);
            StartCpuLoad(options.CpuLoad);
            ConsoleCancelEventHandler cancelHandler = (_, e) => { e.Cancel = true; _cancel = true; };
            Console.CancelKeyPress += cancelHandler;
            bool interrupted = false;
            try { RunFrames(options, timeline, evidence, renderer); interrupted = _cancel; }
            finally
            {
                Console.CancelKeyPress -= cancelHandler;
                _cancel = true;
                foreach (Thread thread in LoadThreads) thread.Join(1000);
                timeEndPeriod(1);
            }

            exitCode = interrupted ? 4 : 0;
            evidence.Write("session_end", new
            {
                exitCode, presents = evidence.Presents, occludedAtEnd = renderer.Occluded,
                endedUtc = DateTimeOffset.UtcNow, qpc = Stopwatch.GetTimestamp()
            });
            Console.WriteLine($"PRESENTS={evidence.Presents}");
            Console.WriteLine($"COMPLETED={exitCode == 0}");
            Console.WriteLine($"PRESENTS_CSV={evidence.PresentsPath}");
            Console.WriteLine($"STEPS_CSV={evidence.StepsPath}");
            Console.WriteLine($"JOURNAL={evidence.JournalPath}");
            return exitCode;
        }
        catch (Exception ex)
        {
            try { evidence.Write("failure", new { type = ex.GetType().Name, ex.Message, ex.HResult }); }
            catch { /* Evidence must not mask the original failure. */ }
            Console.Error.WriteLine(ex.Message);
            return 3;
        }
        finally
        {
            renderer?.Dispose();
            if (_window != IntPtr.Zero) DestroyWindow(_window);
            if (className != IntPtr.Zero) { UnregisterClassW(className, GetModuleHandleW(null)); Marshal.FreeHGlobal(className); }
            GC.KeepAlive(wndProc);
            evidence.Dispose();
        }
    }

    private static void RunFrames(Options options, Timeline timeline, Evidence evidence, D3D.Renderer renderer)
    {
        long frequency = Stopwatch.Frequency;
        long started = Stopwatch.GetTimestamp();
        long frame = 0;
        int pid = Environment.ProcessId;
        int index = 0;
        foreach (Segment segment in timeline.Segments)
        {
            if (_cancel) break;
            string name = segment.Name ?? $"segment-{++index}";
            long segmentQpc = Stopwatch.GetTimestamp();
            evidence.SegmentStart(name, segment.Fps, segment.Seconds, segmentQpc);
            if (segment.Marker is not null) evidence.Marker(segmentQpc, segment.Marker, segment.ThresholdFps!.Value);
            double segmentEnd = (segmentQpc - started) / (double)frequency + segment.Seconds;

            if (segment.Paused)
            {
                evidence.Pause(segmentQpc, segment.Seconds);
                WaitUntilSeconds(started, segmentEnd);
                continue;
            }

            long interval = Math.Max(1, (long)Math.Round(frequency / segment.Fps));
            long next = Stopwatch.GetTimestamp();
            while (!_cancel)
            {
                Pump();
                long now = Stopwatch.GetTimestamp();
                if ((now - started) / (double)frequency >= segmentEnd) break;
                if (now < next) { WaitUntil(next); continue; }
                long presentQpc = Stopwatch.GetTimestamp();
                renderer.Render((presentQpc - started) / (double)frequency);
                evidence.Present(presentQpc, pid, frame++, name);
                next += interval;
                long after = Stopwatch.GetTimestamp();
                // A blocked Present or scheduler stall must not be followed by a catch-up burst.
                if (next < after) next = after + interval / 2;
            }
        }
    }

    private static void WaitUntilSeconds(long started, double endSeconds)
    {
        long frequency = Stopwatch.Frequency;
        while (!_cancel)
        {
            Pump();
            double elapsed = (Stopwatch.GetTimestamp() - started) / (double)frequency;
            if (elapsed >= endSeconds) return;
            double remaining = endSeconds - elapsed;
            if (remaining > 0.003) Thread.Sleep(1); else Thread.SpinWait(200);
        }
    }

    private static void WaitUntil(long targetQpc)
    {
        while (!_cancel)
        {
            Pump();
            long now = Stopwatch.GetTimestamp();
            if (now >= targetQpc) return;
            double milliseconds = (targetQpc - now) * 1000.0 / Stopwatch.Frequency;
            if (milliseconds > 3) Thread.Sleep(1); else Thread.SpinWait(200);
        }
    }

    private static void Pump()
    {
        while (PeekMessageW(out NativeMessage message, IntPtr.Zero, 0, 0, 1 /* PM_REMOVE */))
        {
            if (message.Msg == 0x0012 /* WM_QUIT */) { _cancel = true; return; }
            TranslateMessage(ref message);
            DispatchMessageW(ref message);
        }
    }

    private static IntPtr WindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        switch (message)
        {
            case 0x0010: // WM_CLOSE
                DestroyWindow(hwnd);
                return IntPtr.Zero;
            case 0x0002: // WM_DESTROY
                PostQuitMessage(0);
                return IntPtr.Zero;
            default:
                return DefWindowProcW(hwnd, message, wParam, lParam);
        }
    }

    private static void StartCpuLoad(int threads)
    {
        for (int i = 0; i < threads; i++)
        {
            var thread = new Thread(() =>
            {
                double value = 0;
                while (!_cancel)
                {
                    for (int n = 1; n < 2_000_000 && !_cancel; n++) value += Math.Sqrt(n) * 0.000001;
                    if (value > 1e9) value = 0;
                }
            })
            { IsBackground = true, Name = "win001-cpu-load" };
            thread.Start();
            LoadThreads.Add(thread);
        }
        if (threads > 0) Console.WriteLine($"CPU_LOAD_THREADS={threads}");
    }

    private static void TryDpi()
    {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { /* Older Windows: use default awareness. */ }
    }

    private static void PrintUsage() => Console.WriteLine(
        "presentation-workload — controlled animated DXGI workload for WIN-001.\n" +
        "\n" +
        "Usage: presentation-workload.exe --output DIR [options]\n" +
        "  --output <dir>       new evidence directory (refuses to overwrite existing files)\n" +
        "  --config <json>      segment timeline; omit for a constant --fps/--seconds run\n" +
        "  --fps <n>            constant native FPS for a timeline-free run (default 60)\n" +
        "  --seconds <n>        constant-run duration in seconds (default 60)\n" +
        "  --width/--height     client size (default 1280x720)\n" +
        "  --x/--y              window position (default 120,120)\n" +
        "  --title <text>       window title prefix (PID is always included)\n" +
        "  --borderless         WS_POPUP window instead of an overlapped frame\n" +
        "  --cpu-load <n>       background CPU load threads (0..64)\n" +
        "  --gpu-load <n>       3840x2160 render-target clears per frame (0..64)\n" +
        "  --no-foreground      do not call SetForegroundWindow at startup\n" +
        "  --validate-config    parse and validate --config without creating a window\n" +
        "  --help               this text\n" +
        "\n" +
        "A segment with fps 0 is a complete presentation pause. A segment marker writes\n" +
        "one row to steps.csv (qpc,direction,threshold_fps) for the telemetry utility.\n" +
        "This workload never loads or changes Lossless.dll or system graphics settings.");

    private sealed record Options(
        string Output, string? Config, double Fps, double Seconds, int Width, int Height, int X, int Y,
        string? Title, bool Borderless, int CpuLoad, int GpuLoad, bool Foreground, bool ValidateOnly, bool Help)
    {
        public static Options Parse(string[] args)
        {
            string? output = null, config = null, title = null;
            double fps = 60, seconds = 60;
            int width = 1280, height = 720, x = 120, y = 120, cpu = 0, gpu = 0;
            bool borderless = false, foreground = true, validate = false, help = false;
            for (int i = 0; i < args.Length; i++)
            {
                string Argument()
                {
                    if (i + 1 >= args.Length) throw new ArgumentException("Missing value for " + args[i]);
                    return args[++i];
                }
                double Number(string name, double min, double max)
                {
                    if (!double.TryParse(Argument(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
                        !double.IsFinite(value) || value < min || value > max)
                        throw new ArgumentException($"{name} must be a finite number in [{min}, {max}].");
                    return value;
                }
                int Integer(string name, int min, int max)
                {
                    if (!int.TryParse(Argument(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ||
                        value < min || value > max)
                        throw new ArgumentException($"{name} must be an integer in [{min}, {max}].");
                    return value;
                }
                switch (args[i])
                {
                    case "--output": output = Argument(); break;
                    case "--config": config = Argument(); break;
                    case "--fps": fps = Number("--fps", 0, 1000); break;
                    case "--seconds": seconds = Number("--seconds", 0.1, 86400); break;
                    case "--width": width = Integer("--width", 64, 16384); break;
                    case "--height": height = Integer("--height", 64, 16384); break;
                    case "--x": x = Integer("--x", -10000, 10000); break;
                    case "--y": y = Integer("--y", -10000, 10000); break;
                    case "--title": title = Argument(); break;
                    case "--cpu-load": cpu = Integer("--cpu-load", 0, 64); break;
                    case "--gpu-load": gpu = Integer("--gpu-load", 0, 64); break;
                    case "--borderless": borderless = true; break;
                    case "--no-foreground": foreground = false; break;
                    case "--validate-config": validate = true; break;
                    case "--help": case "-h": help = true; break;
                    default: throw new ArgumentException("Unknown argument: " + args[i]);
                }
            }
            if (help) return new Options("", null, fps, seconds, width, height, x, y, title, borderless, cpu, gpu, foreground, validate, help);
            if (config is not null && (args.Contains("--fps") || args.Contains("--seconds")))
                throw new ArgumentException("Use either --config or --fps/--seconds, not both.");
            if (validate && config is null) throw new ArgumentException("--validate-config requires --config.");
            output ??= Path.Combine("results", "workload-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            return new Options(output, config, fps, seconds, width, height, x, y, title, borderless, cpu, gpu, foreground, validate, help);
        }
    }

    // ---- Win32 ----

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public uint cbSize, style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground, lpszMenuName, lpszClassName, hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMessage
    {
        public IntPtr Hwnd;
        public uint Msg;
        public IntPtr WParam, LParam;
        public uint Time;
        public Point Point;
        public uint Private;
    }

    private delegate IntPtr WndProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(ref WndClassEx windowClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool UnregisterClassW(IntPtr className, IntPtr instance);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(uint exStyle, IntPtr className, string windowName, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")] private static extern IntPtr DefWindowProcW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int code);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool UpdateWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetWindowTextW(IntPtr hwnd, string text);
    [DllImport("user32.dll")] private static extern bool AdjustWindowRect(ref Rect rect, uint style, bool menu);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PeekMessageW(out NativeMessage message, IntPtr hwnd, uint filterMin, uint filterMax, uint remove);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref NativeMessage message);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DispatchMessageW(ref NativeMessage message);
    [DllImport("user32.dll")] private static extern IntPtr LoadCursorW(IntPtr instance, IntPtr cursor);
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string? module);
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint period);
}
