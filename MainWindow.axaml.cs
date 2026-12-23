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
    private bool _ownershipMissing;

    /// <summary>Предупреждение для строки статуса: несовпадение версий важнее, потом — не нашли EFT в реестре.</summary>
    private string? StartupWarning() =>
        GameService.CheckVersionMismatch(_settings.ResolveGamePath(), _serverVersion)
        ?? (_ownershipMissing ? Loc.T("errNoLegal") : null);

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
        LoginExistingButton.Click += async (_, _) => await LoginExistingAsync();
        ConfirmCreateButton.Click += async (_, _) => await CreateProfileAsync();
        EditionBox.SelectionChanged += (_, _) => EditionDescription.Text =
            EditionBox.SelectedItem is string e && _editions.TryGetValue(e, out var d) ? d : "";

        // своя шапка окна
        TitleBar.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
        };
        TitleBar.DoubleTapped += (_, _) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        MinimizeButton.Click += (_, _) => WindowState = WindowState.Minimized;
        CloseButton.Click += (_, _) => Close();

        // карточки в центре
        ForgeCard.Click += (_, _) => OpenUrl(Links.Forge);
        GithubCard.Click += (_, _) => OpenUrl(Links.GitHub);
        ProfileCard.Click += (_, _) => AccountButton.Flyout?.ShowAt(AccountButton);

        OpenConfigButton.Click += (_, _) => OpenTextFile(Settings.FilePath);
        CancelSettingsButton.Click += (_, _) => LeaveSettings();
        SaveSettingsButton.Click += async (_, _) => await SaveSettingsAsync();

        UpdateAccount();
        SetServerState(ServerState.Connecting);

        SetupTray();
        SetupServers();
        SetupMods();
        SetupPanel();
        SingleInstance.Listen(() => Avalonia.Threading.Dispatcher.UIThread.Post(ShowFromTray));
        ApplyCardVisibility();
        // окно показалось и пару секунд прожило — значит, отрисовка в порядке (см. Program.ChooseRendering)
        Opened += (_, _) => Avalonia.Threading.DispatcherTimer.RunOnce(Program.MarkStartedOk, TimeSpan.FromSeconds(3));
        Opened += async (_, _) => await InitAsync();
        Closing += OnWindowClosing;
    }

    // ---------------------------------------------------------------- старт

    private async Task InitAsync()
    {
#if DEBUG
        // демо-режим для проверки интерфейса без сервера: SPTLL_DEMO=1 (только Debug-сборка)
        if (Environment.GetEnvironmentVariable("SPTLL_DEMO") == "1") { LoadDemo(); return; }
#endif
        _ready = false;
        UpdatePlayButton();

        var gamePath = _settings.ResolveGamePath();
        GameVersionText.Text = GameService.GetGameVersion(gamePath) ?? Loc.T("gameNotFound");
        UpdateServerLabel();

        // не блокируем: официальный лаунчер SPT реестр не проверяет, покупку проверяет установщик SPT
        _ownershipMissing = !GameService.HasLegalCopy();

        SetServerState(ServerState.Connecting);
        ShowLoading(Loc.T("connectingTitle"));
        try
        {
            _api?.Dispose();
            _api = new SptApi(_settings.CurrentAddress);

            var progress = new Progress<string>(line => LoadingDetail.Text = line);
            HidePanelLinks();
            if (Net.IsThisPc(_settings.CurrentAddress))
                SyncPanelTheme(); // до старта сервера: он отдаёт файл темы с диска

            if (Net.IsThisPc(_settings.CurrentAddress))
                await _server.EnsureRunningAsync(_api, _settings.ResolveServerExe(), progress);
            else
                await ConnectRemoteAsync();

            LoadingTitle.Text = Loc.T("loadingProfiles");
            await RefreshAsync();

            _ready = true;
            SetServerState(ServerState.Online);
            _ = LoadPanelLinksAsync();
            if (_profiles.Count == 0) ShowCreatePanel();
            else ShowMain();
        }
        catch (Exception ex)
        {
            SetServerState(ServerState.Offline);
            ShowError(ex.Message);
        }
    }

