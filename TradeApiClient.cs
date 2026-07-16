using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AutoHustler;

public sealed class TradeApiClient : IDisposable
{
    private const string PoeHost = "www.pathofexile.com";
    private static readonly HttpClient Http = CreateClient();

    private int? _ee2Port;
    private string _transportDetail = "direct";

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new HttpClientHandler { UseCookies = false });
        client.Timeout = TimeSpan.FromSeconds(30);
        client.DefaultRequestHeaders.TryAddWithoutValidation(
            "User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
        return client;
    }

    public void Dispose()
    {
        // Shared static HttpClient — do not dispose.
    }

    public string TransportDetail => _transportDetail;

    public async Task<FetchBatchResult> SearchAndFetchAsync(
        TradeUrlParts urlParts,
        string searchJson,
        string sessionCookie,
        bool useEe2Proxy,
        int manualEe2Port,
        int maxResults,
        CancellationToken ct)
    {
        if (!ConfigureTransport(useEe2Proxy, manualEe2Port, sessionCookie, out var transportError))
            return new FetchBatchResult { Error = transportError };

        var resolvedJson = await TryResolveSearchJsonAsync(urlParts, searchJson, sessionCookie, ct)
            .ConfigureAwait(false);
        if (resolvedJson == null)
        {
            return new FetchBatchResult
            {
                Error = "Could not obtain search JSON. Paste Search JSON, use a ?q= URL, or ensure EE2 proxy can GET the saved search.",
            };
        }

        var search = await SearchAsync(urlParts, resolvedJson, sessionCookie, ct).ConfigureAwait(false);
        if (search.Error != null)
            return new FetchBatchResult { Error = $"Search error: {search.Error.Message}" };

        if (search.Result == null || search.Result.Count == 0)
            return new FetchBatchResult { Error = "Search returned no results." };

        var queryId = string.IsNullOrWhiteSpace(search.Id) ? urlParts.QueryId : search.Id;
        var take = Math.Clamp(maxResults, 1, 10);
        var ids = search.Result.Take(take).ToList();

        var fetch = await FetchAsync(ids, queryId, urlParts.Realm, sessionCookie, ct).ConfigureAwait(false);
        if (fetch.Error != null)
            return new FetchBatchResult { Error = $"Fetch error: {fetch.Error.Message}" };

        if (fetch.Result == null || fetch.Result.Count == 0)
            return new FetchBatchResult { Error = "Fetch returned no listings." };

        var byId = fetch.Result.Where(r => r != null).ToDictionary(r => r.Id ?? "", r => r);
        var listings = new System.Collections.Generic.List<SelectedListing>();
        foreach (var id in ids)
        {
            if (!byId.TryGetValue(id, out var raw) || raw.Item == null)
                continue;
            listings.Add(SelectedListing.FromFetch(raw, urlParts, queryId));
        }

        if (listings.Count == 0)
            return new FetchBatchResult { Error = "Fetch returned no usable listings." };

        return new FetchBatchResult
        {
            Listings = listings,
            QueryId = queryId,
            TransportDetail = _transportDetail,
            FetchedAtUtc = DateTime.UtcNow,
        };
    }

    public async Task<string> WhisperListingAsync(
        SelectedListing listing,
        string sessionCookie,
        bool useEe2Proxy,
        int manualEe2Port,
        CancellationToken ct)
    {
        if (listing == null)
            return "No listing selected.";

        if (!ConfigureTransport(useEe2Proxy, manualEe2Port, sessionCookie, out var transportError))
            return transportError;

        if (string.IsNullOrWhiteSpace(listing.WhisperToken))
            return "listing.hideout_token is missing.";

        return await WhisperAsync(listing.WhisperToken, listing, sessionCookie, ct).ConfigureAwait(false);
    }

    private bool ConfigureTransport(bool useEe2Proxy, int manualEe2Port, string sessionCookie, out string error)
    {
        error = null;
        _ee2Port = null;
        _transportDetail = "direct";

        if (useEe2Proxy)
        {
            if (Ee2ProxyDiscovery.TryResolve(manualEe2Port, out var port, out var detail))
            {
                _ee2Port = port;
                _transportDetail = detail;
                return true;
            }

            // Fall through to direct if cookie is available.
            if (string.IsNullOrWhiteSpace(sessionCookie))
            {
                error = $"{detail} Start Exiled Exchange 2 (and log in via its browser), or paste a Session Cookie for direct mode.";
                return false;
            }

            _transportDetail = "direct (EE2 unavailable)";
            return true;
        }

        if (string.IsNullOrWhiteSpace(sessionCookie))
        {
            error = "Session Cookie required when EE2 proxy is disabled.";
            return false;
        }

        return true;
    }

    private async Task<string> TryResolveSearchJsonAsync(
        TradeUrlParts urlParts,
        string searchJson,
        string sessionCookie,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(searchJson))
        {
            if (!IsValidJsonObject(searchJson, out _))
                return null;
            return searchJson.Trim();
        }

        if (!string.IsNullOrWhiteSpace(urlParts.InlineSearchJson))
            return EnsurePostBody(urlParts.InlineSearchJson);

        if (string.IsNullOrWhiteSpace(urlParts.QueryId))
            return null;

        // Recover saved search filters: GET /api/trade2/search/{realm}/{league}/{queryId}
        var saved = await GetSavedSearchAsync(urlParts, sessionCookie, ct).ConfigureAwait(false);
        if (saved == null)
            return null;

        return BuildPostBodyFromSavedQuery(saved);
    }

    private async Task<JObject> GetSavedSearchAsync(TradeUrlParts urlParts, string sessionCookie, CancellationToken ct)
    {
        var leagueEncoded = Uri.EscapeDataString(urlParts.League);
        var path = $"{PoeHost}/api/trade2/search/{urlParts.Realm}/{leagueEncoded}/{Uri.EscapeDataString(urlParts.QueryId)}";

        using var request = new HttpRequestMessage(HttpMethod.Get, BuildRequestUri(path));
        ApplyAuth(request, sessionCookie);

        using var response = await Http.SendAsync(request, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return null;

        try
        {
            var jo = JObject.Parse(body);
            if (jo["error"] != null)
                return null;
            return jo;
        }
        catch
        {
            return null;
        }
    }

    private static string BuildPostBodyFromSavedQuery(JObject saved)
    {
        // Live response shape: { "id": "...", "query": { ... } }
        var query = saved["query"] as JObject;
        if (query != null)
        {
            var body = new JObject
            {
                ["query"] = query,
                ["sort"] = saved["sort"] ?? new JObject { ["price"] = "asc" },
            };
            return body.ToString(Formatting.None);
        }

        // Already a full POST body.
        if (saved["query"] == null && saved["status"] == null)
            return EnsurePostBody(saved.ToString(Formatting.None));

        return EnsurePostBody(saved.ToString(Formatting.None));
    }

    private static string EnsurePostBody(string json)
    {
        var token = JToken.Parse(json);
        if (token is not JObject obj)
            throw new InvalidOperationException("Search JSON must be an object.");

        // Inline ?q= sometimes is the full body, sometimes just the query object.
        if (obj["query"] == null)
        {
            return new JObject
            {
                ["query"] = obj,
                ["sort"] = new JObject { ["price"] = "asc" },
            }.ToString(Formatting.None);
        }

        if (obj["sort"] == null)
            obj["sort"] = new JObject { ["price"] = "asc" };

        return obj.ToString(Formatting.None);
    }

    private async Task<SearchResponse> SearchAsync(
        TradeUrlParts urlParts,
        string searchJson,
        string sessionCookie,
        CancellationToken ct)
    {
        var leagueEncoded = Uri.EscapeDataString(urlParts.League);
        var path = $"{PoeHost}/api/trade2/search/{urlParts.Realm}/{leagueEncoded}";

        using var request = new HttpRequestMessage(HttpMethod.Post, BuildRequestUri(path));
        request.Content = new StringContent(searchJson, Encoding.UTF8, "application/json");
        ApplyAuth(request, sessionCookie);

        using var response = await Http.SendAsync(request, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            return new SearchResponse { Error = new TradeApiError { Code = (int)response.StatusCode, Message = Truncate(SafeApiMessage(body, response.StatusCode)) } };

        var parsed = JsonConvert.DeserializeObject<SearchResponse>(body) ?? new SearchResponse();
        if (parsed.Error != null && !string.IsNullOrWhiteSpace(parsed.Error.Message))
            return parsed;
        return parsed;
    }

    private async Task<FetchResponse> FetchAsync(
        System.Collections.Generic.List<string> resultIds,
        string queryId,
        string realm,
        string sessionCookie,
        CancellationToken ct)
    {
        var ids = string.Join(",", resultIds);
        var path =
            $"{PoeHost}/api/trade2/fetch/{ids}?query={Uri.EscapeDataString(queryId)}&realm={Uri.EscapeDataString(realm)}";

        using var request = new HttpRequestMessage(HttpMethod.Get, BuildRequestUri(path));
        ApplyAuth(request, sessionCookie);

        using var response = await Http.SendAsync(request, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            return new FetchResponse { Error = new TradeApiError { Code = (int)response.StatusCode, Message = Truncate(SafeApiMessage(body, response.StatusCode)) } };

        return JsonConvert.DeserializeObject<FetchResponse>(body) ?? new FetchResponse();
    }

    private Uri BuildRequestUri(string hostAndPath)
    {
        if (_ee2Port is int port)
            return new Uri(Ee2ProxyDiscovery.ProxyUrl(port, hostAndPath));

        return new Uri("https://" + hostAndPath);
    }

    private async Task<string> WhisperAsync(
        string token,
        SelectedListing selected,
        string sessionCookie,
        CancellationToken ct)
    {
        var error = await SendWhisperAsync(token, selected, sessionCookie, useEe2: _ee2Port != null, ct)
            .ConfigureAwait(false);
        if (error == null)
            return null;

        // EE2's proxy strips Origin; browser whispers send it. Retry direct if the user pasted cookies.
        if (_ee2Port != null
            && !string.IsNullOrWhiteSpace(sessionCookie)
            && IsForbidden(error))
        {
            var directError = await SendWhisperAsync(token, selected, sessionCookie, useEe2: false, ct)
                .ConfigureAwait(false);
            if (directError == null)
            {
                _transportDetail += " + direct travel";
                return null;
            }

            return ExplainWhisperFailure(directError);
        }

        return ExplainWhisperFailure(error);
    }

    private async Task<string> SendWhisperAsync(
        string token,
        SelectedListing selected,
        string sessionCookie,
        bool useEe2,
        CancellationToken ct)
    {
        var path = $"{PoeHost}/api/trade2/whisper";
        var payload = JsonConvert.SerializeObject(new { token });
        var uri = useEe2 && _ee2Port is int port
            ? new Uri(Ee2ProxyDiscovery.ProxyUrl(port, path))
            : new Uri("https://" + path);

        using var request = new HttpRequestMessage(HttpMethod.Post, uri);
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        ApplyBrowserHeaders(request, selected);
        if (!useEe2)
            ApplyCookieHeader(request, sessionCookie);

        using var response = await Http.SendAsync(request, ct).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (response.IsSuccessStatusCode)
            return null;

        return Truncate(SafeApiMessage(body, response.StatusCode));
    }

    private static void ApplyBrowserHeaders(HttpRequestMessage request, SelectedListing selected)
    {
        // Match the trade site XHR as closely as EE2 allows (it strips Origin).
        request.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
        request.Headers.TryAddWithoutValidation("Origin", "https://www.pathofexile.com");

        var league = Uri.EscapeDataString(selected.League ?? "");
        var queryId = selected.QueryId;
        var referer = string.IsNullOrWhiteSpace(queryId)
            ? $"https://www.pathofexile.com/trade2/search/{selected.Realm}/{league}"
            : $"https://www.pathofexile.com/trade2/search/{selected.Realm}/{league}/{queryId}";
        request.Headers.TryAddWithoutValidation("Referer", referer);
    }

    private void ApplyAuth(HttpRequestMessage request, string sessionCookie)
    {
        // EE2 proxy injects session cookies itself — do not send a Cookie header there.
        if (_ee2Port != null)
            return;

        ApplyCookieHeader(request, sessionCookie);
    }

    private static void ApplyCookieHeader(HttpRequestMessage request, string sessionCookie)
    {
        if (string.IsNullOrWhiteSpace(sessionCookie))
            return;

        var cookie = sessionCookie.Trim();
        if (!cookie.Contains('=') && !cookie.Contains(';'))
            cookie = "POESESSID=" + cookie;

        request.Headers.TryAddWithoutValidation("Cookie", cookie);
    }

    private static bool IsForbidden(string error) =>
        error != null
        && (error.Contains("Forbidden", StringComparison.OrdinalIgnoreCase)
            || error.Contains("403", StringComparison.Ordinal));

    private static string ExplainWhisperFailure(string error)
    {
        if (!IsForbidden(error))
            return error;

        return $"{error}. Common causes: character not online in-game; hideout_token expired (~5 min); " +
               "or Travel to hideout needs a full browser session (paste Session Cookie under Fallbacks and retry).";
    }

    private static bool IsValidJsonObject(string json, out string error)
    {
        error = null;
        try
        {
            var token = JToken.Parse(json);
            if (token is not JObject)
            {
                error = "root must be a JSON object.";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string SafeApiMessage(string body, System.Net.HttpStatusCode status)
    {
        try
        {
            var jo = JObject.Parse(body);
            var msg = jo["error"]?["message"]?.Value<string>();
            if (!string.IsNullOrWhiteSpace(msg))
                return msg;
        }
        catch
        {
            // ignore parse failures
        }

        return $"HTTP {(int)status}";
    }

    private static string Truncate(string s, int max = 200)
    {
        if (string.IsNullOrEmpty(s))
            return s;
        return s.Length <= max ? s : s[..max] + "…";
    }
}
