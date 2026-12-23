using SharpHDiffPatch.Core;

namespace SptLauncher.Services;

/// <summary>
/// Накладывает на файлы игры патчи SPT (SPT_Data/Launcher/Patches/**/*.delta, формат HDiffPatch).
/// Без них клиент SPT не стартует. Формат и имена бэкапов (.spt-bak) — как у официального лаунчера,
/// поэтому лаунчерами можно пользоваться по очереди.
/// </summary>
public static class GamePatcher
{
    private const string DeltaExt = ".delta";
    private const string BackupExt = ".spt-bak";
    private const string TempExt = ".spt-tmp";

    /// <summary>
    /// Патчит все нужные файлы. Игра собирается во временный файл и подменяется целиком,
    /// так что при ошибке рабочий файл остаётся каким был. Бросает исключение с понятным текстом.
    /// Вызывать только после проверки, что в папке игры стоит SPT: живую игру трогать нельзя.
    /// </summary>
    public static void Apply(string gamePath, string serverRuntime)
    {
        var patches = Path.Combine(serverRuntime, "SPT_Data", "Launcher", "Patches");
        if (!Directory.Exists(patches)) return;

        // каждая папка внутри Patches — отдельный набор, пути в ней повторяют папку игры
        foreach (var set in Directory.EnumerateDirectories(patches).Order(StringComparer.OrdinalIgnoreCase))
        foreach (var delta in Directory.EnumerateFiles(set, "*" + DeltaExt, SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(set, delta)[..^DeltaExt.Length];
            PatchFile(Path.Combine(gamePath, relative), delta, relative);
        }

        DisableEcho(gamePath);
    }

    private static void PatchFile(string target, string delta, string name)
    {
        if (!File.Exists(target)) throw new FileNotFoundException(Loc.F("errGameExe", target));

        var backup = target + BackupExt;
        var expected = HDiffPatch.GetHDiffOldSize(delta);

        // бэкап нужен чистый и от этой же версии игры; после обновления рядом мог остаться старый
        var haveBackup = File.Exists(backup) && new FileInfo(backup).Length == expected;
        if (!haveBackup)
        {
            if (new FileInfo(target).Length != expected)
                throw new InvalidOperationException(Loc.F("errPatchVersion", name));
            File.Copy(target, backup, overwrite: true);
        }

        var temp = target + TempExt;
        try
        {
            HDiffPatch.LogVerbosity = Verbosity.Quiet;
            var patcher = new HDiffPatch();
            patcher.Initialize(delta);
            patcher.Patch(backup, temp, false);
            File.Move(temp, target, overwrite: true);
        }
        catch (Exception ex)
        {
            try { File.Delete(temp); } catch { /* останется мусор, игре не мешает */ }
            throw new InvalidOperationException(Loc.F("errPatchFailed", name, ex.Message), ex);
        }
    }

    /// <summary>Официальный лаунчер всегда убирает hwecho.dll; мы не удаляем, а переименовываем.</summary>
    private static void DisableEcho(string gamePath)
    {
        var dll = Path.Combine(gamePath, "EscapeFromTarkov_Data", "Plugins", "x86_64", "hwecho.dll");
        if (File.Exists(dll)) File.Move(dll, dll + ".disabled", overwrite: true);
    }
}
