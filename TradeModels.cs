using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AutoHustler;

public sealed class TradeUrlParts
{
    public string Realm { get; init; } = "";
    public string League { get; init; } = "";
    public string QueryId { get; init; } = "";
    public string InlineSearchJson { get; init; }
}

public sealed class SearchResponse
{
    [JsonProperty("id")]
    public string Id { get; set; } = "";

    [JsonProperty("result")]
    public List<string> Result { get; set; } = [];

    [JsonProperty("total")]
    public int Total { get; set; }

    [JsonProperty("error")]
    public TradeApiError Error { get; set; }
}

public sealed class FetchResponse
{
    [JsonProperty("result")]
    public List<FetchListing> Result { get; set; } = [];

    [JsonProperty("error")]
    public TradeApiError Error { get; set; }
}

public sealed class TradeApiError
{
    [JsonProperty("code")]
    public int Code { get; set; }

    [JsonProperty("message")]
    public string Message { get; set; } = "";
}

public sealed class FetchListing
{
    [JsonProperty("id")]
    public string Id { get; set; } = "";

    [JsonProperty("item")]
    public TradeItem Item { get; set; }

    [JsonProperty("listing")]
    public ListingInfo Listing { get; set; }

    [JsonProperty("gone")]
    public bool? Gone { get; set; }
}

public sealed class TradeItem
{
    [JsonProperty("name")]
    public string Name { get; set; } = "";

    [JsonProperty("typeLine")]
    public string TypeLine { get; set; } = "";

    [JsonProperty("baseType")]
    public string BaseType { get; set; } = "";

    [JsonProperty("ilvl")]
    public int? Ilvl { get; set; }

    [JsonProperty("rarity")]
    public string Rarity { get; set; } = "";

    [JsonProperty("identified")]
    public bool? Identified { get; set; }
}

public sealed class ListingInfo
{
    [JsonProperty("whisper")]
    public string Whisper { get; set; }

    [JsonProperty("hideout_token")]
    public string HideoutToken { get; set; }

    [JsonProperty("whisper_token")]
    public string WhisperToken { get; set; }

    [JsonProperty("token")]
    public string Token { get; set; }

    [JsonProperty("account")]
    public AccountInfo Account { get; set; }

    [JsonProperty("price")]
    public PriceInfo Price { get; set; }

    [JsonProperty("stash")]
    public StashInfo Stash { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JToken> Extra { get; set; }

    public string ResolveWhisperToken()
    {
        if (IsJwtLike(HideoutToken))
            return HideoutToken;
        if (IsJwtLike(WhisperToken))
            return WhisperToken;
        if (IsJwtLike(Token))
            return Token;
        if (IsJwtLike(Whisper))
            return Whisper;

        if (Extra != null)
        {
            foreach (var key in new[] { "hideout_token", "whisper_token", "token", "whisper" })
            {
                if (!Extra.TryGetValue(key, out var token))
                    continue;
                if (token.Type == JTokenType.String)
                {
                    var s = token.Value<string>();
                    if (IsJwtLike(s))
                        return s;
                }
                else if (token.Type == JTokenType.Object)
                {
                    var nested = token["token"]?.Value<string>()
                                 ?? token["hideout_token"]?.Value<string>();
                    if (IsJwtLike(nested))
                        return nested;
                }
            }
        }

        return null;
    }

    private static bool IsJwtLike(string s) =>
        !string.IsNullOrWhiteSpace(s)
        && s.StartsWith("eyJ", StringComparison.Ordinal)
        && s.Count(c => c == '.') >= 2;
}

public sealed class StashInfo
{
    [JsonProperty("name")]
    public string Name { get; set; } = "";

    [JsonProperty("x")]
    public int X { get; set; }

    [JsonProperty("y")]
    public int Y { get; set; }
}

public sealed class AccountInfo
{
    [JsonProperty("name")]
    public string Name { get; set; } = "";

    [JsonProperty("lastCharacterName")]
    public string LastCharacterName { get; set; } = "";
}

public sealed class PriceInfo
{
    [JsonProperty("amount")]
    public double Amount { get; set; }

    [JsonProperty("currency")]
    public string Currency { get; set; } = "";

    [JsonProperty("type")]
    public string Type { get; set; } = "";
}

public enum ListingRunStatus
{
    Pending,
    Whispered,
    WhisperFailed,
    SkippedNoToken,
    SkippedMiss,
    Bought,
    Gone,
}

public sealed class SelectedListing
{
    public string ResultId { get; init; } = "";
    public string QueryId { get; init; } = "";
    public string Realm { get; init; } = "";
    public string League { get; init; } = "";
    public string Name { get; init; } = "";
    public string TypeLine { get; init; } = "";
    public string BaseType { get; init; } = "";
    public int? Ilvl { get; init; }
    public string Rarity { get; init; } = "";
    public string SellerIgn { get; init; } = "";
    public string WhisperToken { get; set; }
    public string PriceText { get; init; } = "";
    public double? PriceAmount { get; init; }
    public string PriceCurrency { get; init; } = "";
    public string PriceType { get; init; } = "";
    public string StashTab { get; init; } = "";
    public int? StashX { get; init; }
    public int? StashY { get; init; }
    public ListingRunStatus RunStatus { get; set; } = ListingRunStatus.Pending;
    public string LastError { get; set; } = "";

    public bool HasPrice => PriceAmount is > 0 && !string.IsNullOrWhiteSpace(PriceCurrency);

    public string DisplayName =>
        string.IsNullOrWhiteSpace(Name) ? TypeLine : Name;

    public static SelectedListing FromFetch(FetchListing listing, TradeUrlParts url, string queryId)
    {
        var item = listing.Item ?? new TradeItem();
        var account = listing.Listing?.Account;
        var price = listing.Listing?.Price;
        var stash = listing.Listing?.Stash;
        return new SelectedListing
        {
            ResultId = listing.Id ?? "",
            QueryId = queryId,
            Realm = url.Realm,
            League = url.League,
            Name = item.Name ?? "",
            TypeLine = item.TypeLine ?? "",
            BaseType = item.BaseType ?? "",
            Ilvl = item.Ilvl,
            Rarity = item.Rarity ?? "",
            SellerIgn = account?.LastCharacterName ?? account?.Name ?? "",
            WhisperToken = listing.Listing?.ResolveWhisperToken(),
            PriceText = price == null ? "" : $"{price.Amount} {price.Currency}",
            PriceAmount = price?.Amount,
            PriceCurrency = price?.Currency ?? "",
            PriceType = price?.Type ?? "",
            StashTab = stash?.Name ?? "",
            StashX = stash?.X,
            StashY = stash?.Y,
            RunStatus = listing.Gone == true
                ? ListingRunStatus.Gone
                : string.IsNullOrWhiteSpace(listing.Listing?.ResolveWhisperToken())
                    ? ListingRunStatus.SkippedNoToken
                    : ListingRunStatus.Pending,
        };
    }
}

public sealed class FetchBatchResult
{
    public List<SelectedListing> Listings { get; init; } = [];
    public string QueryId { get; init; } = "";
    public string TransportDetail { get; init; } = "";
    public DateTime FetchedAtUtc { get; init; } = DateTime.UtcNow;
    public string Error { get; init; }
}
