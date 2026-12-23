using System.Diagnostics;
using Microsoft.Win32;

namespace SptLauncher.Services;

/// <summary>Всё, что касается клиента игры: проверка копии, версия, запуск.</summary>
public static class GameService
{
    private const string GameExe = "EscapeFromTarkov.exe";

    // ключи установки EFT: BSG-лаунчер и Steam (ключи из Paths.cs официального лаунчера + варианты)
    private static readonly string[] OwnershipKeys =
    [
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\EscapeFromTarkov",
        @"Software\Wow6432Node\Microsoft\Windows\CurrentVersion\Uninstall\EscapeFromTarkov",
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 3932890",
        @"Software\Wow6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 3932890",
        @"Software\Valve\Steam\Apps\3932890",
    ];

    /// <summary>
    /// Нашлась ли в реестре установленная EFT (BSG-лаунчер или Steam).
    /// Ищем во всех местах, куда установщики пишут ключ: HKLM и HKCU, 64- и 32-битный реестр.
    /// Это только подсказка: официальный лаунчер SPT реестр не проверяет вовсе,
    /// покупку проверяет установщик SPT, поэтому «не нашли» не блокирует запуск.
    /// </summary>
    public static bool HasLegalCopy()
    {
        if (!OperatingSystem.IsWindows()) return true;

        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                foreach (var path in OwnershipKeys)
                {
                    using var key = root.OpenSubKey(path);
                    if (key is not null) return true;
                }
            }
            catch
            {
                // нет доступа к разделу — смотрим следующий
            }
        }
        return false;
    }

    public static string? GetGameVersion(string gamePath)
    {
        var exe = Path.Combine(gamePath, GameExe);
        return File.Exists(exe) ? FileVersionInfo.GetVersionInfo(exe).FileVersion : null;
    }

    // клиентская часть SPT: 5.0+ и 4.x
    private static readonly string[] CoreDlls =
    [
        Path.Combine("BepInEx", "plugins", "sptushonka", "SPTushonka.Core.dll"),
        Path.Combine("BepInEx", "plugins", "spt", "spt-core.dll"),
    ];

    public static string? GetSptCoreVersion(string gamePath)
    {
        var dll = CoreDlls.Select(d => Path.Combine(gamePath, d)).FirstOrDefault(File.Exists);
        return dll is null ? null : FileVersionInfo.GetVersionInfo(dll).FileVersion;
    }

    /// <summary>Проверка как у официального лаунчера: версия сервера должна совпадать с клиентской частью SPT.</summary>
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
