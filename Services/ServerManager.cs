using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace SptLauncher.Services;

/// <summary>Поднимает SPT.Server.exe в фоне и ждёт, пока он ответит на ping.</summary>
public sealed partial class ServerManager
{
    private const int TailSize = 8;

    private Process? _process;
    private StreamWriter? _log;
    private readonly Queue<string> _tail = new(); // последние строки консоли сервера для окна ошибки

    /// <summary>true, если сервер запустили мы (значит, нам его и гасить).</summary>
    public bool StartedByUs => _process is { HasExited: false };

    public async Task EnsureRunningAsync(SptApi api, string serverExe, IProgress<string> progress,
        CancellationToken ct = default)
    {
        if (await api.PingAsync())
        {
            progress.Report(Loc.T("serverAlreadyRunning"));
            return;
        }

        var processName = Path.GetFileNameWithoutExtension(serverExe);
        var alreadyBooting = Process.GetProcessesByName(processName).Length > 0;

        if (!alreadyBooting)
        {
            if (!File.Exists(serverExe))
                throw new FileNotFoundException(Loc.F("errServerNotFound", serverExe));

            Start(serverExe, progress);
        }
        else
        {
            progress.Report(Loc.T("serverBooting"));
        }

        var deadline = DateTime.UtcNow.AddMinutes(3);
        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();

            if (_process is { HasExited: true })
                throw new InvalidOperationException(
                    Loc.F("errServerCrashed", _process.ExitCode, Settings.ServerLogPath) + TailText());

            if (await api.PingAsync()) return;

            // ждали чужой «висящий» сервер, а он закрылся — запускаем свой, а не ждём впустую
            if (_process is null && Process.GetProcessesByName(processName).Length == 0 && File.Exists(serverExe))
            {
                alreadyBooting = false;
                Start(serverExe, progress);
            }

            await Task.Delay(1000, ct);
        }

        var pingError = api.LastPingError is null ? "" : "\n\n" + Loc.F("lastPingError", api.LastPingError);

        // сервер висел в фоне ещё до нас и так и не ответил — скорее всего, завис с прошлого раза
        if (alreadyBooting)
            throw new TimeoutException(Loc.F("errServerStuck", processName + ".exe") + pingError);

        throw new TimeoutException(Loc.F("errServerTimeout", Settings.ServerLogPath) + pingError + TailText());
    }

    private string TailText()
    {
        lock (_tail)
        {
            if (_tail.Count == 0) return "";
            return "\n\n" + Loc.T("serverOutputTail") + "\n" + string.Join("\n", _tail);
        }
    }

    private void Start(string serverExe, IProgress<string> progress)
    {
        lock (_tail) _tail.Clear();
        _log = new StreamWriter(Settings.ServerLogPath, append: false, Encoding.UTF8) { AutoFlush = true };

        var psi = new ProcessStartInfo(serverExe)
        {
            WorkingDirectory = Path.GetDirectoryName(serverExe)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        _process = new Process { StartInfo = psi, EnableRaisingEvents = true };

        void OnLine(object? _, DataReceivedEventArgs e)
        {
            if (e.Data is null) return;
            var line = AnsiRegex().Replace(e.Data, "");
            lock (_log) _log.WriteLine(line);
            if (string.IsNullOrWhiteSpace(line)) return;
            lock (_tail)
            {
                _tail.Enqueue(line.Length > 200 ? line[..200] + "…" : line);
                while (_tail.Count > TailSize) _tail.Dequeue();
            }
            progress.Report(line);
        }

        _process.OutputDataReceived += OnLine;
        _process.ErrorDataReceived += OnLine;
        _process.Start();
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
        progress.Report(Loc.T("startingServer"));
    }

    public void Stop()
    {
        try
        {
            if (_process is { HasExited: false } p)
            {
                // сначала по-хорошему: Ctrl+C, как если бы закрыли консоль сервера руками —
                // сервер сам корректно завершается и не обрывает запись профилей
                if (TrySoftStop(p, 10000))
                {
                    WriteLog("[launcher] server stopped gracefully (Ctrl+C)");
                }
                else if (!p.HasExited)
                {
                    WriteLog("[launcher] server did not stop on Ctrl+C, killing it");
                    p.Kill(entireProcessTree: true);
                    // ждём, пока Windows реально закроет процесс: иначе сразу после остановки
                    // лаунчер увидит «SPT.Server ещё висит» и не запустит новый
                    p.WaitForExit(10000);
                }
            }
        }
        catch
        {
            // процесс уже сдох сам
        }
        finally
        {
            _process?.Dispose();
            _process = null;
            _log?.Dispose();
            _log = null;
        }
    }

    private void WriteLog(string line)
    {
        try
        {
            if (_log is { } log) lock (log) log.WriteLine(line);
        }
        catch
        {
            // лог не критичен
        }
    }

    /// <summary>
    /// Шлёт серверу Ctrl+C в его (скрытую) консоль и ждёт, пока он закроется сам.
    /// У лаунчера своей консоли нет, поэтому ненадолго цепляемся к консоли сервера.
    /// </summary>
    private static bool TrySoftStop(Process p, int timeoutMs)
    {
        if (!OperatingSystem.IsWindows()) return false;
        if (GetConsoleWindow() != IntPtr.Zero) return false; // у нас самих есть консоль (запуск из терминала) — не трогаем

        var ignoring = false;
        try
        {
            if (!AttachConsole((uint)p.Id)) return false;
            try
            {
                // сами Ctrl+C игнорируем, иначе он прибьёт и лаунчер
                ignoring = SetConsoleCtrlHandler(IntPtr.Zero, true);
                if (!GenerateConsoleCtrlEvent(CtrlCEvent, 0)) return false;
            }
            finally
            {
                FreeConsole();
            }
            return p.WaitForExit(timeoutMs);
        }
        catch
        {
            return false;
        }
        finally
        {
            if (ignoring) SetConsoleCtrlHandler(IntPtr.Zero, false);
        }
    }

    private const uint CtrlCEvent = 0;

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(uint dwProcessId);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeConsole();

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetConsoleCtrlHandler(IntPtr handler, bool add);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GenerateConsoleCtrlEvent(uint dwCtrlEvent, uint dwProcessGroupId);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [GeneratedRegex(@"\x1B\[[0-9;]*[A-Za-z]")]
    private static partial Regex AnsiRegex();
}
