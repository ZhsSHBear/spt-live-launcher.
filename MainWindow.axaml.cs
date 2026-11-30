using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SptLauncher.Services;

namespace SptLauncher;

public partial class MainWindow : Window
{
    private enum ServerState { Connecting, Online, Offline }

    private readonly Settings _settings = Settings.Load();
    private readonly ServerManager _server = new();
    private readonly ObservableCollection<MiniProfile> _profiles = [];
    private Dictionary<string, string> _editions = [];
    private SptApi? _api;
    private MiniProfile? _current;
    private string? _serverVersion;
    private string? _lastError;
    private ServerState _serverState = ServerState.Connecting;
    private bool _ready;
    private bool _busy;
    private bool _gameRunning;
    private bool _suppressSelection;

    public MainWindow()
    {
        InitializeComponent();
        LoadCustomImages();

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        LauncherVersionText.Text = version is null ? "" : $"{version.Major}.{version.Minor}.{version.Build}";

        ProfileMenuList.ItemsSource = _profiles;
        ProfileMenuList.SelectionChanged += OnProfileMenuSelectionChanged;

        PlayButton.Click += async (_, _) => await PlayAsync();
        RetryButton.Click += async (_, _) => await InitAsync();
        RefreshButton.Click += async (_, _) => await RefreshSafeAsync();
        OpenGameFolderButton.Click += (_, _) => OpenPath(_settings.ResolveGamePath());
        OpenLogButton.Click += (_, _) => OpenTextFile(Settings.ServerLogPath);

        CancelCreateButton.Click += (_, _) => ShowMain();
        ConfirmCreateButton.Click += async (_, _) => await CreateProfileAsync();
        EditionBox.SelectionChanged += (_, _) => EditionDescription.Text =
            EditionBox.SelectedItem is string e && _editions.TryGetValue(e, out var d) ? d : "";

        OpenConfigButton.Click += (_, _) => OpenTextFile(Settings.FilePath);
        CancelSettingsButton.Click += (_, _) => LeaveSettings();
        SaveSettingsButton.Click += async (_, _) => await SaveSettingsAsync();

        UpdateAccount();
        SetServerState(ServerState.Connecting);

        Opened += async (_, _) => await InitAsync();
        Closing += (_, _) =>
        {
            if (_settings.StopServerOnExit && !_gameRunning) _server.Stop();
        };
    }

    // ---------------------------------------------------------------- старт

    private async Task InitAsync()
    {
        _ready = false;
        UpdatePlayButton();

        var gamePath = _settings.ResolveGamePath();
        GameVersionText.Text = GameService.GetGameVersion(gamePath) ?? Loc.T("gameNotFound");
        ServerStatusText.Text = $"{Loc.T("local")} ({_settings.ServerAddress})";

        if (!GameService.HasLegalCopy())
        {
            SetServerState(ServerState.Offline);
            ShowError(Loc.T("errNoLegal"));
            return;
        }

        SetServerState(ServerState.Connecting);
        ShowLoading(Loc.T("connectingTitle"));
        try
        {
            _api?.Dispose();
            _api = new SptApi(_settings.ServerAddress);

            var progress = new Progress<string>(line => LoadingDetail.Text = line);
            await _server.EnsureRunningAsync(_api, _settings.ResolveServerExe(), progress);

            LoadingTitle.Text = Loc.T("loadingProfiles");
            await RefreshAsync();

            _ready = true;
            SetServerState(ServerState.Online);
            if (_profiles.Count == 0) ShowCreatePanel();
            else ShowMain();
        }
        catch (Exception ex)
        {
            SetServerState(ServerState.Offline);
            ShowError(ex.Message);
        }
    }

    private async Task RefreshAsync()
    {
        if (_api is null) return;

        _serverVersion = await _api.GetVersionAsync();
        SptVersionText.Text = _serverVersion ?? "—";
        _editions = await _api.GetEditionsAsync();

        var wanted = _current?.Username ?? _settings.LastProfile;
        var list = await _api.GetProfilesAsync();

        _suppressSelection = true;
        _profiles.Clear();
        foreach (var p in list) _profiles.Add(p);
        _suppressSelection = false;

        SelectProfile(_profiles.FirstOrDefault(p => p.Username == wanted) ?? _profiles.FirstOrDefault(), save: false);

        SetStatus(GameService.CheckVersionMismatch(_settings.ResolveGamePath(), _serverVersion));
        UpdatePlayButton();
    }

    private async Task RefreshSafeAsync()
    {
        if (!_ready) { await InitAsync(); return; }
        try
        {
            await RefreshAsync();
            SetServerState(ServerState.Online);
        }
        catch (Exception ex)
        {
            SetServerState(ServerState.Offline);
            SetStatus(Loc.F("errRefresh", ex.Message));
        }
    }

    // ---------------------------------------------------------------- аккаунт / меню

