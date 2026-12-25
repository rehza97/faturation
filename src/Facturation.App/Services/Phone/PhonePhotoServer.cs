using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Facturation.App.Services.Phone;

/// <summary>What became of a photo sent by the phone.</summary>
internal enum PhotoAnswer
{
    /// <summary>It was taken in.</summary>
    Taken,

    /// <summary>It is not a picture this PC can read.</summary>
    Unreadable,

    /// <summary>The article has enough photos.</summary>
    Full,
}

/// <summary>
/// The page the phone opens, and the place it sends its photos to. It answers on one address of this PC only, under a path nobody can guess, and
/// knows two requests: the page, and one photo of one article. Everything else gets "not found". It lives as long as the photo window.
/// </summary>
internal sealed class PhonePhotoServer : IDisposable
{
    private const int LongestHead = 16 * 1024;
    private const int LargestUpload = 20 * 1024 * 1024;
    private const int MostAtOnce = 8;
    private static readonly TimeSpan LongestRequest = TimeSpan.FromSeconds(60);
    private readonly TcpListener _listener;
    private readonly SemaphoreSlim _places = new(MostAtOnce);
    private readonly string _path = "/" + PhoneSecrets.Text(20);
    private readonly byte[] _page;
    private readonly int _articles;
    private readonly Func<int, byte[], PhotoAnswer> _take;
    private volatile bool _isClosed;

    /// <summary>Starts answering.</summary>
    /// <param name="address">The address of this PC the phone can reach.</param>
    /// <param name="articles">The names of the articles, in order.</param>
    /// <param name="take">Takes in a photo of the article at a place. Called on any thread.</param>
    public PhonePhotoServer(IPAddress address, IReadOnlyList<string> articles, Func<int, byte[], PhotoAnswer> take)
    {
        _articles = articles.Count;
        _take = take;
        _page = Encoding.UTF8.GetBytes(PhonePage.Write(articles));
        _listener = new TcpListener(address, 0);
        _listener.Start();
        Url = "http://" + _listener.LocalEndpoint + _path;
        _ = AcceptAsync();
    }

    /// <summary>Raised, on any thread, when the page was opened.</summary>
    public event Action PageOpened;

    /// <summary>The address to open on the phone.</summary>
    public string Url { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        _isClosed = true;
        _listener.Stop();
    }

    private async Task AcceptAsync()
    {
        while (!_isClosed)
        {
            try
            {
                await _places.WaitAsync().ConfigureAwait(false);
                var client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                _ = Task.Run(() => ServeAsync(client));
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                _places.Release();
                if (!_isClosed)
                {
                    await Task.Delay(100).ConfigureAwait(false);
                }
            }
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        // Closing the connection is what ends a read that hangs: a phone that walked away must not keep a place.
        using var limit = new Timer(_ => client.Close(), null, LongestRequest, Timeout.InfiniteTimeSpan);
        try
        {
            using (client)
            using (var stream = client.GetStream())
            {
                var (status, type, body) = await AnswerAsync(stream).ConfigureAwait(false);
                var head = Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 {status}\r\nContent-Type: {type}; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n" +
                    "Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; img-src blob:; connect-src 'self'\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(head, 0, head.Length).ConfigureAwait(false);
                await stream.WriteAsync(body, 0, body.Length).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or SocketException or InvalidOperationException)
        {
            // The phone went away. It shows that the photo was not sent, and the person sends it again.
        }
        finally
        {
            _places.Release();
        }
    }

    private async Task<(string Status, string Type, byte[] Body)> AnswerAsync(Stream stream)
    {
        var none = Array.Empty<byte>();
        var (head, start) = await ReadHeadAsync(stream).ConfigureAwait(false);
        var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
        var words = lines[0].Split(' ');
        if (words.Length != 3)
        {
            return ("400 Bad Request", "text/plain", none);
        }

        if (words[0] == "GET" && words[1] == _path)
        {
            PageOpened?.Invoke();
            return ("200 OK", "text/html", _page);
        }

        var photos = _path + "/photo/";
        if (words[0] != "POST" || !words[1].StartsWith(photos, StringComparison.Ordinal) || !IsNumber(words[1].Substring(photos.Length), out var article) || article >= _articles)
        {
            return ("404 Not Found", "text/plain", none);
        }

        if (!IsNumber(Header(lines, "Content-Length"), out var length) || length == 0 || length > LargestUpload || start.Length > length)
        {
            return ("413 Payload Too Large", "text/plain", none);
        }

        var photo = new byte[length];
        start.CopyTo(photo, 0);
        for (var read = start.Length; read < length;)
        {
            var part = await stream.ReadAsync(photo, read, length - read).ConfigureAwait(false);
            if (part == 0)
            {
                return ("400 Bad Request", "text/plain", none);
            }

            read += part;
        }

        return _isClosed ? ("404 Not Found", "text/plain", none) : _take(article, photo) switch
        {
            PhotoAnswer.Taken => ("200 OK", "text/plain", none),
            PhotoAnswer.Full => ("409 Conflict", "text/plain", none),
            _ => ("422 Unprocessable Entity", "text/plain", none),
        };
    }

    /// <summary>Reads up to the empty line that ends the head; what came after it belongs to the body.</summary>
    private static async Task<(string Head, byte[] Start)> ReadHeadAsync(Stream stream)
    {
        var buffer = new byte[LongestHead];
        var read = 0;
        while (read < buffer.Length)
        {
            var part = await stream.ReadAsync(buffer, read, buffer.Length - read).ConfigureAwait(false);
            if (part == 0)
            {
                break;
            }

            read += part;
            var end = Encoding.ASCII.GetString(buffer, 0, read).IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (end >= 0)
            {
                var rest = new byte[read - end - 4];
                Array.Copy(buffer, end + 4, rest, 0, rest.Length);
                return (Encoding.ASCII.GetString(buffer, 0, end), rest);
            }
        }

        return (string.Empty, Array.Empty<byte>());
    }

    private static string Header(string[] lines, string name)
    {
        var line = Array.Find(lines, l => l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase));
        return line?.Substring(name.Length + 1).Trim();
    }

    private static bool IsNumber(string text, out int number) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
}
