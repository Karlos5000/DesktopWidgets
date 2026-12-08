using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace DesktopWidgets.Music;

// Windows plays internet radio but hides the song titles inside the stream. So the player
// connects here (this PC only), and this fetches the station once, takes the titles out and
// passes the sound on. Anything it cannot read, the player is sent to fetch itself.
public sealed class IcyRelay : IDisposable
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { UseCookies = false, MaxResponseDrainSize = 0 })
    {
        Timeout = Timeout.InfiniteTimeSpan, // a stream never ends; the radio has its own patience
    };

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _closed = new();
    private readonly string _url;
    private readonly Action<string> _title;

    public Uri Address { get; }

    static IcyRelay() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("DesktopWidgets");

    // title is called on a background thread.
    public IcyRelay(string url, Action<string> title)
    {
        _url = url;
        _title = title;
        _listener.Start();
        Address = new Uri($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/radio");
        var token = _closed.Token;
        _ = Task.Run(() => AcceptAsync(token));
    }

    private async Task AcceptAsync(CancellationToken token)
    {
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync(token);
                _ = Task.Run(() => ServeAsync(client, token));
            }
        }
        catch (Exception)
        {
            // Closed.
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken token)
    {
        try
        {
            using var connection = client;
            using var close = token.Register(client.Close);
            var player = client.GetStream();
            var request = await ReadRequestAsync(player, token);

            HttpResponseMessage? station = null;
            try
            {
                using var ask = new HttpRequestMessage(HttpMethod.Get, _url);
                ask.Headers.Add("Icy-MetaData", "1");
                station = await Http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, token);
            }
            catch (HttpRequestException)
            {
                // E.g. very old servers that answer "ICY 200 OK".
            }

            using (station)
            {
                var type = station?.Content.Headers.ContentType?.MediaType ?? "";
                if (station is not { IsSuccessStatusCode: true } || !type.StartsWith("audio/") || type.Contains("url"))
                {
                    await SendAsync(player, $"302 Found\r\nLocation: {new Uri(_url).AbsoluteUri}\r\nContent-Length: 0", token);
                    return;
                }
                await SendAsync(player, $"200 OK\r\nContent-Type: {type}\r\nCache-Control: no-cache", token);
                if (request.StartsWith("HEAD ")) return;

                var audio = await station.Content.ReadAsStreamAsync(token);
                if (station.Headers.TryGetValues("icy-metaint", out var values)
                    && int.TryParse(values.First(), out var every) && every is > 0 and <= 1 << 20)
                    await PumpAsync(audio, player, every, token);
                else
                    await audio.CopyToAsync(player, token);
            }
        }
        catch (Exception)
        {
            // One side hung up.
        }
    }

    // Every `every` bytes of sound follow one length byte (times 16) and that much text.
    private async Task PumpAsync(Stream station, Stream player, int every, CancellationToken token)
    {
        var buffer = new byte[8192];
        var meta = new byte[255 * 16];
        while (true)
        {
            for (var left = every; left > 0;)
            {
                var read = await station.ReadAsync(buffer.AsMemory(0, Math.Min(left, buffer.Length)), token);
                if (read == 0) return;
                await player.WriteAsync(buffer.AsMemory(0, read), token);
                left -= read;
            }
            await station.ReadExactlyAsync(meta.AsMemory(0, 1), token);
            var length = meta[0] * 16;
            if (length == 0) continue; // unchanged
            await station.ReadExactlyAsync(meta.AsMemory(0, length), token);
            if (ReadTitle(meta.AsSpan(0, length).TrimEnd((byte)0)) is { } title) _title(title);
        }
    }

    // null for empty and advertising blocks, so the last song stays.
    private static string? ReadTitle(ReadOnlySpan<byte> block)
    {
        string text;
        try
        {
            text = StrictUtf8.GetString(block);
        }
        catch (DecoderFallbackException)
        {
            text = Encoding.Latin1.GetString(block);
        }
        if (text.Contains("adw_ad") || text.Contains("AdTitle")) return null;
        // Up to "';" because titles contain apostrophes.
        var title = Regex.Match(text, "StreamTitle='(.*?)';", RegexOptions.Singleline).Groups[1].Value;
        title = new string(title.Where(c => !char.IsControl(c)).Take(200).ToArray()).Trim();
        return title == "" ? null : title;
    }

    private static async Task<string> ReadRequestAsync(Stream player, CancellationToken token)
    {
        var buffer = new byte[8192];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await player.ReadAsync(buffer.AsMemory(length), token);
            if (read == 0) break;
            length += read;
            if (buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8) >= 0) break;
        }
        return Encoding.ASCII.GetString(buffer, 0, length);
    }

    private static ValueTask SendAsync(Stream player, string head, CancellationToken token) =>
        player.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {head}\r\nConnection: close\r\n\r\n"), token);

    public void Dispose()
    {
        _closed.Cancel();
        _listener.Stop();
    }
}