    private void OnProfileMenuSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        if (ProfileMenuList.SelectedItem is MiniProfile p && p != _current)
        {
            SelectProfile(p, save: true);
            AccountButton.Flyout?.Hide();
        }
    }

    private void SelectProfile(MiniProfile? profile, bool save)
    {
        _current = profile;

        _suppressSelection = true;
        ProfileMenuList.SelectedItem = profile;
        _suppressSelection = false;

        if (save && profile is not null)
        {
            _settings.LastProfile = profile.Username;
            _settings.Save();
        }

        UpdateAccount();
        UpdatePlayButton();
    }

    private void UpdateAccount()
    {
        AccountName.Text = _current?.DisplayName ?? Loc.T("noProfile");
        AvatarText.Text = _current?.Initial ?? "?";
    }

    private void SetServerState(ServerState state)
    {
        _serverState = state;
        (StatusDot.Fill, StatusLabel.Text) = state switch
        {
            ServerState.Online => (new SolidColorBrush(Color.Parse("#5FCB4A")), Loc.T("online")),
            ServerState.Connecting => (new SolidColorBrush(Color.Parse("#E0B23A")), Loc.T("connecting")),
            _ => (new SolidColorBrush(Color.Parse("#D2462F")), Loc.T("offline")),
        };
    }

    private void OnMenuCreate(object? sender, RoutedEventArgs e)
    {
        AccountButton.Flyout?.Hide();
        ShowCreatePanel();
    }

    private void OnMenuSettings(object? sender, RoutedEventArgs e)
    {
        AccountButton.Flyout?.Hide();
        ShowSettingsPanel();
    }

    private void OnMenuClose(object? sender, RoutedEventArgs e)
    {
        AccountButton.Flyout?.Hide();
        Close();
    }

    // ---------------------------------------------------------------- игра

    private async Task PlayAsync()
    {
        if (!_ready || _busy || _api is null) return;
        if (_current is not { } profile)
        {
            SetStatus(Loc.T("errNoProfileSelected"));
            return;
        }

        _busy = true;
        UpdatePlayButton();
        try
        {
            if (profile.Invalid)
                throw new InvalidOperationException(Loc.T("errProfileBroken"));

            var gamePath = _settings.ResolveGamePath();
            var mismatch = GameService.CheckVersionMismatch(gamePath, _serverVersion);
            if (mismatch is not null) throw new InvalidOperationException(mismatch);

            if (!await _api.LoginAsync(profile.Username))
                throw new InvalidOperationException(Loc.T("errLoginFailed"));

            var fresh = await _api.GetProfileAsync(profile.Username) ?? profile;

            _settings.LastProfile = profile.Username;
            _settings.Save();

            GameService.Launch(gamePath, fresh.ProfileId, _settings.ServerAddress);
            SetStatus(null);
            _gameRunning = true;
            UpdatePlayButton();
            if (_settings.MinimizeOnLaunch) WindowState = WindowState.Minimized;

            await GameService.WaitForExitAsync();

            _gameRunning = false;
            WindowState = WindowState.Normal;
            Activate();
            await RefreshSafeAsync();
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message);
        }
        finally
        {
            _gameRunning = false;
            _busy = false;
            UpdatePlayButton();
        }
    }

    // ---------------------------------------------------------------- создание профиля

    private void ShowCreatePanel()
    {
        if (!_ready) return;
        UsernameBox.Text = "";
        CreateError.IsVisible = false;
        EditionBox.ItemsSource = _editions.Keys.ToList();
        EditionBox.SelectedItem = _editions.Keys.FirstOrDefault(k => k.Contains("Standard")) ?? _editions.Keys.FirstOrDefault();

        HideOverlays();
        CreatePanel.IsVisible = true;
        UsernameBox.Focus();
    }

    private async Task CreateProfileAsync()
    {
        if (_api is null) return;

        var username = UsernameBox.Text?.Trim() ?? "";
        if (username.Length < 3) { ShowCreateError(Loc.T("errLoginShort")); return; }
        if (EditionBox.SelectedItem is not string edition) { ShowCreateError(Loc.T("errPickEdition")); return; }
        if (_profiles.Any(p => p.Username.Equals(username, StringComparison.OrdinalIgnoreCase)))
        {
            ShowCreateError(Loc.T("errProfileExists"));
            return;
        }

        ConfirmCreateButton.IsEnabled = false;
        try
        {
            if (!await _api.RegisterAsync(username, edition))
            {
                ShowCreateError(Loc.T("errRegisterFailed"));
                return;
            }

            _settings.LastProfile = username;
            _settings.Save();
            _current = null;
            await RefreshAsync();
            ShowMain();
        }
        catch (Exception ex)
        {
            ShowCreateError(ex.Message);
        }
        finally
        {
            ConfirmCreateButton.IsEnabled = true;
        }
    }

    private void ShowCreateError(string text)
    {
        CreateError.Text = text;
        CreateError.IsVisible = true;
    }

    // ---------------------------------------------------------------- настройки

    private void ShowSettingsPanel()
    {
        LanguageBox.ItemsSource = Loc.Languages.Select(l => l.Name).ToList();
        LanguageBox.SelectedIndex = Math.Max(0, Array.FindIndex(Loc.Languages, l => l.Code == Loc.Language));
        ServerAddressBox.Text = _settings.ServerAddress;
        GamePathBox.Text = _settings.GamePath ?? "";
        MinimizeBox.IsChecked = _settings.MinimizeOnLaunch;
        StopServerBox.IsChecked = _settings.StopServerOnExit;

        HideOverlays();
        SettingsPanel.IsVisible = true;
    }

    private async Task SaveSettingsAsync()
    {
        var language = Loc.Languages[Math.Max(0, LanguageBox.SelectedIndex)].Code;
        var address = string.IsNullOrWhiteSpace(ServerAddressBox.Text) ? "127.0.0.1:6969" : ServerAddressBox.Text.Trim();
        var gamePath = string.IsNullOrWhiteSpace(GamePathBox.Text) ? null : GamePathBox.Text.Trim();

        var languageChanged = language != Loc.Language;
        var addressChanged = address != _settings.ServerAddress;

        _settings.Language = language;
        _settings.ServerAddress = address;
        _settings.GamePath = gamePath;
        _settings.MinimizeOnLaunch = MinimizeBox.IsChecked == true;
        _settings.StopServerOnExit = StopServerBox.IsChecked == true;
        _settings.Save();

        if (languageChanged)
        {
            Loc.Apply(language);
            RefreshLocalizedTexts();
        }

        if (addressChanged || !_ready)
        {
            await InitAsync();
            return;
        }

        GameVersionText.Text = GameService.GetGameVersion(_settings.ResolveGamePath()) ?? Loc.T("gameNotFound");
        SetStatus(GameService.CheckVersionMismatch(_settings.ResolveGamePath(), _serverVersion));
        ShowMain();
    }

    private void LeaveSettings()
    {
        if (_ready) ShowMain();
        else ShowError(_lastError ?? "");
    }

    /// <summary>Тексты, которые ставятся из кода, после смены языка надо обновить руками.</summary>
    private void RefreshLocalizedTexts()
    {
        SetServerState(_serverState);
        UpdateAccount();
        UpdatePlayButton();
        ServerStatusText.Text = $"{Loc.T("local")} ({_settings.ServerAddress})";

        // перерисовать подписи профилей (Subtitle считается через Loc)
        _suppressSelection = true;
        ProfileMenuList.ItemsSource = null;
        ProfileMenuList.ItemsSource = _profiles;
        ProfileMenuList.SelectedItem = _current;
        _suppressSelection = false;
    }

    // ---------------------------------------------------------------- состояние экрана

    private void HideOverlays() =>
        LoadingPanel.IsVisible = ErrorPanel.IsVisible = CreatePanel.IsVisible = SettingsPanel.IsVisible = false;

    private void ShowLoading(string title)
    {
        HideOverlays();
        LoadingTitle.Text = title;
        LoadingDetail.Text = "";
        LoadingPanel.IsVisible = true;
    }

    private void ShowError(string text)
    {
        HideOverlays();
        _lastError = text;
        ErrorText.Text = text;
        ErrorPanel.IsVisible = true;
        UpdatePlayButton();
    }

    private void ShowMain()
    {
        HideOverlays();
        UpdatePlayButton();
    }

    private void SetStatus(string? text)
    {
        StatusText.Text = text;
        StatusText.IsVisible = !string.IsNullOrEmpty(text);
    }

    private void UpdatePlayButton()
    {
        PlayButton.Content = Loc.T(_gameRunning ? "inGame" : "play");
        PlayButton.IsEnabled = _ready && !_busy && _current is not null;
    }

    // ---------------------------------------------------------------- картинки и файлы

    /// <summary>Фон и лого берутся из файлов рядом с exe — меняй картинки без пересборки.</summary>
    private void LoadCustomImages()
    {
        var background = TryLoadImage("background.jpg", "background.png", "background.webp");
        if (background is not null)
        {
            BackgroundImage.Source = background;
            BackgroundImage.IsVisible = BackgroundShade.IsVisible = true;
        }

        var logo = TryLoadImage("logo.png", "logo.webp");
        if (logo is not null)
        {
            LogoImage.Source = logo;
            LogoImage.IsVisible = true;
            LogoText.IsVisible = false;
        }
    }

    private static Bitmap? TryLoadImage(params string[] names)
    {
        foreach (var name in names)
        {
            var path = Path.Combine(Settings.BaseDir, name);
            if (!File.Exists(path)) continue;
            try { return new Bitmap(path); }
            catch { /* битая картинка — пробуем следующую */ }
        }
        return null;
    }

    /// <summary>
    /// Текстовые файлы (.json, .log) открываем Блокнотом явно: у многих на .json
    /// висит какая-нибудь хуйня вроде Windows Media Player.
    /// </summary>
    private void OpenTextFile(string path)
    {
        if (!File.Exists(path))
        {
            SetStatus(Loc.F("fileMissing", Path.GetFileName(path)));
            return;
        }

        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { path }, UseShellExecute = false })?.Dispose();
            else
                OpenPath(path);
        }
        catch
        {
            OpenPath(path);
        }
    }

    private static void OpenPath(string path)
    {
        try
        {
            if (File.Exists(path) || Directory.Exists(path))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch
        {
            // нечем открыть — ну и хуй с ним
        }
    }
}
