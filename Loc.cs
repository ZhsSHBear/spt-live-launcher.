using System.Globalization;
using Avalonia;

namespace SptLauncher;

/// <summary>
/// Простая локализация. Строки кладутся в ресурсы приложения как "L.ключ",
/// в XAML берутся через {DynamicResource L.ключ} и меняются на лету.
/// В коде — Loc.T("ключ") / Loc.F("ключ", args).
/// </summary>
public static class Loc
{
    public static readonly (string Code, string Name)[] Languages = [("ru", "Русский"), ("en", "English")];

    public static string Language { get; private set; } = "ru";

    public static string DetectDefault() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is "ru" or "uk" or "be" ? "ru" : "en";

    public static void Apply(string? language)
    {
        Language = language is not null && Tables.ContainsKey(language) ? language : DetectDefault();
        var resources = Application.Current?.Resources;
        if (resources is null) return;
        foreach (var (key, value) in Tables[Language])
            resources["L." + key] = value;
    }

    public static string T(string key) =>
        Tables[Language].TryGetValue(key, out var v) ? v :
        Tables["ru"].TryGetValue(key, out var r) ? r : key;

    public static string F(string key, params object?[] args) => string.Format(T(key), args);

    private static readonly Dictionary<string, Dictionary<string, string>> Tables = new()
    {
        ["ru"] = new()
        {
            ["play"] = "Играть",
            ["inGame"] = "В игре",
            ["gameVersion"] = "Версия игры:",
            ["sptVersion"] = "Версия SPT:",
            ["server"] = "Сервер:",
            ["local"] = "Local",
            ["refresh"] = "⟳  Обновить",
            ["gameFolder"] = "📁  Папка игры",
            ["serverLog"] = "📄  Лог сервера",
            ["online"] = "В сети",
            ["connecting"] = "Подключение…",
            ["offline"] = "Нет связи",
            ["noProfile"] = "Нет профиля",
            ["menuProfiles"] = "ПРОФИЛИ",
            ["menuCreate"] = "Создать профиль",
            ["menuSettings"] = "Настройки лаунчера",
            ["menuClose"] = "Закрыть лаунчер",
            ["launcherVersion"] = "версия лаунчера",
            ["connectingTitle"] = "Подключение к серверу…",
            ["loadingProfiles"] = "Загрузка профилей…",
            ["startingServer"] = "Запускаю сервер SPT…",
            ["serverAlreadyRunning"] = "Сервер уже запущен",
            ["serverBooting"] = "Сервер уже стартует, ждём…",
            ["errServerNotFound"] = "Не нашёл сервер: {0}\nПоложи лаунчер рядом с SPT.Server.exe (обычно папка SPT_Runtime) или пропиши путь в SptLiveLauncher.json (ServerExe).",
            ["errServerCrashed"] = "Сервер упал при запуске (код {0}). Лог: {1}",
            ["errServerTimeout"] = "Сервер не ответил за 3 минуты. Лог: {0}",
            ["errTitle"] = "Чё-то пошло не так",
            ["retry"] = "Повторить",
            ["errNoLegal"] = "Не нашёл установленную лицензионную Escape from Tarkov (BSG-лаунчер или Steam).\nSPT работает только поверх купленной игры.",
            ["gameNotFound"] = "игра не найдена",
            ["errGameExe"] = "Не нашёл {0}. Проверь папку игры в настройках.",
            ["errNoSptCore"] = "Не найден BepInEx/plugins/spt/spt-core.dll: SPT установлен не до конца",
            ["errVersionMismatch"] = "Версии не совпадают: сервер {0}, клиентский мод {1}",
            ["errProfileBroken"] = "Этот профиль сервер не смог загрузить, проверь лог сервера.",
            ["errLoginFailed"] = "Сервер не пустил в профиль.",
            ["errRefresh"] = "Не удалось обновить: {0}",
            ["errNoProfileSelected"] = "Сначала выбери или создай профиль.",
            ["createTitle"] = "НОВЫЙ ПРОФИЛЬ",
            ["createLoginHint"] = "Логин (ник персонажа задашь в игре при первом входе)",
            ["createWatermark"] = "например, kent228",
            ["edition"] = "Издание",
            ["cancel"] = "Отмена",
            ["create"] = "Создать",
            ["errLoginShort"] = "Логин хотя бы из 3 символов, братан.",
            ["errPickEdition"] = "Выбери издание.",
            ["errProfileExists"] = "Такой профиль уже есть.",
            ["errRegisterFailed"] = "Сервер отказал в создании профиля.",
            ["settingsTitle"] = "НАСТРОЙКИ ЛАУНЧЕРА",
            ["language"] = "Язык",
            ["serverAddress"] = "Адрес сервера",
            ["gamePath"] = "Папка игры",
            ["gamePathAuto"] = "авто (папка выше лаунчера)",
            ["minimizeOnLaunch"] = "Сворачивать лаунчер при запуске игры",
            ["stopServerOnExit"] = "Гасить сервер при закрытии лаунчера",
            ["openConfig"] = "Открыть конфиг",
            ["save"] = "Сохранить",
            ["fileMissing"] = "Файла ещё нет: {0}",
            ["sideBroken"] = "ПРОФИЛЬ СЛОМАН",
            ["sideNone"] = "НЕ СОЗДАН",
            ["level"] = "Уровень {0}",
            ["newCharacter"] = "Персонаж ещё не создан",
        },
        ["en"] = new()
        {
            ["play"] = "Play",
            ["inGame"] = "In game",
            ["gameVersion"] = "Game version:",
            ["sptVersion"] = "SPT version:",
            ["server"] = "Server:",
            ["local"] = "Local",
            ["refresh"] = "⟳  Refresh",
            ["gameFolder"] = "📁  Game folder",
            ["serverLog"] = "📄  Server log",
            ["online"] = "Online",
            ["connecting"] = "Connecting…",
            ["offline"] = "Offline",
            ["noProfile"] = "No profile",
            ["menuProfiles"] = "PROFILES",
            ["menuCreate"] = "Create profile",
            ["menuSettings"] = "Launcher settings",
            ["menuClose"] = "Close launcher",
            ["launcherVersion"] = "launcher version",
            ["connectingTitle"] = "Connecting to server…",
            ["loadingProfiles"] = "Loading profiles…",
            ["startingServer"] = "Starting SPT server…",
            ["serverAlreadyRunning"] = "Server is already running",
            ["serverBooting"] = "Server is already starting, waiting…",
            ["errServerNotFound"] = "Server not found: {0}\nPut the launcher next to SPT.Server.exe (usually the SPT_Runtime folder) or set the path in SptLiveLauncher.json (ServerExe).",
            ["errServerCrashed"] = "Server crashed on startup (code {0}). Log: {1}",
            ["errServerTimeout"] = "Server didn't respond within 3 minutes. Log: {0}",
            ["errTitle"] = "Something went wrong",
            ["retry"] = "Retry",
            ["errNoLegal"] = "Couldn't find a legit Escape from Tarkov install (BSG launcher or Steam).\nSPT only works on top of a purchased copy.",
            ["gameNotFound"] = "game not found",
            ["errGameExe"] = "Couldn't find {0}. Check the game folder in settings.",
            ["errNoSptCore"] = "BepInEx/plugins/spt/spt-core.dll not found: SPT is not fully installed",
            ["errVersionMismatch"] = "Version mismatch: server {0}, client mod {1}",
            ["errProfileBroken"] = "The server couldn't load this profile, check the server log.",
            ["errLoginFailed"] = "The server refused the login.",
            ["errRefresh"] = "Refresh failed: {0}",
            ["errNoProfileSelected"] = "Pick or create a profile first.",
            ["createTitle"] = "NEW PROFILE",
            ["createLoginHint"] = "Login (you'll pick the character nickname in-game on first launch)",
            ["createWatermark"] = "e.g. kent228",
            ["edition"] = "Edition",
            ["cancel"] = "Cancel",
            ["create"] = "Create",
            ["errLoginShort"] = "Login must be at least 3 characters.",
            ["errPickEdition"] = "Pick an edition.",
            ["errProfileExists"] = "This profile already exists.",
            ["errRegisterFailed"] = "The server refused to create the profile.",
            ["settingsTitle"] = "LAUNCHER SETTINGS",
            ["language"] = "Language",
            ["serverAddress"] = "Server address",
            ["gamePath"] = "Game folder",
            ["gamePathAuto"] = "auto (folder above the launcher)",
            ["minimizeOnLaunch"] = "Minimize the launcher when the game starts",
            ["stopServerOnExit"] = "Stop the server when the launcher closes",
            ["openConfig"] = "Open config file",
            ["save"] = "Save",
            ["fileMissing"] = "File doesn't exist yet: {0}",
            ["sideBroken"] = "BROKEN PROFILE",
            ["sideNone"] = "NOT CREATED",
            ["level"] = "Level {0}",
            ["newCharacter"] = "Character not created yet",
        },
    };
}
