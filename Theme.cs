using Avalonia;
using Avalonia.Media;

namespace SptLauncher;

/// <summary>
/// Цветовые темы. Цвета кладутся в ресурсы приложения как "T.имя"
/// и берутся в XAML через {DynamicResource T.имя}, так что тема меняется на лету.
/// </summary>
public static class AppTheme
{
    public static readonly string[] Codes = ["teal", "classic", "midnight"];

    public static string Current { get; private set; } = "teal";

    private sealed record Palette(
        string Glow,        // отсвет в углу главного экрана
        string Tint,        // подкраска фоновой картинки (ARGB)
        string Accent,      // рамки, полоски, выделение
        string AccentHover,
        string TileTop, string TileBottom,   // плитка игры и аватарка в карточке
        string BtnTop, string BtnBottom,     // кнопка «Играть»
        string BtnText,
        string CardTop, string CardTop2);    // шапки карточек

    private static readonly Dictionary<string, Palette> Palettes = new()
    {
        // бирюзовая — как было с самого начала
        ["teal"] = new("#22352F", "#00000000", "#9FC7B6", "#B9DCCD",
            "#D3E3DA", "#5F7D70", "#E6EFEA", "#94B1A5", "#22302A", "#24352F", "#20302B"),
        // классика — тёплая, жёлто-песочная
        ["classic"] = new("#3D2C17", "#5C3F2A0C", "#C9C29A", "#DDD6AE",
            "#DED7B6", "#726A4F", "#EFE9CD", "#B2A77E", "#4A3F35", "#36291A", "#2E2A20"),
        // полночь — тёмно-синяя
        ["midnight"] = new("#1B2742", "#6A0A1A40", "#8FA9D6", "#AEC3E8",
            "#CBD6EB", "#4D5F82", "#DEE5F2", "#8193B5", "#1D2537", "#1C2639", "#1B2232"),
    };

    /// <summary>Акцент темы (#RRGGBB) и его светлый вариант — для веб-панели сервера.</summary>
    public static (string Accent, string Hover) AccentOf(string? code)
    {
        var p = code is not null && Palettes.TryGetValue(code, out var found) ? found : Palettes["teal"];
        return (p.Accent, p.AccentHover);
    }

    public static void Apply(string? code)
    {
        Current = code is not null && Palettes.ContainsKey(code) ? code : "teal";
        var p = Palettes[Current];
        var r = Application.Current?.Resources;
        if (r is null) return;

        r["T.Glow"] = Color.Parse(p.Glow);
        r["T.Tint"] = new SolidColorBrush(Color.Parse(p.Tint));
        r["T.Accent"] = new SolidColorBrush(Color.Parse(p.Accent));
        r["T.AccentHover"] = new SolidColorBrush(Color.Parse(p.AccentHover));
        r["T.TileTop"] = Color.Parse(p.TileTop);
        r["T.TileBottom"] = Color.Parse(p.TileBottom);
        r["T.BtnTop"] = Color.Parse(p.BtnTop);
        r["T.BtnBottom"] = Color.Parse(p.BtnBottom);
        r["T.BtnText"] = new SolidColorBrush(Color.Parse(p.BtnText));
        r["T.CardTop"] = Color.Parse(p.CardTop);
        r["T.CardTop2"] = Color.Parse(p.CardTop2);
    }
}
