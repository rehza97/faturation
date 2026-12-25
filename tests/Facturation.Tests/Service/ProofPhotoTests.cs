using System;
using System.Linq;
using Facturation.Contracts.Rpc;
using Facturation.Contracts.Shop;
using Facturation.Core;
using Facturation.Platform.Ipc;
using Facturation.Service.Shop;
using Facturation.Tests.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Facturation.Tests.Service;

/// <summary>Photos of returned and damaged goods: compulsory when the settings say so, saved with the return, and never changed afterwards.</summary>
public sealed class ProofPhotoTests : IDisposable
{
    private readonly ShopHarness _shop = new();

    public ProofPhotoTests() => _shop.Set(PhotoRules.Setting, "1");

    public void Dispose() => _shop.Dispose();

    [Fact]
    public void A_return_without_a_photo_of_every_article_is_refused_and_with_them_it_is_kept()
    {
        var (first, second) = (_shop.AddArticle(), _shop.AddArticle("6002"));
        var back = Return(first);
        back.Document.Lines.Add(new LineRow { ArticleId = second, QuantityScaled = 1_000, PriceMinor = 800_000 });
        Assert.Equal(ShopErrors.PhotoNeeded, _shop.Refuse("RecordDocument", back));

        back.PhotoIds.Add(Send(first));
        Assert.Equal(ShopErrors.PhotoNeeded, _shop.Refuse("RecordDocument", back));

        back.PhotoIds.Add(Send(second));
        var id = _shop.Do("RecordDocument", back);
        Assert.Equal(new[] { id, id }, _shop.Read().Photos.Select(p => p.DocumentId));
        _shop.AssertBooksBalance();
    }

    [Fact]
    public void The_setting_can_make_photos_optional()
    {
        _shop.Set(PhotoRules.Setting, "0");
        _shop.Do("RecordDocument", Return(_shop.AddArticle()));
        Assert.Empty(_shop.Read().Photos);
    }

    [Theory]
    [InlineData("Casse", 7_000, true)]
    [InlineData("abîmé ", 7_000, true)]
    [InlineData("Périmé", 7_000, true)]
    [InlineData("Vol", 7_000, false)]
    [InlineData("Casse", 12_000, false)]
    public void Only_missing_damaged_goods_need_a_photo(string reason, long counted, bool needsPhoto)
    {
        var article = _shop.AddArticle();
        var count = new CountStockPayload { Items = { new CountRow { ArticleId = article, AfterScaled = counted, Reason = reason } } };
        if (needsPhoto)
        {
            Assert.Equal(ShopErrors.PhotoNeeded, _shop.Refuse("CountStock", count));
            count.PhotoIds.Add(Send(article));
        }

        _shop.Do("CountStock", count);
        var all = _shop.Read();
        Assert.Equal(needsPhoto ? new[] { all.Counts.Single().Id } : Array.Empty<string>(), all.Photos.Select(p => p.CountId));
        Assert.Equal(counted, _shop.Article(article).StockScaled);
    }

    [Fact]
    public void A_photo_serves_one_return_only_and_must_show_an_article_of_it()
    {
        var (first, second) = (_shop.AddArticle(), _shop.AddArticle("6002"));
        var photo = Send(first);
        _shop.Do("RecordDocument", Return(first, photo));
        Assert.Equal(ShopErrors.AlreadyDone, _shop.Refuse("RecordDocument", Return(first, photo)));
        Assert.Equal(ShopErrors.InvalidField, _shop.Refuse("RecordDocument", Return(first, Send(first), Send(second))));
        Assert.Equal(ShopErrors.InvalidField, _shop.Refuse("RecordDocument", Return(first, Enumerable.Range(0, PhotoRules.MostPerArticle + 1).Select(_ => Send(first)).ToArray())));
        var sale = ShopHarness.Doc("Sale", null, first, 1_000, paid: 800_000);
        sale.PhotoIds.Add(Send(first));
        Assert.Equal(ShopErrors.InvalidField, _shop.Refuse("RecordDocument", sale));
    }

