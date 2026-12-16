using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SptLauncher.Services;

namespace SptLauncher;

/// <summary>
/// Окно «Моды»: список серверных (user/mods) и клиентских (BepInEx/plugins) модов с галочками.
/// Серверные моды меняются только при выключенном сервере (он держит их файлы),
/// клиентские — только когда игра не запущена.
/// Сканирование идёт в фоне: окно открывается сразу, а список появляется, когда моды прочитаны.
/// </summary>
public partial class MainWindow
{
    private ModManager _modManager = null!;
    private ModSide _modsSide = ModSide.Client;
    private List<ModEntry> _modsServer = [];
    private List<ModEntry> _modsClient = [];
    private List<ModEntry> _modsShown = [];
    private ObservableCollection<ModEntry> _modsView = [];
    private bool _modsServerRunning;
    private bool _modsGameRunning;
    private bool _modsLoading;
    private int _modsScanId;
    /// <summary>Сервер остановили из окна модов — при закрытии окна поднимаем его снова.</summary>
    private bool _modsStoppedServer;
    private string? _modsError;

    private void SetupMods()
    {
        _modManager = new ModManager(_settings);

        OpenModsButton.Click += (_, _) => ShowModsPanel();
        NavModsButton.Click += (_, _) => ShowModsPanel();
        ModsServerTab.Click += (_, _) => { _modsSide = ModSide.Server; _modsError = null; RenderMods(); };
        ModsClientTab.Click += (_, _) => { _modsSide = ModSide.Client; _modsError = null; RenderMods(); };
        ModsSearchBox.TextChanged += (_, _) => ApplyModsFilter();
        ModsRefreshButton.Click += async (_, _) => { _modsError = null; await ReloadModsAsync(); };
        ModsOpenFolderButton.Click += (_, _) =>
        {
            var dir = _modManager.FolderOf(_modsSide, enabled: true);
            Directory.CreateDirectory(dir);
            OpenPath(dir);
        };
        ModsStopServerButton.Click += (_, _) => StopServerForMods();
        CloseModsButton.Click += async (_, _) => await CloseModsAsync();
    }

    private void OnMenuMods(object? sender, RoutedEventArgs e)
    {
        AccountButton.Flyout?.Hide();
        ShowModsPanel();
    }

    private async void ShowModsPanel()
    {
        _modsError = null;
        ModsSearchBox.Text = "";
        ShowModal(ModsPanel);
        await ReloadModsAsync();
    }

    /// <summary>Перечитывает моды с диска в фоновом потоке.</summary>
    private async Task ReloadModsAsync()
    {
        var id = ++_modsScanId;
        _modsLoading = true;
        RenderMods();

        var mm = _modManager;
        try
        {
            var (server, client, serverRunning, gameRunning) = await Task.Run(() =>
                (mm.Scan(ModSide.Server), mm.Scan(ModSide.Client), mm.LocalServerRunning(), ModManager.GameRunning()));
            if (id != _modsScanId) return; // пока читали, запустили новое сканирование

            _modsServer = server;
            _modsClient = client;
            _modsServerRunning = serverRunning;
            _modsGameRunning = gameRunning;
        }
        catch (Exception ex)
        {
            if (id != _modsScanId) return;
            _modsError = ex.Message;
        }

        _modsLoading = false;
        RenderMods();
    }

