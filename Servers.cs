using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace SptLauncher;

/// <summary>Сервер из списка (например, сервер кента для Fika).</summary>
public sealed class ServerEntry
{
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
}

/// <summary>Строка в меню выбора сервера.</summary>
public sealed class ServerChoice
{
    public string Title { get; init; } = "";
    public string Address { get; init; } = "";
    public bool IsLocal { get; init; }
    public bool CanDelete => !IsLocal;
}

/// <summary>Адрес этого ПК для окна хостинга.</summary>
public sealed class HostAddress
{
    public string Label { get; init; } = "";
    public string Value { get; init; } = "";
}

public static class Net
{
    /// <summary>Хост из «host:port» или «[ipv6]:port».</summary>
    public static string HostOf(string address)
    {
        if (address.StartsWith('['))
        {
            var end = address.IndexOf(']');
            return end > 0 ? address[1..end] : address;
        }
        var colon = address.LastIndexOf(':');
        return colon > 0 ? address[..colon] : address;
    }

    public static string PortOf(string address)
    {
        var colon = address.LastIndexOf(':');
        return colon > 0 && colon < address.Length - 1 && !address.EndsWith(']') ? address[(colon + 1)..] : "6969";
    }

    /// <summary>Адрес указывает на этот ПК — значит, сервер можно поднять самим.</summary>
    public static bool IsThisPc(string address)
    {
        var host = HostOf(address);
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        if (!IPAddress.TryParse(host, out var ip)) return false; // доменное имя — считаем чужим
        if (IPAddress.IsLoopback(ip)) return true;
        return LocalAddresses().Any(a => a.Ip == ip.ToString());
    }

    /// <summary>IPv4-адреса этого ПК (локальная сеть, Radmin, ZeroTier и т.п.).</summary>
    public static List<(string Interface, string Ip)> LocalAddresses()
    {
        var result = new List<(string, string)>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var ip = ua.Address.ToString();
                    if (ip.StartsWith("169.254.")) continue; // «нет сети» в Windows
                    result.Add((nic.Name, ip));
                }
            }
        }
        catch
        {
            // нет доступа к сетевым интерфейсам — вернём что есть
        }
        return result;
    }
}

/// <summary>Состояние хостинга: установлена ли Fika и открыт ли сервер для подключений извне.</summary>
public sealed class HostingInfo
{
    public bool FikaInstalled { get; init; }
    public bool FikaConfigMissing { get; init; }
    public string? ConfigPath { get; init; }
    public string? Ip { get; init; }
    public bool IsOpen => Ip == "0.0.0.0";
}

public static class Hosting
{
    /// <summary>Fika перекрывает сетевые настройки SPT своими (fika.jsonc), поэтому правим её конфиг, если он есть.</summary>
    public static HostingInfo Read(Settings settings)
    {
        var runtime = Path.GetDirectoryName(settings.ResolveServerExe()) ?? Settings.BaseDir;
        var mods = Path.Combine(runtime, "user", "mods");
        var fikaInstalled =
            (Directory.Exists(mods) && Directory.EnumerateDirectories(mods)
                .Any(d => Path.GetFileName(d).Contains("fika", StringComparison.OrdinalIgnoreCase)))
            || Directory.Exists(Path.Combine(settings.ResolveGamePath(), "BepInEx", "plugins", "Fika"));

        string? fikaConfig = null;
        if (Directory.Exists(mods))
        {
            try
            {
                fikaConfig = Directory.EnumerateFiles(mods, "fika.jsonc", SearchOption.AllDirectories).FirstOrDefault();
            }
            catch { /* нет доступа к какой-то папке мода */ }
        }

        var httpJson = Path.Combine(runtime, "SPT_Data", "configs", "http.json");
        var path = fikaConfig ?? (File.Exists(httpJson) ? httpJson : null);

        string? ip = null;
        if (path is not null)
        {
            try
            {
                var text = File.ReadAllText(path);
                var (start, end) = HttpBlock(text, isFika: fikaConfig is not null);
                ip = ReadField(text[start..end], "ip");
            }
            catch { /* конфиг не читается — покажем как «неизвестно» */ }
        }

        return new HostingInfo
        {
            FikaInstalled = fikaInstalled,
            FikaConfigMissing = fikaInstalled && fikaConfig is null,
            ConfigPath = path,
            Ip = ip,
        };
    }

    /// <summary>Открыть сервер для подключений: ip и backendIp = 0.0.0.0. Старый конфиг сохраняется рядом (.bak).</summary>
    public static void Open(string configPath)
    {
        var text = File.ReadAllText(configPath);
        File.Copy(configPath, $"{configPath}.{DateTime.Now:yyyyMMdd-HHmmss}.bak", overwrite: false);

        var isFika = Path.GetFileName(configPath).Equals("fika.jsonc", StringComparison.OrdinalIgnoreCase);
        var (start, end) = HttpBlock(text, isFika);
        var block = text[start..end];
        block = SetField(block, "ip", "0.0.0.0");
        block = SetField(block, "backendIp", "0.0.0.0");
        File.WriteAllText(configPath, text[..start] + block + text[end..]);
    }

    /// <summary>Границы блока "http" в fika.jsonc; у http.json сетевые поля лежат на верхнем уровне.</summary>
    private static (int Start, int End) HttpBlock(string text, bool isFika)
    {
        if (!isFika) return (0, text.Length);
        var m = Regex.Match(text, "\"http\"\\s*:\\s*\\{");
        if (!m.Success) return (0, text.Length);

        var open = m.Index + m.Length - 1;
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) return (open, i + 1);
        }
        return (0, text.Length);
    }

    private static string? ReadField(string block, string name)
    {
        var m = Regex.Match(block, $"\"{name}\"\\s*:\\s*\"([^\"]*)\"");
        return m.Success ? m.Groups[1].Value : null;
    }

    private static string SetField(string block, string name, string value) =>
        Regex.Replace(block, $"(\"{name}\"\\s*:\\s*\")[^\"]*(\")", $"${{1}}{value}${{2}}");
}