#if DEBUG
    private void LoadDemo()
    {
        _editions = new() { ["Standard"] = "Demo", ["Edge Of Darkness"] = "Demo" };
        _profiles.Clear();
        _profiles.Add(new MiniProfile { Username = "kent228", Nickname = "6767", Side = "Bear", CurrentLevel = 69,
            PrevLevelExp = 1000, CurrentExp = 1640, NextLevelExp = 2000, Edition = "Edge Of Darkness", ProfileId = "demo1" });
        _profiles.Add(new MiniProfile { Username = "test", Side = "unknown", Edition = "Standard", ProfileId = "demo2" });
        SptVersionText.Text = "4.1.6";
        GameVersionText.Text = "demo";
        UpdateServerLabel();
        _ready = true;
        SetServerState(ServerState.Online);
        SelectProfile(_profiles[0], save: false);
        ShowMain();

        // для проверки вёрстки: минимальный размер окна и открытые настройки
        if (Environment.GetEnvironmentVariable("SPTLL_DEMO_SMALL") == "1") { Width = MinWidth; Height = MinHeight; }
        if (Environment.GetEnvironmentVariable("SPTLL_DEMO_SETTINGS") == "1") ShowSettingsPanel();
        if (Environment.GetEnvironmentVariable("SPTLL_DEMO_HOST") == "1") OnHosting(null, new RoutedEventArgs());
        if (Environment.GetEnvironmentVariable("SPTLL_DEMO_ADDSERVER") == "1") OnAddServer(null, new RoutedEventArgs());
        if (Environment.GetEnvironmentVariable("SPTLL_DEMO_AVATAR") is { Length: > 0 } avatarFile)
        {
            Avatars.Set(_profiles[0], avatarFile);
            AvatarsChanged();
            if (Environment.GetEnvironmentVariable("SPTLL_DEMO_MENU") == "1")
                Avalonia.Threading.DispatcherTimer.RunOnce(() => AccountButton.Flyout?.ShowAt(AccountButton), TimeSpan.FromSeconds(1));
        }
        if (Environment.GetEnvironmentVariable("SPTLL_DEMO_MODS") is { Length: > 0 } side)
        {
            _modsSide = side == "server" ? Services.ModSide.Server : Services.ModSide.Client;
            ShowModsPanel();
        }
    }
