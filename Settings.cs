using System.Text.Json;

namespace SptLauncher;

/// <summary>Настройки лаунчера, лежат рядом с exe в SptLiveLauncher.json.</summary>
public sealed class Settings
{
    /// <summary>Адрес сервера вместе с портом, как у официального лаунчера.</summary>
    public string ServerAddress { get; set; } = "127.0.0.1:6969";

    /// <summary>Путь к серверу (абсолютный или относительно папки лаунчера).</summary>
    public string ServerExe { get; set; } = "SPT.Server.exe";

    /// <summary>Папка игры. Пусто = родительская папка лаунчера (как у официального).</summary>
    public string? GamePath { get; set; }

    /// <summary>Гасить сервер при закрытии лаунчера, если его поднял именно лаунчер.</summary>
    public bool StopServerOnExit { get; set; } = true;

    public bool MinimizeOnLaunch { get; set; } = true;

    public string? LastProfile { get; set; }

    /// <summary>"ru" / "en" / "de" / "zh". Пусто = по языку винды.</summary>
    public string? Language { get; set; }

    /// <summary>Цветовая тема: "teal" / "classic" / "midnight".</summary>
    public string Theme { get; set; } = "teal";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string BaseDir => AppContext.BaseDirectory;
    public static string FilePath => Path.Combine(BaseDir, "SptLiveLauncher.json");
    public static string ServerLogPath => Path.Combine(BaseDir, "SptLiveLauncher-server.log");

    public string ResolveGamePath() =>
        !string.IsNullOrWhiteSpace(GamePath)
            ? GamePath
            : Directory.GetParent(BaseDir.TrimEnd(Path.DirectorySeparatorChar))!.FullName;

    public string ResolveServerExe()
    {
        if (Path.IsPathRooted(ServerExe)) return ServerExe;
        var local = Path.Combine(BaseDir, ServerExe);
        if (File.Exists(local)) return local;
        // запасные варианты: <игра>/SPT_Runtime/ или <игра>/SPT/
        foreach (var folder in new[] { "SPT_Runtime", "SPT" })
        {
            var inGame = Path.Combine(ResolveGamePath(), folder, ServerExe);
            if (File.Exists(inGame)) return inGame;
        }
        return local;
    }

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch
        {
            // битый конфиг: перезапишем дефолтным ниже
        }

        var s = new Settings();
        s.Save();
        return s;
    }

    public void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json)); }
        catch { /* нет прав на запись — живём без сохранения */ }
    }
}
