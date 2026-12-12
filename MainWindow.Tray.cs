using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using SptLauncher.Services;

namespace SptLauncher;

/// <summary>
/// Иконка в трее. Крестик (если включено в настройках) прячет окно в трей, а не закрывает лаунчер:
/// сервер продолжает работать. По-настоящему лаунчер закрывается через «Выйти» в трее
/// или «Закрыть лаунчер» в меню аккаунта.
/// </summary>
public partial class MainWindow
{
    private TrayIcon? _tray;
    private NativeMenuItem? _trayOpen;
    private NativeMenuItem? _trayPlay;
    private NativeMenuItem? _trayExit;
    private bool _reallyClosing;

    private void SetupTray()
    {
        _trayOpen = new NativeMenuItem();
        _trayOpen.Click += (_, _) => ShowFromTray();

        _trayPlay = new NativeMenuItem();
        _trayPlay.Click += async (_, _) =>
        {
            ShowFromTray(); // чтобы было видно ошибки, если что-то пойдёт не так
            await PlayAsync();
        };

        _trayExit = new NativeMenuItem();
        _trayExit.Click += (_, _) => ExitForReal();

        var menu = new NativeMenu();
        menu.Add(_trayOpen);
        menu.Add(_trayPlay);
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(_trayExit);

        using var iconStream = AssetLoader.Open(new Uri("avares://SPT.LiveLauncher/assets/icon.ico"));
        _tray = new TrayIcon
        {
            Icon = new WindowIcon(iconStream),
            ToolTipText = "SPT Live Launcher",
            Menu = menu,
            IsVisible = true,
        };
        _tray.Clicked += (_, _) => ShowFromTray();

        if (Application.Current is { } app)
            TrayIcon.SetIcons(app, new TrayIcons { _tray });

        UpdateTrayTexts();
    }

    private void UpdateTrayTexts()
    {
        if (_trayOpen is null || _trayPlay is null || _trayExit is null) return;
        _trayOpen.Header = Loc.T("trayOpen");
        _trayPlay.Header = Loc.T("trayPlay");
        _trayExit.Header = Loc.T("trayExit");
    }

    private void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void HideToTray() => Hide();

    /// <summary>Закрыть лаунчер по-настоящему, мимо трея.</summary>
    private void ExitForReal()
    {
        // пока идёт игра, лаунчер не закрываем: иначе сервер останется висеть без хозяина
        if (IsGameRunning())
        {
            ShowFromTray();
            SetStatus(Loc.T("exitGameRunning"));
            return;
        }
        _reallyClosing = true;
        Close();
    }

    /// <summary>Игра запущена: нашей кнопкой «Играть» или как угодно ещё.</summary>
    private bool IsGameRunning() => _gameRunning || ModManager.GameRunning();

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        // крестик / Alt+F4 — в трей; выключение Windows и «Выйти» — закрываем по-настоящему
        var userClose = e.CloseReason is WindowCloseReason.WindowClosing or WindowCloseReason.Undefined;
        if (!_reallyClosing && _settings.CloseToTray && userClose)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        // трей выключен и жмут крестик посреди игры — тоже не закрываемся
        if (!_reallyClosing && userClose && IsGameRunning())
        {
            e.Cancel = true;
            SetStatus(Loc.T("exitGameRunning"));
            return;
        }

        if (_settings.StopServerOnExit && !IsGameRunning()) _server.Stop();

        if (_tray is not null)
        {
            _tray.IsVisible = false;
            _tray.Dispose();
            _tray = null;
        }
    }
}
