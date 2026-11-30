using System.Diagnostics;
using Microsoft.Win32;

namespace SptLauncher.Services;

/// <summary>Всё, что касается клиента игры: проверка копии, версия, запуск.</summary>
public static class GameService
{
    private const string GameExe = "EscapeFromTarkov.exe";

    // те же ключи, что и в Paths.cs официального лаунчера
    private const string BsgUninstallKey = @"Software\Wow6432Node\Microsoft\Windows\CurrentVersion\Uninstall\EscapeFromTarkov";
    private const string SteamUninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 3932890";

    /// <summary>Есть ли установленная лицензионная EFT (BSG-лаунчер или Steam).</summary>
    public static bool HasLegalCopy()
    {
        if (!OperatingSystem.IsWindows()) return true;

        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        foreach (var path in new[] { BsgUninstallKey, SteamUninstallKey })
        {
            using var key = hklm.OpenSubKey(path);
            if (key is not null) return true;
        }
        return false;
    }

    public static string? GetGameVersion(string gamePath)
    {
        var exe = Path.Combine(gamePath, GameExe);
        return File.Exists(exe) ? FileVersionInfo.GetVersionInfo(exe).FileVersion : null;
    }

    public static string? GetSptCoreVersion(string gamePath)
    {
        var dll = Path.Combine(gamePath, "BepInEx", "plugins", "spt", "spt-core.dll");
        return File.Exists(dll) ? FileVersionInfo.GetVersionInfo(dll).FileVersion : null;
    }

    /// <summary>Проверка как у официального лаунчера: версия сервера должна совпадать со spt-core.dll.</summary>
    public static string? CheckVersionMismatch(string gamePath, string? serverVersion)
    {
        var core = GetSptCoreVersion(gamePath);
        if (core is null) return Loc.T("errNoSptCore");
        if (string.IsNullOrWhiteSpace(serverVersion)) return null;

        var server = serverVersion.Split(" - ")[0].Trim();
        return core.StartsWith(server, StringComparison.Ordinal)
            ? null
            : Loc.F("errVersionMismatch", server, core);
    }

    public static void Launch(string gamePath, string profileId, string serverAddress)
    {
        var exe = Path.Combine(gamePath, GameExe);
        if (!File.Exists(exe))
            throw new FileNotFoundException(Loc.F("errGameExe", exe));

        // ровно такой формат строки собирает официальный лаунчер (одинарные кавычки — так и надо)
        var args = $"-force-gfx-jobs native -token={profileId} " +
                   $"-config={{'BackendUrl':'https://{serverAddress}','Version':'live','MatchingVersion':'live'}}";

        Process.Start(new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false,
            WorkingDirectory = gamePath,
        })?.Dispose();
    }

    /// <summary>Ждёт закрытия игры (по имени процесса, как официальный лаунчер).</summary>
    public static async Task WaitForExitAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(12));
        while (true)
        {
            var procs = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(GameExe));
            var running = procs.Length > 0;
            foreach (var p in procs) p.Dispose();
            if (!running) return;
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }
}
