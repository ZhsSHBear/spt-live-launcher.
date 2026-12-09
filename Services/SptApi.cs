using System.IO.Compression;
using System.Text.Json;

namespace SptLauncher.Services;

/// <summary>
/// Клиент launcher-API сервера SPT 4.x. Повторяет протокол официального лаунчера:
/// https://адрес/launcher/v2/*, тела и ответы — JSON, сжатый zlib, самоподписанный сертификат.
/// </summary>
public sealed class SptApi : IDisposable
{
    private readonly HttpClient _http;
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public string Address { get; }

    public SptApi(string address)
    {
        Address = address;
        var handler = new HttpClientHandler
        {
            // у локального сервера SPT самоподписанный сертификат
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true,
            UseCookies = false,
            // сервер локальный: системный прокси/VPN тут только мешает
            // (иначе запрос к 127.0.0.1 может улететь в прокси и не вернуться)
            UseProxy = false,
        };
        _http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://" + address),
            Timeout = TimeSpan.FromSeconds(10),
        };
    }

    /// <summary>Почему последний ping не удался — показываем в окне ошибки, чтобы было видно причину.</summary>
    public string? LastPingError { get; private set; }

    public async Task<bool> PingAsync()
    {
        try
        {
            using var resp = await _http.GetAsync("/launcher/v2/ping");
            if (!resp.IsSuccessStatusCode)
            {
                LastPingError = $"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}";
                return false;
            }

            var r = Deserialize<SptResponse<string>>(await resp.Content.ReadAsByteArrayAsync());
            if (r.Response == "Pong!")
            {
                LastPingError = null;
                return true;
            }

            LastPingError = $"unexpected answer: {r.Response}";
            return false;
        }
        catch (TaskCanceledException)
        {
            LastPingError = Loc.T("pingTimeout");
            return false;
        }
        catch (Exception ex)
        {
            // самая глубокая причина обычно самая понятная: «connection refused», ошибка TLS и т.п.
            var inner = ex;
            while (inner.InnerException is not null) inner = inner.InnerException;
            LastPingError = inner == ex
                ? $"{ex.GetType().Name}: {ex.Message}"
                : $"{ex.GetType().Name}: {ex.Message} → {inner.GetType().Name}: {inner.Message}";
            return false;
        }
    }

    public async Task<string?> GetVersionAsync() =>
        (await GetAsync<SptResponse<string>>("/launcher/v2/version")).Response;

    public async Task<List<MiniProfile>> GetProfilesAsync() =>
        (await GetAsync<SptResponse<List<MiniProfile>>>("/launcher/v2/profiles")).Response ?? [];

    /// <summary>Издания профиля: имя → описание.</summary>
    public async Task<Dictionary<string, string>> GetEditionsAsync() =>
        (await GetAsync<SptResponse<Dictionary<string, string>>>("/launcher/v2/types")).Response ?? [];

    public async Task<bool> LoginAsync(string username) =>
        (await PutAsync<SptResponse<bool>>("/launcher/v2/login", new { username })).Response;

    public async Task<MiniProfile?> GetProfileAsync(string username) =>
        (await PutAsync<SptResponse<MiniProfile>>("/launcher/v2/profile", new { username })).Response;

    public async Task<bool> RegisterAsync(string username, string edition) =>
        (await PutAsync<SptProfilesChangedResponse>("/launcher/v2/register", new { username, edition })).Response;

    private async Task<T> GetAsync<T>(string url)
    {
        var bytes = await _http.GetByteArrayAsync(url);
        return Deserialize<T>(bytes);
    }

    private async Task<T> PutAsync<T>(string url, object body)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(body);
        using var content = new ByteArrayContent(Zlib.Compress(json));
        using var resp = await _http.PutAsync(url, content);
        resp.EnsureSuccessStatusCode();
        return Deserialize<T>(await resp.Content.ReadAsByteArrayAsync());
    }

    private static T Deserialize<T>(byte[] bytes) =>
        JsonSerializer.Deserialize<T>(Zlib.TryDecompress(bytes), Json)
        ?? throw new InvalidDataException("Сервер вернул пустой ответ");

    public void Dispose() => _http.Dispose();

    private static class Zlib
    {
        public static byte[] Compress(byte[] data)
        {
            using var ms = new MemoryStream();
            using (var z = new ZLibStream(ms, CompressionLevel.SmallestSize, leaveOpen: true))
                z.Write(data);
            return ms.ToArray();
        }

        /// <summary>Распаковывает zlib; если это не zlib — возвращает как есть.</summary>
        public static byte[] TryDecompress(byte[] data)
        {
            if (data.Length < 2 || data[0] != 0x78) return data;
            try
            {
                using var input = new MemoryStream(data);
                using var z = new ZLibStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream();
                z.CopyTo(output);
                return output.ToArray();
            }
            catch (InvalidDataException)
            {
                return data;
            }
        }
    }
}
