using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace SptLauncher.Services;

public enum ModSide { Server, Client }

/// <summary>Один мод: папка в user/mods или папка/dll в BepInEx/plugins.</summary>
public sealed class ModEntry
{
    public required string Name { get; init; }
    public string? Version { get; init; }
    /// <summary>Имя папки или dll на диске.</summary>
    public required string FileName { get; init; }
    public required string FullPath { get; init; }
    public required ModSide Side { get; init; }
    public bool IsEnabled { get; init; }
    /// <summary>Ядро SPT: выключать нельзя, без него игра не запустится.</summary>
    public bool IsLocked { get; init; }
    public bool IsFile { get; init; }

    /// <summary>Можно ли щёлкать галочку прямо сейчас (выставляет окно модов).</summary>
    public bool CanToggle { get; set; }

    /// <summary>Вторая строка: версия и имя на диске (если оно отличается от названия).</summary>
    public string Details
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Version)) parts.Add("v" + Version.TrimStart('v', 'V'));
            if (!string.Equals(Name, FileName, StringComparison.OrdinalIgnoreCase)) parts.Add(FileName);
            return string.Join("  ·  ", parts);
        }
    }

    public bool HasDetails => Details.Length > 0;

    /// <summary>Выключенные моды в списке приглушены.</summary>
    public double RowOpacity => IsEnabled ? 1.0 : 0.5;
}

/// <summary>
/// Список модов и их включение/выключение. Выключенный мод просто переносится в соседнюю папку
/// (user/mods_disabled или BepInEx/plugins_disabled), которую ни SPT, ни BepInEx не читают.
/// Ничего не удаляется: включил обратно — мод вернулся на место как был.
/// </summary>
public sealed class ModManager(Settings settings)
{
    public const string ServerDisabledFolder = "mods_disabled";
    public const string ClientDisabledFolder = "plugins_disabled";

    // клиентские папки SPT, без которых игра не работает
    private static readonly HashSet<string> CoreClient = new(StringComparer.OrdinalIgnoreCase) { "spt", "sptushonka" };

    public string ServerRuntime => Path.GetDirectoryName(settings.ResolveServerExe())!;
    public string ServerMods => Path.Combine(ServerRuntime, "user", "mods");
    public string ServerDisabled => Path.Combine(ServerRuntime, "user", ServerDisabledFolder);
    public string ClientPlugins => Path.Combine(settings.ResolveGamePath(), "BepInEx", "plugins");
    public string ClientDisabled => Path.Combine(settings.ResolveGamePath(), "BepInEx", ClientDisabledFolder);

    public string FolderOf(ModSide side, bool enabled) => side == ModSide.Server
        ? enabled ? ServerMods : ServerDisabled
        : enabled ? ClientPlugins : ClientDisabled;