#endif

    private async Task RefreshAsync()
    {
        if (_api is null) return;

        _serverVersion = await _api.GetVersionAsync();
        SptVersionText.Text = _serverVersion ?? "—";
        _editions = await _api.GetEditionsAsync();

        var wanted = _current?.Username
                     ?? (_settings.LastProfiles.TryGetValue(_settings.CurrentAddress, out var last) ? last
                         : _settings.SelectedRemote is null ? _settings.LastProfile : null);
        var list = await _api.GetProfilesAsync();
        // список спрятан админом: свой профиль спрашиваем по имени, с которым входили сюда в прошлый раз
        if (_api.ProfilesHidden && list.Count == 0 && !string.IsNullOrEmpty(wanted)
            && await _api.GetProfileAsync(wanted) is { } own)
            list.Add(own);

        _suppressSelection = true;
        _profiles.Clear();
        foreach (var p in list) _profiles.Add(p);
        _suppressSelection = false;

        SelectProfile(_profiles.FirstOrDefault(p => p.Username == wanted) ?? _profiles.FirstOrDefault(), save: false);

        SetStatus(StartupWarning());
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
            _settings.LastProfiles[_settings.CurrentAddress] = profile.Username;
            _settings.Save();
        }

        UpdateAccount();
        UpdatePlayButton();
    }

    private void UpdateAccount()
    {
        AccountName.Text = _current?.DisplayName ?? Loc.T("noProfile");
        AvatarText.Text = _current?.Initial ?? "?";

        // карточка профиля в центре
        ProfileCardInitial.Text = _current?.Initial ?? "?";
        ProfileCardSide.Text = _current?.SideLabel ?? "";
        ProfileCardName.Text = _current?.DisplayName ?? Loc.T("cardProfileEmpty");
        ProfileCardSub.Text = _current is null ? Loc.T("cardProfileTitle") : $"{_current.Subtitle}  ·  {_current.Edition}";
        var progress = _current?.HasCharacter == true ? _current.LevelProgress : 0;
        ProfileCardXpBar.Value = progress;
        ProfileCardXp.Text = _current?.HasCharacter == true ? Loc.F("cardProfileXp", (int)progress) : "";

        UpdateAvatar();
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
        ExitForReal();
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
            _settings.LastProfiles[_settings.CurrentAddress] = profile.Username;
            _settings.Save();

            SetStatus(Loc.T("patchingGame"));
            var runtime = Path.GetDirectoryName(_settings.ResolveServerExe())!;
            await Task.Run(() => GamePatcher.Apply(gamePath, runtime));

            GameService.Launch(gamePath, fresh.ProfileId, _settings.CurrentAddress);
            SetStatus(null);
            _gameRunning = true;
            UpdatePlayButton();
            if (_settings.MinimizeOnLaunch)
            {
                if (_settings.CloseToTray) HideToTray();
                else WindowState = WindowState.Minimized;
            }

            await GameService.WaitForExitAsync();

            _gameRunning = false;
            ShowFromTray();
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
        LoginExistingBlock.IsVisible = _api?.ProfilesHidden == true;
        EditionBox.ItemsSource = _editions.Keys.ToList();
        EditionBox.SelectedItem = _editions.Keys.FirstOrDefault(k => k.Contains("Standard")) ?? _editions.Keys.FirstOrDefault();

        ShowModal(CreatePanel);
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
            _settings.LastProfiles[_settings.CurrentAddress] = username;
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

    /// <summary>Вход в существующий профиль по имени — когда сервер не показывает список профилей.</summary>
    private async Task LoginExistingAsync()
    {
        if (_api is null) return;
        var username = UsernameBox.Text?.Trim() ?? "";
        if (username.Length < 3) { ShowCreateError(Loc.T("errLoginShort")); return; }

        LoginExistingButton.IsEnabled = false;
        try
        {
            if (await _api.GetProfileAsync(username) is not { } profile)
            {
                ShowCreateError(Loc.T("errProfileNotFound"));
                return;
            }

            _suppressSelection = true;
            if (_profiles.FirstOrDefault(p => p.Username == profile.Username) is { } known) _profiles.Remove(known);
            _profiles.Add(profile);
            _suppressSelection = false;
            SelectProfile(profile, save: true);
            ShowMain();
        }
        catch (Exception ex)
        {
            ShowCreateError(ex.Message);
        }
        finally
        {
            LoginExistingButton.IsEnabled = true;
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
        FillThemeBox();
        ServerAddressBox.Text = _settings.ServerAddress;
        GamePathBox.Text = _settings.GamePath ?? "";
        MinimizeBox.IsChecked = _settings.MinimizeOnLaunch;
        CloseToTrayBox.IsChecked = _settings.CloseToTray;
        ShowForgeCardBox.IsChecked = _settings.ShowForgeCard;
        ShowProfileCardBox.IsChecked = _settings.ShowProfileCard;
        ShowGithubCardBox.IsChecked = _settings.ShowGithubCard;
        StopServerBox.IsChecked = _settings.StopServerOnExit;
        ThemeServerPanelBox.IsChecked = _settings.ThemeServerPanel;

        ShowModal(SettingsPanel);
    }

    private async Task SaveSettingsAsync()
    {
        var language = Loc.Languages[Math.Max(0, LanguageBox.SelectedIndex)].Code;
        var address = Settings.NormalizeAddress(ServerAddressBox.Text);
        var gamePath = string.IsNullOrWhiteSpace(GamePathBox.Text) ? null : GamePathBox.Text.Trim();

        var languageChanged = language != Loc.Language;
        var addressChanged = address != _settings.ServerAddress;
        var theme = AppTheme.Codes[Math.Max(0, ThemeBox.SelectedIndex)];

        _settings.Theme = theme;
        if (theme != AppTheme.Current) AppTheme.Apply(theme);

        _settings.Language = language;
        _settings.ServerAddress = address;
        _settings.GamePath = gamePath;
        _settings.MinimizeOnLaunch = MinimizeBox.IsChecked == true;
        _settings.CloseToTray = CloseToTrayBox.IsChecked == true;
        _settings.ShowForgeCard = ShowForgeCardBox.IsChecked == true;
        _settings.ShowProfileCard = ShowProfileCardBox.IsChecked == true;
        _settings.ShowGithubCard = ShowGithubCardBox.IsChecked == true;
        ApplyCardVisibility();
        _settings.StopServerOnExit = StopServerBox.IsChecked == true;
        _settings.ThemeServerPanel = ThemeServerPanelBox.IsChecked == true;
        _settings.Save();
        if (Net.IsThisPc(_settings.CurrentAddress)) SyncPanelTheme(); // в браузере видно после F5

        if (languageChanged)
        {
            Loc.Apply(language);
            RefreshLocalizedTexts();
        }

        RebuildServerChoices();
        UpdateServerLabel();

        // адрес локального сервера важен, только если сейчас выбран локальный
        if ((addressChanged && _settings.SelectedRemote is null) || !_ready)
        {
            await InitAsync();
            return;
        }

        GameVersionText.Text = GameService.GetGameVersion(_settings.ResolveGamePath()) ?? Loc.T("gameNotFound");
        SetStatus(StartupWarning());
        ShowMain();
    }

    /// <summary>Карточки Forge и GitHub можно скрыть в настройках; оставшиеся растягиваются ровно.</summary>
    private void ApplyCardVisibility()
    {
        ForgeCard.IsVisible = _settings.ShowForgeCard;
        ProfileCard.IsVisible = _settings.ShowProfileCard;
        GithubCard.IsVisible = _settings.ShowGithubCard;

        var visible = new Control[] { ForgeCard, ProfileCard, GithubCard }.Where(c => c.IsVisible).ToList();
        for (var i = 0; i < visible.Count; i++)
            visible[i].Margin = i < visible.Count - 1 ? new Avalonia.Thickness(0, 0, 18, 0) : new Avalonia.Thickness(0);

        // все карточки скрыты — главный экран просто чистый фон
        HomePanel.Columns = Math.Max(1, visible.Count);
        HomePanel.MaxWidth = 384 * Math.Max(1, visible.Count);
    }

    private void FillThemeBox()
    {
        ThemeBox.ItemsSource = AppTheme.Codes
            .Select(c => Loc.T("theme" + char.ToUpperInvariant(c[0]) + c[1..]))
            .ToList();
        ThemeBox.SelectedIndex = Math.Max(0, Array.IndexOf(AppTheme.Codes, AppTheme.Current));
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
        UpdateTrayTexts();
        RebuildServerChoices();
        UpdateServerLabel();

        // перерисовать подписи профилей (Subtitle считается через Loc)
        _suppressSelection = true;
        ProfileMenuList.ItemsSource = null;
        ProfileMenuList.ItemsSource = _profiles;
        ProfileMenuList.SelectedItem = _current;
        _suppressSelection = false;
    }

    // ---------------------------------------------------------------- состояние экрана

    private void HideOverlays() =>
        HomePanel.IsVisible = LoadingPanel.IsVisible = ErrorPanel.IsVisible =
            CreatePanel.IsVisible = SettingsPanel.IsVisible = AddServerPanel.IsVisible =
            HostPanel.IsVisible = ModsPanel.IsVisible = ModalBackdrop.IsVisible = false;

    /// <summary>Модальное окно поверх всего лаунчера, под ним затемнённый главный экран.</summary>
    private void ShowModal(Control panel)
    {
        HideOverlays();
        HomePanel.IsVisible = _ready;
        ModalBackdrop.IsVisible = true;
        panel.IsVisible = true;
    }

    private void ShowLoading(string title)
    {
        HideOverlays();
        LoadingTitle.Text = title;
        LoadingDetail.Text = "";
        LoadingPanel.IsVisible = true;
    }

    private void ShowError(string text)
    {
        _lastError = text;
        ErrorText.Text = text;
        ShowModal(ErrorPanel);

        // копия ошибки в файл — чтобы человек мог просто скопировать её в комментарий
        try
        {
            File.WriteAllText(Settings.ErrorLogPath,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  SPT Live Launcher {LauncherVersionText.Text}\n\n{text}\n");
        }
        catch { /* нет прав на запись — не страшно */ }
        UpdatePlayButton();
    }

    private void ShowMain()
    {
        HideOverlays();
        HomePanel.IsVisible = true;
        UpdatePlayButton();
    }

    private void SetStatus(string? text)
    {
        StatusText.Text = text;
        StatusText.IsVisible = !string.IsNullOrEmpty(text);
    }

    private void UpdatePlayButton()
    {
        PlayText.Text = Loc.T(_gameRunning ? "inGame" : "play");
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
            BackgroundImage.IsVisible = BackgroundTint.IsVisible = BackgroundShade.IsVisible = true;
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

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch { /* нет браузера по умолчанию — ну и ладно */ }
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
