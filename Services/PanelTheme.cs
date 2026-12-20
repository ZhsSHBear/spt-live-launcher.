using System.Reflection;
using System.Text;

namespace SptLauncher.Services;

/// <summary>
/// Тема веб-панели сервера SPT (https://127.0.0.1:6969/) в стиле лаунчера.
/// Наш CSS дописывается отдельным помеченным блоком в конец spt-theme.css сервера —
/// оригинальные правила не трогаются. Выключил галочку — блок вырезается, файл как был.
/// Обновление SPT перезапишет файл — лаунчер при следующем старте допишет блок снова.
/// </summary>
public static class PanelTheme
{
    private const string Begin = "/* >>> tushonka-panel-theme (SPT Live Launcher). Delete this block to restore the default look. */";
    private const string End = "/* <<< tushonka-panel-theme */";
    private const string FontsBegin = "/* >>> tushonka-panel-fonts */";
    private const string FontsEnd = "/* <<< tushonka-panel-fonts */";

    public static string CssPath(Settings s) => Path.Combine(
        Path.GetDirectoryName(s.ResolveServerExe())!,
        "SPT_Data", "wwwroot", "SPTarkov.Server.Web", "css", "spt-theme.css");

    /// <summary>
    /// Приводит файл темы сервера к настройке: дописывает или вырезает наш блок.
    /// Возвращает null, если всё ок (или файла нет — старый сервер/чужой), иначе текст ошибки.
    /// </summary>
    public static string? Sync(Settings s)
    {
        try
        {
            var path = CssPath(s);
            if (!File.Exists(path)) return null;

            var text = File.ReadAllText(path);
            var clean = Strip(Strip(text, FontsBegin, FontsEnd), Begin, End);
            string wanted;
            if (s.ThemeServerPanel)
            {
                // @import работает только в самом начале файла — шрифты отдельным блоком сверху
                // в SPT 4.1.7 панель переделали — у неё есть sic.css и своя версия темы
                var isNewPanel = File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "sic.css"));
                var (imports, css) = Build(s.Theme, isNewPanel ? "tushonka-panel-sic.css" : "tushonka-panel.css");
                wanted = FontsBegin + "\n" + imports + "\n" + FontsEnd + "\n" + clean
                         + "\n" + Begin + "\n" + css + "\n" + End + "\n";
            }
            else wanted = clean;
            if (wanted == text) return null;

            // файл чистый (первый раз или SPT обновился) — сохраняем свежий оригинал
            if (clean == text) File.Copy(path, path + ".bak", overwrite: true);

            File.WriteAllText(path, wanted, new UTF8Encoding(false));
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    /// <summary>
    /// Вырезает наш блок ровно в том виде, как его вставили (с переводом строки перед ним и после),
    /// так что остальной файл остаётся байт в байт.
    /// </summary>
    private static string Strip(string text, string begin, string end)
    {
        var start = text.IndexOf(begin, StringComparison.Ordinal);
        if (start < 0) return text;
        var stop = text.IndexOf(end, start, StringComparison.Ordinal);
        var after = stop < 0 ? text.Length : stop + end.Length;
        if (after < text.Length && text[after] == '\n') after++;
        if (start > 0 && text[start - 1] == '\n') start--;
        return text[..start] + text[after..];
    }

    /// <summary>Наш CSS с акцентом текущей темы лаунчера: отдельно @import шрифтов и сами правила.</summary>
    private static (string Imports, string Css) Build(string? theme, string file)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(file)
                           ?? throw new InvalidOperationException(file + " not embedded");
        using var reader = new StreamReader(stream);
        var css = reader.ReadToEnd();

        var imports = string.Join("\n", css.Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where(l => l.TrimStart().StartsWith("@import", StringComparison.Ordinal)));
        css = string.Join("\n", css.Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where(l => !l.TrimStart().StartsWith("@import", StringComparison.Ordinal)));

        var (accent, hover) = AppTheme.AccentOf(theme);
        return (imports, css
            .Replace("--tsh-accent: #b8a77a;", $"--tsh-accent: {accent};")
            .Replace("--tsh-accent-rgb: 184, 167, 122;", $"--tsh-accent-rgb: {Rgb(accent)};")
            .Replace("--tsh-accent-strong: #d6c596;", $"--tsh-accent-strong: {hover};")
            .Replace("#9c8d63", accent));
    }

    private static string Rgb(string hex)
    {
        var h = hex.TrimStart('#');
        if (h.Length == 8) h = h[2..];
        return $"{Convert.ToInt32(h[..2], 16)}, {Convert.ToInt32(h[2..4], 16)}, {Convert.ToInt32(h[4..6], 16)}";
    }
}