    public List<ModEntry> Scan(ModSide side)
    {
        var result = new List<ModEntry>();
        foreach (var enabled in new[] { true, false })
        {
            var dir = FolderOf(side, enabled);
            if (!Directory.Exists(dir)) continue;

            foreach (var sub in SafeEnum(() => Directory.EnumerateDirectories(dir)))
                result.Add(side == ModSide.Server ? ReadServerMod(sub, enabled) : ReadClientFolder(sub, enabled));

            if (side == ModSide.Client)
                foreach (var dll in SafeEnum(() => Directory.EnumerateFiles(dir, "*.dll")))
                    result.Add(ReadClientDll(dll, enabled));
        }

        return result
            .OrderBy(m => m.IsLocked ? 0 : 1)
            .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Переносит мод в «выключенные» или обратно и возвращает его новую запись
    /// (без пересканирования всех модов). Бросает исключение с понятным текстом.
    /// </summary>
    public ModEntry SetEnabled(ModEntry mod, bool enable)
    {
        if (mod.IsLocked || mod.IsEnabled == enable) return mod;

        var targetDir = FolderOf(mod.Side, enable);
        Directory.CreateDirectory(targetDir);
        var target = Path.Combine(targetDir, mod.FileName);
        if (File.Exists(target) || Directory.Exists(target))
            throw new IOException(Loc.F("modsTargetExists", mod.FileName, targetDir));

        if (mod.IsFile) File.Move(mod.FullPath, target);
        else Directory.Move(mod.FullPath, target);

        return new ModEntry
        {
            Name = mod.Name,
            Version = mod.Version,
            FileName = mod.FileName,
            FullPath = target,
            Side = mod.Side,
            IsEnabled = enable,
            IsLocked = mod.IsLocked,
            IsFile = mod.IsFile,
        };
    }

    public static bool GameRunning() => Process.GetProcessesByName("EscapeFromTarkov").Length > 0;

    public bool LocalServerRunning() =>
        Process.GetProcessesByName(Path.GetFileNameWithoutExtension(settings.ResolveServerExe())).Length > 0;

    // ------------------------------------------------------------ чтение модов

    private static ModEntry ReadServerMod(string dir, bool enabled)
    {
        var folder = Path.GetFileName(dir);
        // главная dll мода обычно называется как папка; иначе берём первую попавшуюся
        var dll = SafeEnum(() => Directory.EnumerateFiles(dir, "*.dll"))
            .OrderBy(f => string.Equals(Path.GetFileNameWithoutExtension(f), folder, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .FirstOrDefault();
        return new ModEntry
        {
            Name = folder,
            Version = dll is null ? null : FileVersion(dll),
            FileName = folder,
            FullPath = dir,
            Side = ModSide.Server,
            IsEnabled = enabled,
        };
    }

    private static ModEntry ReadClientFolder(string dir, bool enabled)
    {
        var folder = Path.GetFileName(dir);
        var plugin = SafeEnum(() => Directory.EnumerateFiles(dir, "*.dll", SearchOption.AllDirectories))
            .Take(30)
            .Select(ReadBepInPlugin)
            .FirstOrDefault(p => p is not null);
        return new ModEntry
        {
            Name = plugin?.Name ?? folder,
            Version = plugin?.Version,
            FileName = folder,
            FullPath = dir,
            Side = ModSide.Client,
            IsEnabled = enabled,
            IsLocked = CoreClient.Contains(folder),
        };
    }

    private static ModEntry ReadClientDll(string dll, bool enabled)
    {
        var plugin = ReadBepInPlugin(dll);
        return new ModEntry
        {
            Name = plugin?.Name ?? Path.GetFileNameWithoutExtension(dll),
            Version = plugin?.Version ?? FileVersion(dll),
            FileName = Path.GetFileName(dll),
            FullPath = dll,
            Side = ModSide.Client,
            IsEnabled = enabled,
            IsFile = true,
        };
    }

    private static string? FileVersion(string dll)
    {
        try
        {
            var v = FileVersionInfo.GetVersionInfo(dll).FileVersion;
            if (string.IsNullOrWhiteSpace(v)) return null;
            // 1.2.0.0 → 1.2.0
            return v.EndsWith(".0") && v.Count(c => c == '.') == 3 ? v[..^2] : v;
        }
        catch
        {
            return null;
        }
    }

    private sealed record PluginInfo(string Name, string? Version);

    /// <summary>
    /// Достаёт из dll атрибут [BepInPlugin(guid, name, version)] без загрузки сборки:
    /// читаем метаданные и разбираем блоб атрибута руками.
    /// </summary>
    // разобранные dll запоминаем (по имени, размеру и дате), чтобы повторное открытие окна было мгновенным
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, PluginInfo?> PluginCache = new();

    private static PluginInfo? ReadBepInPlugin(string dll)
    {
        string key;
        try
        {
            var fi = new FileInfo(dll);
            key = $"{fi.Name}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}";
        }
        catch
        {
            return null;
        }
        return PluginCache.GetOrAdd(key, _ => ParseBepInPlugin(dll));
    }

    private static PluginInfo? ParseBepInPlugin(string dll)
    {
        try
        {
            using var stream = File.OpenRead(dll);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata) return null;
            var md = pe.GetMetadataReader();

            foreach (var handle in md.CustomAttributes)
            {
                var attr = md.GetCustomAttribute(handle);
                if (!IsBepInPluginCtor(md, attr.Constructor)) continue;

                var blob = md.GetBlobReader(attr.Value);
                if (blob.ReadUInt16() != 1) continue; // пролог атрибута
                blob.ReadSerializedString();          // guid
                var name = blob.ReadSerializedString();
                var version = blob.ReadSerializedString();
                if (!string.IsNullOrWhiteSpace(name))
                    return new PluginInfo(name!, string.IsNullOrWhiteSpace(version) ? null : version);
            }
        }
        catch
        {
            // не .NET-сборка или битый файл — просто покажем имя файла
        }
        return null;
    }

    private static bool IsBepInPluginCtor(MetadataReader md, EntityHandle ctor)
    {
        if (ctor.Kind != HandleKind.MemberReference) return false;
        var parent = md.GetMemberReference((MemberReferenceHandle)ctor).Parent;
        if (parent.Kind != HandleKind.TypeReference) return false;
        var type = md.GetTypeReference((TypeReferenceHandle)parent);
        return md.GetString(type.Name) == "BepInPlugin";
    }

    private static IEnumerable<string> SafeEnum(Func<IEnumerable<string>> f)
    {
        try { return f().ToList(); }
        catch { return []; }
    }
}