    [Fact]
    public void Only_small_jpeg_pictures_are_taken_and_only_from_a_manager()
    {
        var article = _shop.AddArticle();
        foreach (var text in new[] { null, string.Empty, "not base64!", Convert.ToBase64String(new byte[] { 1, 2, 3, 4 }), Convert.ToBase64String(Jpeg(PhotoRules.LargestPhoto + 1)) })
        {
            Assert.Equal(ShopErrors.InvalidField, _shop.Refuse("AddPhoto", new AddPhotoPayload { ArticleId = article, Jpeg = text }));
        }

        Assert.Equal(RpcErrors.PermissionDenied, _shop.Refuse("AddPhoto", Photo(article), role: Role.Cashier));
    }

    [Theory]
    [InlineData("UPDATE proof_photo SET document_id=NULL")]
    [InlineData("DELETE FROM proof_photo")]
    [InlineData("DELETE FROM proof_photo_content")]
    [InlineData("UPDATE proof_photo_content SET jpeg=x'00'")]
    public void The_database_keeps_a_photo_that_belongs_to_a_return(string sql)
    {
        var article = _shop.AddArticle();
        _shop.Do("RecordDocument", Return(article, Send(article)));
        using var connection = _shop.Security.Database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
    }

    [Fact]
    public void Photos_that_nothing_used_are_cleared_after_two_days_and_the_others_stay()
    {
        var article = _shop.AddArticle();
        _shop.Do("RecordDocument", Return(article, Send(article)));
        Send(article);
        _shop.Security.Clock.UtcNow = _shop.Security.Clock.UtcNow.AddDays(3);
        Send(article);

        Assert.Equal(2, _shop.Security.Count("proof_photo"));
        Assert.Equal(2, _shop.Security.Count("proof_photo_content"));
        Assert.Single(_shop.Read().Photos, p => p.DocumentId != null);
    }

    [Fact]
    public void The_largest_picture_travels_both_ways_and_only_after_sign_in()
    {
        using var service = new RpcHarness();
        var token = service.SignInToken(SecurityHarness.OwnerName, SecurityHarness.OwnerPassword);
        var random = Jpeg(PhotoRules.LargestPhoto);
        new Random(5).NextBytes(random);
        (random[0], random[1], random[2]) = (0xFF, 0xD8, 0xFF);
        string Send(string name, object payload)
        {
            var answer = service.Raw(RpcOperations.Command, new CommandBody { CommandId = Guid.NewGuid().ToString(), Name = name, Payload = WireJson.Write(payload) }, token);
            Assert.True(answer.Ok, answer.ErrorCode);
            return WireJson.Read<CommandInfo>(answer.Body).ResultRef;
        }

        var article = Send("SaveArticles", new SaveArticlesPayload { Items = { new ArticleRow { Label = "A", Barcode = "1" } } });
        var photo = Send("AddPhoto", new AddPhotoPayload { ArticleId = article, Jpeg = Convert.ToBase64String(random) });

        Assert.Equal(random, Convert.FromBase64String(WireJson.Read<PhotoContent>(service.Raw(RpcOperations.GetPhoto, new GetPhotoQuery { Id = photo }, token).Body).Jpeg));
        Assert.Equal(ShopErrors.NotFound, service.Raw(RpcOperations.GetPhoto, new GetPhotoQuery { Id = "x" }, token).ErrorCode);
        Assert.Equal(RpcErrors.SessionInvalid, service.Raw(RpcOperations.GetPhoto, new GetPhotoQuery { Id = photo }).ErrorCode);
    }

    private static byte[] Jpeg(int length)
    {
        var bytes = new byte[length];
        (bytes[0], bytes[1], bytes[2]) = (0xFF, 0xD8, 0xFF);
        return bytes;
    }

    private static AddPhotoPayload Photo(string article) => new() { ArticleId = article, Jpeg = Convert.ToBase64String(Jpeg(500)) };

    private static RecordDocumentPayload Return(string article, params string[] photos)
    {
        var back = ShopHarness.Doc("CustomerReturn", null, article, 1_000);
        back.Document.Refunded = true;
        back.PhotoIds.AddRange(photos);
        return back;
    }

    private string Send(string article) => _shop.Do("AddPhoto", Photo(article));
}
