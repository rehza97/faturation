using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Facturation.App.Services.Phone;
using Facturation.App.Views.Replica;
using Facturation.App.Views.Replica.Documents;
using Facturation.App.Views.Replica.Photos;
using Facturation.Contracts.Shop;
using Xunit;

namespace Facturation.Tests.App;

/// <summary>The page the phone opens, what this PC accepts from it, and what is made of a photo.</summary>
public class PhonePhotoTests
{
    [Fact]
    public async Task The_phone_gets_the_page_and_its_photo_arrives_for_the_right_article()
    {
        var got = new ConcurrentQueue<(int Article, byte[] Photo)>();
        using var server = Open((article, photo) =>
        {
            got.Enqueue((article, photo));
            return article == 0 ? PhotoAnswer.Taken : PhotoAnswer.Full;
        });
        using var phone = new HttpClient();
        var sent = Enumerable.Range(0, 3_000_000).Select(i => (byte)i).ToArray();

        var page = await phone.GetStringAsync(server.Url);
        Assert.Contains("Clavier &lt;b&gt; &amp; souris", page);
        Assert.DoesNotContain("{{", page);
        Assert.DoesNotContain("[Phone", page);
        Assert.Equal(HttpStatusCode.OK, (await phone.PostAsync(server.Url + "/photo/0", new ByteArrayContent(sent))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await phone.PostAsync(server.Url + "/photo/1", new ByteArrayContent(new byte[] { 1 }))).StatusCode);

        Assert.Equal(new[] { 0, 1 }, got.Select(g => g.Article));
        Assert.Equal(sent, got.First().Photo);
    }

    [Fact]
    public async Task On_the_shop_network_one_code_is_enough()
    {
        if (PhoneAddresses.OnShopNetwork() is not { } address)
        {
            return; // this PC is on no network: the small Wi-Fi is used, which a test cannot open
        }

        using var link = await PhoneLink.OpenAsync(new[] { "Clavier" }, (_, _) => PhotoAnswer.Taken, false);
        Assert.Null(link.JoinCode);
        Assert.StartsWith("http://" + address + ":", link.Url);
        using var phone = new HttpClient();
        Assert.Contains("Clavier", await phone.GetStringAsync(link.Url));
    }

    [Fact]
    public async Task Anything_else_is_not_found_and_reaches_nobody()
    {
        using var server = Open((_, _) => throw new InvalidOperationException("must not be called"));
        using var phone = new HttpClient();
        var root = server.Url.Substring(0, server.Url.LastIndexOf('/'));

        foreach (var url in new[] { root + "/", root + "/wrong", server.Url + "/photo/0", server.Url + "/../x" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await phone.GetAsync(url)).StatusCode);
        }

