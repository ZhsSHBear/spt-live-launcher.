using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace SptLauncher.Services;

/// <summary>Поднимает SPT.Server.exe в фоне и ждёт, пока он ответит на ping.</summary>
public sealed partial class ServerManager
{
    private Process? _process;
    private StreamWriter? _log;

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
                    Loc.F("errServerCrashed", _process.ExitCode, Settings.ServerLogPath));

            if (await api.PingAsync()) return;
            await Task.Delay(1000, ct);
        }

        throw new TimeoutException(Loc.F("errServerTimeout", Settings.ServerLogPath));
    }

    private void Start(string serverExe, IProgress<string> progress)
    {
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
            if (!string.IsNullOrWhiteSpace(line)) progress.Report(line);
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
            if (_process is { HasExited: false })
                _process.Kill(entireProcessTree: true);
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

    [GeneratedRegex(@"\x1B\[[0-9;]*[A-Za-z]")]
    private static partial Regex AnsiRegex();
}