    /// <summary>Рисует уже прочитанные моды: без обращения к диску.</summary>
    private void RenderMods(bool refilter = true)
    {
        ModsServerTab.Content = TabTitle("modsServerTab", _modsServer);
        ModsClientTab.Content = TabTitle("modsClientTab", _modsClient);
        ModsServerTab.Classes.Set("primary", _modsSide == ModSide.Server);
        ModsClientTab.Classes.Set("primary", _modsSide == ModSide.Client);

        var list = _modsSide == ModSide.Server ? _modsServer : _modsClient;
        var locked = _modsSide == ModSide.Server ? _modsServerRunning : _modsGameRunning;
        foreach (var m in list) m.CanToggle = !m.IsLocked && !locked && !_modsLoading;
        _modsShown = list;

        // предупреждение: что мешает менять моды на этой вкладке
        string? warning = null;
        var canStop = false;
        if (_modsSide == ModSide.Server && _modsServerRunning)
        {
            canStop = _server.StartedByUs;
            warning = Loc.T(canStop ? "modsServerRunning" : "modsServerExternal");
        }
        else if (_modsSide == ModSide.Client && _modsGameRunning)
        {
            warning = Loc.T("modsGameRunning");
        }
        else if (_modsSide == ModSide.Server && _modsStoppedServer)
        {
            warning = Loc.T("modsServerStopped");
        }
        ModsWarning.IsVisible = warning is not null && !_modsLoading;
        ModsWarningText.Text = warning ?? "";
        ModsStopServerButton.IsVisible = canStop;

        ModsHintText.Text = _modsError ?? (_modsSide == ModSide.Server
            ? Loc.F("modsHintServer", ModManager.ServerDisabledFolder)
            : Loc.F("modsHintClient", ModManager.ClientDisabledFolder));
        ModsHintText.Classes.Set("accent", _modsError is not null);
        ModsHintText.Classes.Set("muted", _modsError is null);

        if (refilter) ApplyModsFilter();
    }

    private static string TabTitle(string key, List<ModEntry> mods)
    {
        var off = mods.Count(m => !m.IsEnabled);
        return Loc.F(key, mods.Count) + (off > 0 ? Loc.F("modsOff", off) : "");
    }

    private void ApplyModsFilter()
    {
        ModsLoadingText.IsVisible = _modsLoading;
        if (_modsLoading)
        {
            ModsList.ItemsSource = null;
            ModsEmptyText.IsVisible = false;
            return;
        }

        var q = ModsSearchBox.Text?.Trim() ?? "";
        var shown = q.Length == 0
            ? _modsShown
            : _modsShown.Where(m => m.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                                    || m.FileName.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        _modsView = new ObservableCollection<ModEntry>(shown);
        ModsList.ItemsSource = _modsView;
        ModsEmptyText.IsVisible = shown.Count == 0;
    }

    private void OnModToggle(object? sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: ModEntry mod }) return;

        // пока окно было открыто, могли запустить игру или сервер — проверяем прямо перед переносом
        _modsServerRunning = _modManager.LocalServerRunning();
        _modsGameRunning = ModManager.GameRunning();
        var locked = mod.Side == ModSide.Server ? _modsServerRunning : _modsGameRunning;

        if (!locked)
        {
            try
            {
                var updated = _modManager.SetEnabled(mod, !mod.IsEnabled);
                var list = mod.Side == ModSide.Server ? _modsServer : _modsClient;
                var i = list.IndexOf(mod);
                if (i >= 0) list[i] = updated;
                _modsError = null;
                RenderMods(refilter: false); // счётчики и CanToggle, без сброса прокрутки
                // меняем только эту строку списка
                var v = _modsView.IndexOf(mod);
                if (v >= 0) _modsView[v] = updated;
                return;
            }
            catch (Exception ex)
            {
                _modsError = Loc.F("modsMoveFailed", mod.Name, ex.Message);
            }
        }
        // не получилось — галочку возвращаем как было
        if (sender is CheckBox cb) cb.IsChecked = mod.IsEnabled;
        RenderMods();
    }

    private void StopServerForMods()
    {
        _server.Stop();
        _modsStoppedServer = true;
        _modsServerRunning = false;
        _ready = false;
        SetServerState(ServerState.Offline);
        UpdatePlayButton();
        RenderMods();
    }

    private async Task CloseModsAsync()
    {
        _modsScanId++; // недочитанное сканирование больше не нужно
        _modsLoading = false;
        if (_modsStoppedServer)
        {
            _modsStoppedServer = false;
            await InitAsync();
            return;
        }
        LeaveModal();
    }
}
