using Avalonia.Controls;
using Avalonia.Interactivity;
using SptLauncher.Services;

namespace SptLauncher;

/// <summary>
/// Веб-панель сервера SPT (https://адрес/): кнопки в сайдбаре — сама панель и страницы
/// настроек модов (SAIN, ABPS и т.п.), плюс тема панели в стиле лаунчера.
/// </summary>
public partial class MainWindow
{
    private void SetupPanel()
    {
        ServerPanelButton.Click += (_, _) => OpenPanel("/");
    }

    /// <summary>После подключения к серверу: есть ли у него панель и какие моды туда добавили страницы.</summary>
    private async Task LoadPanelLinksAsync()
    {
        var api = _api;
        var links = api is null ? null : await api.GetPanelLinksAsync();
        if (api != _api) return; // пока ждали, переключились на другой сервер

        PanelLinks.IsVisible = links is not null;
        ModPagesMenu.Items.Clear();
        foreach (var link in links ?? [])
        {
            var item = new MenuItem { Header = link.Title, Tag = link };
            ToolTip.SetTip(item, link.Description);
            item.Click += OnPanelLinkClick;
            ModPagesMenu.Items.Add(item);
        }
        ModPagesButton.IsVisible = links is { Count: > 0 };
    }

    // флайауты не попадают в name scope окна — берём меню прямо с кнопки
    private MenuFlyout ModPagesMenu => (MenuFlyout)ModPagesButton.Flyout!;

    private void HidePanelLinks()
    {
        PanelLinks.IsVisible = false;
        ModPagesMenu.Items.Clear();
    }

    private void OnPanelLinkClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: PanelLink link }) OpenPanel(link.Path);
    }

    private void OpenPanel(string path)
    {
        if (_api is null) return;
        OpenUrl("https://" + _api.Address + path);
    }

    /// <summary>Дописать/убрать нашу тему в файле стилей локального сервера.</summary>
    private void SyncPanelTheme()
    {
        var error = PanelTheme.Sync(_settings);
        if (error is not null) System.Diagnostics.Trace.WriteLine("panel theme: " + error);
    }
}
