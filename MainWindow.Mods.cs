using Avalonia.Controls;
using Avalonia.Interactivity;
using SptLauncher.Services;

namespace SptLauncher;

/// <summary>
/// Окно «Моды»: список серверных (user/mods) и клиентских (BepInEx/plugins) модов с галочками.
/// Серверные моды меняются только при выключенном сервере (он держит их файлы),
/// клиентские — только когда игра не запущена.
/// </summary>
public partial class MainWindow
{
    private ModManager _modManager = null!;
    private ModSide _modsSide = ModSide.Client;
    private List<ModEntry> _modsShown = [];
    /// <summary>Сервер остановили из окна модов — при закрытии окна поднимаем его снова.</summary>
    private bool _modsStoppedServer;
    private string? _modsError;

    private void SetupMods()
    {
        _modManager = new ModManager(_settings);

        OpenModsButton.Click += (_, _) => ShowModsPanel();
        ModsServerTab.Click += (_, _) => { _modsSide = ModSide.Server; _modsError = null; RefreshMods(); };
        ModsClientTab.Click += (_, _) => { _modsSide = ModSide.Client; _modsError = null; RefreshMods(); };
        ModsSearchBox.TextChanged += (_, _) => ApplyModsFilter();
        ModsRefreshButton.Click += (_, _) => { _modsError = null; RefreshMods(); };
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

    private void ShowModsPanel()
    {
        _modsError = null;
        ModsSearchBox.Text = "";
        RefreshMods();
        ShowModal(ModsPanel);
    }

    private void RefreshMods()
    {
        var server = _modManager.Scan(ModSide.Server);
        var client = _modManager.Scan(ModSide.Client);

        ModsServerTab.Content = TabTitle("modsServerTab", server);
        ModsClientTab.Content = TabTitle("modsClientTab", client);
        ModsServerTab.Classes.Set("primary", _modsSide == ModSide.Server);
        ModsClientTab.Classes.Set("primary", _modsSide == ModSide.Client);

        var serverRunning = _modManager.LocalServerRunning();
        var gameRunning = ModManager.GameRunning();

        var list = _modsSide == ModSide.Server ? server : client;
        var locked = _modsSide == ModSide.Server ? serverRunning : gameRunning;
        foreach (var m in list) m.CanToggle = !m.IsLocked && !locked;
        _modsShown = list;

        // предупреждение: что мешает менять моды на этой вкладке
        string? warning = null;
        var canStop = false;
        if (_modsSide == ModSide.Server && serverRunning)
        {
            canStop = _server.StartedByUs;
            warning = Loc.T(canStop ? "modsServerRunning" : "modsServerExternal");
        }
        else if (_modsSide == ModSide.Client && gameRunning)
        {
            warning = Loc.T("modsGameRunning");
        }
        else if (_modsSide == ModSide.Server && _modsStoppedServer)
        {
            warning = Loc.T("modsServerStopped");
        }
        ModsWarning.IsVisible = warning is not null;
        ModsWarningText.Text = warning ?? "";
        ModsStopServerButton.IsVisible = canStop;

        ModsHintText.Text = _modsError ?? (_modsSide == ModSide.Server
            ? Loc.F("modsHintServer", ModManager.ServerDisabledFolder)
            : Loc.F("modsHintClient", ModManager.ClientDisabledFolder));
        ModsHintText.Classes.Set("accent", _modsError is not null);
        ModsHintText.Classes.Set("muted", _modsError is null);

        ApplyModsFilter();
    }

    private static string TabTitle(string key, List<ModEntry> mods)
    {
        var off = mods.Count(m => !m.IsEnabled);
        return Loc.F(key, mods.Count) + (off > 0 ? Loc.F("modsOff", off) : "");
    }

    private void ApplyModsFilter()
    {
        var q = ModsSearchBox.Text?.Trim() ?? "";
        var shown = q.Length == 0
            ? _modsShown
            : _modsShown.Where(m => m.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                                    || m.FileName.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        ModsList.ItemsSource = shown;
        ModsEmptyText.IsVisible = shown.Count == 0;
    }

    private void OnModToggle(object? sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: ModEntry mod }) return;
        try
        {
            _modManager.SetEnabled(mod, !mod.IsEnabled);
            _modsError = null;
        }
        catch (Exception ex)
        {
            _modsError = Loc.F("modsMoveFailed", mod.Name, ex.Message);
        }
        RefreshMods();
    }

    private void StopServerForMods()
    {
        _server.Stop();
        _modsStoppedServer = true;
        _ready = false;
        SetServerState(ServerState.Offline);
        UpdatePlayButton();
        RefreshMods();
    }

    private async Task CloseModsAsync()
    {
        if (_modsStoppedServer)
        {
            _modsStoppedServer = false;
            await InitAsync();
            return;
        }
        LeaveModal();
    }
}
