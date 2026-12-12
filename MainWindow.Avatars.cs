using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace SptLauncher;

/// <summary>
/// Аватарки профилей: «Сменить аватарку…» в меню аккаунта выбирает картинку с компа,
/// она показывается в кнопке аккаунта, в списке профилей и на карточке профиля.
/// </summary>
public partial class MainWindow
{
    private static readonly FilePickerFileType ImageFiles = new("Images")
    {
        Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp"],
    };

    /// <summary>Аватарка текущего профиля — в кнопке аккаунта, на карточке и в меню.</summary>
    private void UpdateAvatar()
    {
        var avatar = _current?.Avatar;
        AvatarImage.Source = ProfileCardAvatar.Source = avatar;
        AvatarImage.IsVisible = ProfileCardAvatar.IsVisible = avatar is not null;
        AvatarText.IsVisible = ProfileCardInitial.IsVisible = avatar is null;

        AvatarMenuButton.IsVisible = _current is not null;
        AvatarRemoveMenuButton.IsVisible = avatar is not null;
    }

    private async void OnMenuAvatar(object? sender, RoutedEventArgs e)
    {
        AccountButton.Flyout?.Hide();
        if (_current is not { } profile) return;

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("avatarPickTitle"),
            AllowMultiple = false,
            FileTypeFilter = [ImageFiles],
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path is null) return;

        try
        {
            Avatars.Set(profile, path);
            SetStatus(null);
        }
        catch (Exception ex)
        {
            SetStatus(Loc.F("errAvatar", ex.Message));
        }
        AvatarsChanged();
    }

    private void OnMenuAvatarRemove(object? sender, RoutedEventArgs e)
    {
        AccountButton.Flyout?.Hide();
        if (_current is not { } profile) return;
        try
        {
            Avatars.Remove(profile);
        }
        catch (Exception ex)
        {
            SetStatus(Loc.F("errAvatar", ex.Message));
        }
        AvatarsChanged();
    }

    private void AvatarsChanged()
    {
        UpdateAvatar();
        // профили не сообщают об изменениях — пересоздаём строки списка
        _suppressSelection = true;
        ProfileMenuList.ItemsSource = null;
        ProfileMenuList.ItemsSource = _profiles;
        ProfileMenuList.SelectedItem = _current;
        _suppressSelection = false;
    }
}
