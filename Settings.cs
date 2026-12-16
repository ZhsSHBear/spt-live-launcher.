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

    /// <summary>Оформить веб-панель сервера (https://адрес/) в стиле лаунчера.</summary>
    public bool ThemeServerPanel { get; set; } = true;

    public bool MinimizeOnLaunch { get; set; } = true;

    /// <summary>Крестик прячет лаунчер в трей вместо закрытия (сервер продолжает работать).</summary>
    public bool CloseToTray { get; set; } = true;

    /// <summary>Показывать карточки SPT Forge и GitHub на главном экране.</summary>
    /// <summary>Чужие серверы (Fika и т.п.). Локальный сервер — это ServerAddress, в список не входит.</summary>
    public List<ServerEntry> Servers { get; set; } = [];

    /// <summary>Адрес выбранного чужого сервера; пусто — локальный.</summary>
    public string? SelectedServer { get; set; }

    /// <summary>Последний профиль на каждом сервере (ключ — адрес).</summary>
    public Dictionary<string, string> LastProfiles { get; set; } = [];

    [System.Text.Json.Serialization.JsonIgnore]
    public ServerEntry? SelectedRemote =>
        SelectedServer is { } a ? Servers.FirstOrDefault(s => s.Address == a) : null;

    /// <summary>Куда сейчас подключаемся: выбранный чужой сервер или локальный.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string CurrentAddress => SelectedRemote?.Address ?? ServerAddress;

    public bool ShowForgeCard { get; set; } = true;
    public bool ShowProfileCard { get; set; } = true;
    public bool ShowGithubCard { get; set; } = true;

    public string? LastProfile { get; set; }

    /// <summary>"ru" / "en" / "de" / "zh". Пусто = по языку винды.</summary>
    public string? Language { get; set; }

    /// <summary>Цветовая тема: "teal" / "classic" / "midnight".</summary>
    public string Theme { get; set; } = "teal";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string BaseDir => AppContext.BaseDirectory;
    public static string FilePath => Path.Combine(BaseDir, "SptLiveLauncher.json");
    public static string ServerLogPath => Path.Combine(BaseDir, "SptLiveLauncher-server.log");
    public static string ErrorLogPath => Path.Combine(BaseDir, "SptLiveLauncher-error.log");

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

    public const string DefaultAddress = "127.0.0.1:6969";

    /// <summary>
    /// Приводит адрес к виду «хост:порт»: убирает https:// и слэши, без порта добавляет 6969.
    /// Иначе «127.0.0.1» превращается в https://127.0.0.1 (порт 443), и сервер не находится.
    /// </summary>
    public static string NormalizeAddress(string? address)
    {
        var a = (address ?? "").Trim();
        foreach (var scheme in new[] { "https://", "http://" })
            if (a.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)) a = a[scheme.Length..];
        a = a.TrimEnd('/');
        if (a.Length == 0) return DefaultAddress;

        var hasPort = a.StartsWith('[')
            ? a.Contains("]:")                       // IPv6 в скобках: [::1]:6969
            : a.Count(c => c == ':') == 1;           // host:port
        return hasPort ? a : a + ":6969";
    }

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
                loaded.ServerAddress = NormalizeAddress(loaded.ServerAddress);
                return loaded;
            }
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
