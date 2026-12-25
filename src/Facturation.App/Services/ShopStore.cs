using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services.Client;
using Facturation.App.ViewModels;
using Facturation.App.Views.Replica;
using Facturation.Contracts.Shop;
using Facturation.Platform.Ipc;

namespace Facturation.App.Services;

/// <summary>What became of a change: the identifier of what was saved, or the sentence to show.</summary>
internal readonly struct ShopResult
{
    private ShopResult(string id, string problem)
    {
        Id = id;
        Problem = problem;
    }

    /// <summary>The identifier of what was saved, or null.</summary>
    public string Id { get; }

    /// <summary>The sentence to show, or null when all is well.</summary>
    public string Problem { get; }

    /// <summary>The change is saved.</summary>
    internal static ShopResult Saved(string id) => new(id, null);

    /// <summary>The change was not saved, or may not have been: the sentence says which.</summary>
    internal static ShopResult Failed(string problem) => new(null, problem);
}

/// <summary>
/// The link between the screens and the saved shop: it sends one change at a time and then reads what changed into <see cref="ShopBook"/>.
/// Amounts are never guessed on this side: what the screens show after a change is what the service saved.
/// </summary>
internal sealed class ShopStore
{
    private readonly IServiceClient _client;
    private readonly SafeCommandSender _sender;
    private Dictionary<string, ShopCursor> _cursors = new();
    private bool _isBusy;
    private bool _isLoaded;

    /// <summary>Creates the store for the person who signed in.</summary>
    public ShopStore(IServiceClient client)
    {
        _client = client;
        _sender = new SafeCommandSender(client);
    }

    /// <summary>The store of the person signed in now, or null before the first sign-in.</summary>
    internal static ShopStore Current { get; set; }

    /// <summary>How long to wait before asking again when an answer was lost.</summary>
    internal TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Reads the whole shop.</summary>
    /// <returns>Null when all is well, otherwise the sentence to show.</returns>
    internal async Task<string> LoadAsync()
    {
        ShopBook.Clear();
        _cursors = new Dictionary<string, ShopCursor>();
        var problem = await RefreshAsync();
        _isLoaded = problem == null;
        return problem;
    }

    /// <summary>Reads what changed since the last time. The screens see it all at once, when everything has arrived.</summary>
    /// <returns>Null when all is well, otherwise the sentence to show.</returns>
    internal async Task<string> RefreshAsync()
    {
        var (all, cursors, hasMore) = (new ShopChanges(), _cursors, true);
        while (hasMore)
        {
            var part = await _client.GetShopChangesAsync(new ShopChangesQuery { Cursors = cursors });
            if (!part.Ok)
            {
                return ErrorTexts.For(part);
            }

            Join(all, part.Value);
            (cursors, hasMore) = (part.Value.Cursors, part.Value.HasMore);
        }

        _cursors = cursors;
        ShopBook.Apply(all);
        return null;
    }

    /// <summary>Reads one picture; null when it cannot be read now.</summary>
    internal async Task<byte[]> PhotoAsync(string id)
    {
        var answer = await _client.GetPhotoAsync(id);
        return answer.Ok ? Convert.FromBase64String(answer.Value.Jpeg) : null;
    }

    /// <summary>Sends one change and reads the result back.</summary>
    /// <param name="name">The command.</param>
    /// <param name="payload">Its content.</param>
    /// <param name="secret">A secret typed for it, or null.</param>
    internal async Task<ShopResult> SendAsync(string name, object payload, string secret = null)
    {
        if (!_isLoaded)
        {
            return ShopResult.Failed(Texts.Get("Shop.NotLoaded"));
        }

        if (_isBusy)
        {
            return ShopResult.Failed(Texts.Get("Shop.Busy"));
        }

        _isBusy = true;
        try
        {
            return await SettleAsync() ?? await SendOneAsync(name, WireJson.Write(payload), secret);
        }
        finally
        {
            _isBusy = false;
        }
    }

    /// <summary>
    /// When the answer to an earlier change was lost, that one is settled first, and the person looks at the result before doing anything else:
    /// sending the new change right away could record the same sale twice.
    /// </summary>
    private async Task<ShopResult?> SettleAsync()
    {
        if (_sender.UnresolvedChange is not { } waiting)
        {
            return null;
        }

        var settled = await _sender.SendAsync(waiting.Name, waiting.Payload);
        if (settled.Ok)
        {
            var problem = await RefreshAsync();
            return ShopResult.Failed(problem ?? Texts.Get("Shop.EarlierSaved"));
        }

        return _sender.HasUnresolved ? ShopResult.Failed(Texts.Get("Shop.Unknown")) : null; // refused: it never happened, go on with the new one
    }

    private async Task<ShopResult> SendOneAsync(string name, string payload, string secret)
    {
        var result = await _sender.SendAsync(name, payload, secret);
        for (var i = 0; i < 3 && _sender.HasUnresolved; i++)
        {
            await Task.Delay(RetryDelay); // the answer was lost: ask again for the outcome of the same change
            result = await _sender.SendAsync(name, payload);
        }

        if (!result.Ok)
        {
            return ShopResult.Failed(_sender.HasUnresolved ? Texts.Get("Shop.Unknown") : ErrorTexts.For(result));
        }

        var problem = await RefreshAsync();
        return problem == null ? ShopResult.Saved(result.Value.ResultRef) : ShopResult.Failed(Texts.Get("Shop.SavedNotShown") + "\n" + problem);
    }

    private static void Join(ShopChanges all, ShopChanges part)
    {
        all.Names.AddRange(part.Names);
        all.Accounts.AddRange(part.Accounts);
        all.Parties.AddRange(part.Parties);
        all.Articles.AddRange(part.Articles);
        all.Documents.AddRange(part.Documents);
        all.Invoices.AddRange(part.Invoices);
        all.Expenses.AddRange(part.Expenses);
        all.Money.AddRange(part.Money);
        all.BankLines.AddRange(part.BankLines);
        all.Shares.AddRange(part.Shares);
        all.Floats.AddRange(part.Floats);
        all.Closings.AddRange(part.Closings);
        all.Counts.AddRange(part.Counts);
        all.Photos.AddRange(part.Photos);
        all.Activity.AddRange(part.Activity);
        all.Prices.AddRange(part.Prices);
    }
}