        foreach (var url in new[] { root + "/photo/0", server.Url + "/photo/2", server.Url + "/photo/-1", server.Url + "/photo/x" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await phone.PostAsync(url, new ByteArrayContent(new byte[] { 1 }))).StatusCode);
        }

        Assert.StartsWith("HTTP/1.1 413", await RawAsync(server, "POST " + new Uri(server.Url).AbsolutePath + "/photo/0 HTTP/1.1\r\nContent-Length: 99999999\r\n\r\n"));
        Assert.StartsWith("HTTP/1.1 400", await RawAsync(server, "nonsense\r\n\r\n"));
    }

    [Fact]
    public async Task Each_window_has_another_address_and_a_closed_one_answers_no_more()
    {
        var first = Open((_, _) => PhotoAnswer.Taken);
        using var second = Open((_, _) => PhotoAnswer.Taken);
        Assert.NotEqual(new Uri(first.Url).AbsolutePath, new Uri(second.Url).AbsolutePath);
        first.Dispose();
        using var phone = new HttpClient();
        await Assert.ThrowsAsync<HttpRequestException>(() => phone.GetAsync(first.Url));
    }

    [Fact]
    public void A_large_photo_becomes_a_small_jpeg_that_keeps_its_shape()
    {
        var small = PhotoShrinker.ToJpeg(Photo(4000, 3000));
        var frame = BitmapDecoder.Create(new MemoryStream(small), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];

        Assert.True(PhotoRules.LooksLikeJpeg(small));
        Assert.InRange(small.Length, 1, PhotoRules.LargestPhoto);
        Assert.Equal((1280, 960), (frame.PixelWidth, frame.PixelHeight));
    }

    [Fact]
    public void A_photo_taken_upright_stands_upright_and_loses_what_the_phone_wrote_in_it()
    {
        var notes = new BitmapMetadata("jpg");
        notes.SetQuery("/app1/ifd/{ushort=274}", (ushort)6);
        notes.SetQuery("/app1/ifd/{ushort=271}", "PhoneMaker");
        var bytes = Photo(800, 600, notes);
        Assert.Contains("PhoneMaker", Encoding.ASCII.GetString(bytes));

        var small = PhotoShrinker.ToJpeg(bytes);
        var frame = BitmapDecoder.Create(new MemoryStream(small), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal((600, 800), (frame.PixelWidth, frame.PixelHeight));
        Assert.DoesNotContain("PhoneMaker", Encoding.ASCII.GetString(small));
    }

    [Fact]
    public void What_is_no_picture_is_refused()
    {
        Assert.Null(PhotoShrinker.ToJpeg(new byte[0]));
        Assert.Null(PhotoShrinker.ToJpeg(Encoding.ASCII.GetBytes("<html>not a picture</html>")));
        Assert.Null(PhotoShrinker.ToJpeg(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0 }));
    }

    [Fact]
    public void The_basket_says_what_is_missing_and_stops_at_the_limit()
    {
        var (first, second) = (Article("A"), Article("B"));
        var basket = new PhotoBasket(new[] { first, second, first });
        Assert.Equal(2, basket.Articles.Count);
        Assert.Same(first, basket.Missing);
        Assert.All(Enumerable.Range(0, PhotoRules.MostPerArticle), _ => Assert.True(basket.TryAdd(first, new byte[1])));
        Assert.False(basket.TryAdd(first, new byte[1]));
        Assert.Same(second, basket.Missing);
        basket.TryAdd(second, new byte[1]);
        Assert.Null(basket.Missing);
    }

    [Fact]
    public void The_codes_say_what_phones_and_windows_expect()
    {
        Assert.Equal("WIFI:T:WPA;S:Facturation-ab12;P:secret99;;", PhoneLink.JoinCodeFor("Facturation-ab12", "secret99"));
        Assert.Matches("^[a-z2-9]{10}$", PhoneSecrets.Text(10));
        Assert.NotEqual(PhoneSecrets.Text(20), PhoneSecrets.Text(20));
        Assert.NotNull(QrPicture.Draw(PhoneLink.JoinCodeFor("Facturation-ab12", "secret99")));
        Assert.Contains("remoteip=localsubnet", PhoneFirewall.AddRule("x.exe"));
        var installer = File.ReadAllText(Path.Combine(Root(), "installer", "facturation.iss"));
        Assert.Equal(3, Regex.Matches(installer, Regex.Escape(PhoneFirewall.RuleName)).Count);
    }

    [Fact]
    public void A_barcode_has_the_right_bars()
    {
        // "PJJ123C" is the usual worked example: its check sign is 54 in set A, so 55 in set B, whose start sign counts one more.
        var widths = Code128.Widths("PJJ123C");
        Assert.Equal((7 + 3) * 11 + 2, widths.Sum());
        Assert.Equal("211214", string.Concat(widths.Take(6)));
        Assert.Equal("2331112", string.Concat(widths.Skip(widths.Count - 7)));
        Assert.Equal("311321", string.Concat(widths.Skip(widths.Count - 13).Take(6)));
        Assert.True(Code128.CanWrite("009/26"));
        Assert.False(Code128.CanWrite("été"));
        Assert.False(Code128.CanWrite(string.Empty));
    }

    private static PhonePhotoServer Open(Func<int, byte[], PhotoAnswer> take) => new(IPAddress.Loopback, new[] { "Clavier <b> & souris", "Écran" }, take);

    private static async Task<string> RawAsync(PhonePhotoServer server, string request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, new Uri(server.Url).Port);
        var bytes = Encoding.ASCII.GetBytes(request);
        await client.GetStream().WriteAsync(bytes, 0, bytes.Length);
        using var reader = new StreamReader(client.GetStream());
        return await reader.ReadToEndAsync();
    }

    private static ShopArticle Article(string name) => new(name, name, name, "F", 1m, 1m, 1m);

    private static byte[] Photo(int width, int height, BitmapMetadata notes = null)
    {
        var pixels = new byte[width * height * 3];
        new Random(1).NextBytes(pixels);
        var encoder = new JpegBitmapEncoder { QualityLevel = 90 };
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, pixels, width * 3), null, notes, null));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "Facturation.sln")))
        {
            folder = folder.Parent;
        }

        return folder.FullName;
    }
}
