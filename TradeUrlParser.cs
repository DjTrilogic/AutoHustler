using System;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace AutoHustler;

public static class TradeUrlParser
{
    // https://www.pathofexile.com/trade2/search/poe2/Runes%20of%20Aldur/rPVDjkoGuQ
    private static readonly Regex TradeUrlWithIdRegex = new(
        @"^https?://(?:www\.)?pathofexile\.com/trade2/search/(?<realm>[^/]+)/(?<league>[^/?#]+)/(?<queryId>[A-Za-z0-9_-]+)/?(?:\?.*)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // https://www.pathofexile.com/trade2/search/poe2/League?q={...}
    private static readonly Regex TradeUrlWithQueryRegex = new(
        @"^https?://(?:www\.)?pathofexile\.com/trade2/search/(?<realm>[^/]+)/(?<league>[^/?#]+)/?\?(?<query>.+)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool TryParse(string url, out TradeUrlParts parts, out string error)
    {
        parts = null;
        error = null;

        if (string.IsNullOrWhiteSpace(url))
        {
            error = "Trade URL is empty.";
            return false;
        }

        var trimmed = url.Trim();

        var withId = TradeUrlWithIdRegex.Match(trimmed);
        if (withId.Success)
        {
            if (!TryDecodeLeague(withId.Groups["league"].Value, out var league, out error))
                return false;

            parts = new TradeUrlParts
            {
                Realm = withId.Groups["realm"].Value,
                League = league,
                QueryId = withId.Groups["queryId"].Value,
            };
            return true;
        }

        var withQ = TradeUrlWithQueryRegex.Match(trimmed);
        if (withQ.Success)
        {
            if (!TryDecodeLeague(withQ.Groups["league"].Value, out var league, out error))
                return false;

            string inlineJson;
            try
            {
                inlineJson = ExtractQParam(withQ.Groups["query"].Value);
                if (string.IsNullOrWhiteSpace(inlineJson))
                {
                    error = "Trade URL has no usable ?q= JSON.";
                    return false;
                }

                var token = JToken.Parse(inlineJson);
                if (token is not JObject)
                {
                    error = "Trade URL ?q= must be a JSON object.";
                    return false;
                }

                inlineJson = token.ToString(Newtonsoft.Json.Formatting.None);
            }
            catch (Exception ex)
            {
                error = $"Failed to parse ?q= search JSON from URL: {ex.Message}";
                return false;
            }

            parts = new TradeUrlParts
            {
                Realm = withQ.Groups["realm"].Value,
                League = league,
                QueryId = "",
                InlineSearchJson = inlineJson,
            };
            return true;
        }

        error = "Invalid trade URL. Expected /trade2/search/{realm}/{league}/{queryId} or ?q={json}.";
        return false;
    }

    private static string ExtractQParam(string queryWithoutQuestion)
    {
        var q = queryWithoutQuestion.TrimStart('?');
        foreach (var part in q.Split('&'))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0)
                continue;
            var key = part[..eq];
            if (!string.Equals(key, "q", StringComparison.OrdinalIgnoreCase))
                continue;
            return Uri.UnescapeDataString(part[(eq + 1)..].Replace('+', ' '));
        }

        return null;
    }

    private static bool TryDecodeLeague(string leagueEncoded, out string league, out string error)
    {
        league = null;
        error = null;
        try
        {
            league = Uri.UnescapeDataString(leagueEncoded.Replace('+', ' '));
        }
        catch (Exception)
        {
            error = "Failed to decode league name from URL.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(league))
        {
            error = "Trade URL is missing league.";
            return false;
        }

        return true;
    }
}
