using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ExileCore2;
using ExileCore2.PoEMemory.Elements;
using ExileCore2.PoEMemory.Elements.InventoryElements;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Helpers;
using ImGuiNET;
using Vector2 = System.Numerics.Vector2;
using Vector4 = System.Numerics.Vector4;

namespace AutoHustler;

public partial class AutoHustler : BaseSettingsPlugin<AutoHustlerSettings>
{
    private readonly TradeApiClient _api = new();
    private readonly List<(DateTime Utc, string Level, string Message)> _log = [];
    private List<SelectedListing> _listings = [];
    private int _currentIndex = -1;
    private DateTime? _fetchedAtUtc;
    private string _transport = "";
    private string _status = "Idle — paste a trade URL, keep EE2 open (logged in), then Fetch.";
    private bool _busy;
    private CancellationTokenSource _cts;
    private InventoryItemSnapshot _uniqueMatch;
    private string _matchStatus = "";
    private string _shopSource = "";
    private long _autoClickedAddress;

    private bool _botRunning;
    private int _botBuys;
    private int _botMisses;
    private int _botAttempted;
    private string _botPhase = "";
    private readonly Random _rng = new();

    private SelectedListing Current =>
        _currentIndex >= 0 && _currentIndex < _listings.Count ? _listings[_currentIndex] : null;

    public override bool Initialise()
    {
        RegisterHotkey(Settings.RunSearchHotkey);
        RegisterHotkey(Settings.WhisperNextHotkey);
        RegisterHotkey(Settings.CtrlClickHotkey);
        RegisterHotkey(Settings.Bot.ToggleHotkey);
        EnsureTradePresetsMigrated();
        Log("info", "AutoHustler ready.");
        return true;
    }

    private static void RegisterHotkey(ExileCore2.Shared.Nodes.HotkeyNodeV2 node)
    {
        Input.RegisterKey(node.Value);
        node.OnValueChanged += () => Input.RegisterKey(node.Value);
    }

    public override void DrawSettings()
    {
        if (ImGui.BeginTabBar("##ah_tabs"))
        {
            if (ImGui.BeginTabItem("Control"))
            {
                DrawControlTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Trades"))
            {
                DrawTradesTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Listings"))
            {
                DrawListingsTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Bot"))
            {
                DrawBotTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Log"))
            {
                DrawLogTab();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Settings"))
            {
                base.DrawSettings();
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }
    }

    private void DrawControlTab()
    {
        ImGui.TextWrapped(
            "Hideout shops use PurchaseWindow — items are highlighted there after travel. " +
            "Pick a saved trade, Fetch once, then Travel to hideout through the cached list.");

        DrawTradeSelector("control");

        if (ImGui.CollapsingHeader("Fallbacks (optional)##ah"))
        {
            var json = Settings.SearchJson.Value ?? "";
            if (ImGui.InputTextMultiline("Search JSON##ah", ref json, 64 * 1024, new Vector2(-1, 80)))
                Settings.SearchJson.Value = json;

            var cookie = Settings.SessionCookie.Value ?? "";
            if (ImGui.InputText("Session Cookie##ah", ref cookie, 2048, ImGuiInputTextFlags.Password))
                Settings.SessionCookie.Value = cookie;
        }

        if (ImGui.Button("Detect EE2##ah") && !_busy)
        {
            if (Ee2ProxyDiscovery.TryResolve(Settings.Ee2ProxyPort.Value, out _, out var detail))
            {
                _status = detail;
                Log("ok", detail);
            }
            else
            {
                _status = detail;
                Log("warn", detail);
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Fetch + Travel to hideout##ah") && !_busy && !_botRunning)
            _ = FetchAndWhisperFirstAsync();

        ImGui.SameLine();
        if (ImGui.Button("Travel to hideout (next)##ah") && !_busy && !_botRunning)
            _ = WhisperNextAsync();

        ImGui.SameLine();
        if (ImGui.Button("Clear##ah") && !_botRunning)
            ClearState();

        ImGui.Separator();
        ImGui.TextColored(new Vector4(0.85f, 0.9f, 1f, 1f), _status);
        ImGui.TextDisabled($"Transport: {_transport} | Match: {_matchStatus} | Shop: {_shopSource}");

        if (_fetchedAtUtc is DateTime fetched)
            ImGui.Text($"Last fetch: {fetched.ToLocalTime():HH:mm:ss} ({_listings.Count} listings)");

        var cur = Current;
        if (cur != null)
        {
            ImGui.Spacing();
            ImGui.TextColored(new Vector4(0.4f, 1f, 0.5f, 1f), "Current target");
            ImGui.BulletText($"{cur.DisplayName}  |  {cur.BaseType} ilvl {cur.Ilvl}");
            ImGui.BulletText($"Seller: {cur.SellerIgn}  |  Price: {cur.PriceText}");
            ImGui.BulletText($"Stash: tab '{cur.StashTab}' @ ({cur.StashX},{cur.StashY})  |  Status: {cur.RunStatus}");
            ImGui.BulletText($"Index: {_currentIndex + 1}/{_listings.Count}");
        }
    }

    private void DrawListingsTab()
    {
        if (_listings.Count == 0)
        {
            ImGui.TextDisabled("No listings yet. Use Fetch + Travel to hideout.");
            return;
        }

        if (ImGui.BeginTable("##ah_listings", 7,
                ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable,
                new Vector2(-1, 280)))
        {
            ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 28);
            ImGui.TableSetupColumn("Item");
            ImGui.TableSetupColumn("Price", ImGuiTableColumnFlags.WidthFixed, 90);
            ImGui.TableSetupColumn("Seller");
            ImGui.TableSetupColumn("Cell", ImGuiTableColumnFlags.WidthFixed, 50);
            ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthFixed, 100);
            ImGui.TableSetupColumn("Go", ImGuiTableColumnFlags.WidthFixed, 44);
            ImGui.TableHeadersRow();

            for (var i = 0; i < _listings.Count; i++)
            {
                var listing = _listings[i];
                var isCurrent = i == _currentIndex;
                ImGui.TableNextRow();
                if (isCurrent)
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.ColorConvertFloat4ToU32(new Vector4(0.15f, 0.35f, 0.15f, 0.55f)));

                ImGui.TableNextColumn();
                ImGui.Text(isCurrent ? $"[{i}]" : $"{i}");

                ImGui.TableNextColumn();
                ImGui.Text(listing.DisplayName);

                ImGui.TableNextColumn();
                ImGui.Text(listing.PriceText);

                ImGui.TableNextColumn();
                ImGui.Text(listing.SellerIgn);

                ImGui.TableNextColumn();
                ImGui.Text(listing.StashX is int x && listing.StashY is int y ? $"{x},{y}" : "-");

                ImGui.TableNextColumn();
                DrawStatusCell(listing);

                ImGui.TableNextColumn();
                if (ImGui.SmallButton($"Go##w{i}") && !_busy && !_botRunning)
                {
                    _currentIndex = i;
                    _ = WhisperCurrentAsync();
                }
            }

            ImGui.EndTable();
        }
    }

    private static void DrawStatusCell(SelectedListing listing)
    {
        var (label, color) = listing.RunStatus switch
        {
            ListingRunStatus.Pending => ("pending", new Vector4(0.8f, 0.8f, 0.8f, 1)),
            ListingRunStatus.Whispered => ("hideout", new Vector4(0.3f, 1f, 0.4f, 1)),
            ListingRunStatus.WhisperFailed => ("travel failed", new Vector4(1f, 0.35f, 0.35f, 1)),
            ListingRunStatus.SkippedNoToken => ("no token", new Vector4(1f, 0.75f, 0.2f, 1)),
            ListingRunStatus.SkippedMiss => ("miss", new Vector4(1f, 0.6f, 0.2f, 1)),
            ListingRunStatus.Bought => ("bought", new Vector4(0.2f, 0.9f, 1f, 1)),
            ListingRunStatus.Gone => ("gone", new Vector4(0.6f, 0.6f, 0.6f, 1)),
            _ => (listing.RunStatus.ToString(), new Vector4(1, 1, 1, 1)),
        };
        ImGui.TextColored(color, label);
    }

    private void DrawLogTab()
    {
        if (ImGui.Button("Clear log##ah"))
            _log.Clear();

        ImGui.BeginChild("##ah_log", new Vector2(-1, 320), ImGuiChildFlags.Border);
        foreach (var (utc, level, message) in _log)
        {
            var color = level switch
            {
                "ok" => new Vector4(0.35f, 1f, 0.45f, 1),
                "warn" => new Vector4(1f, 0.8f, 0.25f, 1),
                "error" => new Vector4(1f, 0.4f, 0.4f, 1),
                _ => new Vector4(0.75f, 0.85f, 1f, 1),
            };
            ImGui.TextColored(color, $"{utc.ToLocalTime():HH:mm:ss} [{level}] {message}");
        }

        if (ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - 8)
            ImGui.SetScrollHereY(1f);
        ImGui.EndChild();
    }

    public override void Tick()
    {
        if (!Settings.Enable)
            return;

        if (!_busy && !_botRunning && Settings.RunSearchHotkey.PressedOnce())
            _ = FetchAndWhisperFirstAsync();

        if (!_busy && !_botRunning && Settings.WhisperNextHotkey.PressedOnce())
            _ = WhisperNextAsync();

        if (Settings.Bot.ToggleHotkey.PressedOnce())
        {
            if (_botRunning)
                StopBot("Stopped by hotkey.");
            else if (!_busy)
                _ = StartBotAsync();
        }

        UpdateShopMatch();

        // Manual auto-click is disabled while the bot owns clicking.
        if (_botRunning || _uniqueMatch == null)
            return;

        if (Settings.EnableCtrlClick.Value
            && _uniqueMatch.Address != 0
            && _uniqueMatch.Address != _autoClickedAddress)
        {
            _autoClickedAddress = _uniqueMatch.Address;
            TryCtrlClick(_uniqueMatch);
            Log("ok", "Auto Ctrl+Click on unique match.");
        }
        else if (Settings.CtrlClickHotkey.PressedOnce())
        {
            TryCtrlClick(_uniqueMatch);
        }
    }

    public override void Render()
    {
        if (!Settings.Enable)
            return;

        var pos = new Vector2(Settings.StatusPanelX.Value, Settings.StatusPanelY.Value);
        var cur = Current;
        var line = _botRunning
            ? $"BOT {_botBuys}/{Settings.Bot.TargetBuys.Value} | {_botPhase} | {_matchStatus}"
            : cur == null
                ? _status
                : $"{cur.DisplayName} @ {cur.PriceText} | {_matchStatus} ({_shopSource})";
        Graphics.DrawTextWithBackground(line, pos, Color.White, Color.FromArgb(180, 0, 0, 0));

        if (_uniqueMatch == null || !_uniqueMatch.TryGetClientRect(out var rect))
            return;

        Graphics.DrawFrame(
            rect.TopLeft,
            rect.BottomRight,
            Settings.HighlightColor.Value,
            Settings.HighlightThickness.Value);
    }

    private async Task FetchAndWhisperFirstAsync()
    {
        if (_busy || _botRunning)
            return;

        _busy = true;
        _cts?.Cancel();
        _cts = new CancellationTokenSource();

        try
        {
            if (!await FetchListingsAsync(_cts.Token).ConfigureAwait(true))
                return;

            await WhisperCurrentAsync().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            _status = "Cancelled.";
            Log("warn", "Cancelled.");
        }
        catch (Exception ex)
        {
            _status = $"Request failed: {Truncate(ex.Message)}";
            Log("error", Truncate(ex.Message));
            LogError($"AutoHustler: {Truncate(ex.Message)}");
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Search + fetch into cache. Caller owns <see cref="_busy"/>.</summary>
    private async Task<bool> FetchListingsAsync(CancellationToken ct)
    {
        _status = "Fetching…";
        _uniqueMatch = null;
        _autoClickedAddress = 0;
        Log("info", "Search + fetch started.");

        if (!TradeUrlParser.TryParse(Settings.TradeUrl.Value, out var parts, out var parseError))
        {
            _status = parseError;
            Log("error", parseError);
            return false;
        }

        var batch = await _api.SearchAndFetchAsync(
            parts,
            Settings.SearchJson.Value,
            Settings.SessionCookie.Value,
            Settings.UseEe2Proxy.Value,
            Settings.Ee2ProxyPort.Value,
            Settings.FetchCount.Value,
            ct).ConfigureAwait(true);

        if (!string.IsNullOrWhiteSpace(batch.Error))
        {
            _status = batch.Error;
            Log("error", batch.Error);
            return false;
        }

        _listings = batch.Listings;
        _fetchedAtUtc = batch.FetchedAtUtc;
        _transport = batch.TransportDetail;
        _currentIndex = Math.Clamp(Settings.ListingIndex.Value, 0, Math.Max(0, _listings.Count - 1));
        Log("ok", $"Fetched {_listings.Count} listings via {_transport}.");
        return true;
    }

    private async Task WhisperNextAsync()
    {
        if (_busy || _botRunning)
            return;

        if (_listings.Count == 0)
        {
            _status = "No cached listings — Fetch first.";
            Log("warn", _status);
            return;
        }

        var next = FindNextPendingIndex(_currentIndex + 1);
        if (next < 0)
        {
            _status = "No more pending listings in the cached fetch.";
            Log("warn", _status);
            return;
        }

        _currentIndex = next;
        _autoClickedAddress = 0;
        await WhisperCurrentAsync().ConfigureAwait(true);
    }

    private int FindNextPendingIndex(int startInclusive)
    {
        for (var i = Math.Max(0, startInclusive); i < _listings.Count; i++)
        {
            if (_listings[i].RunStatus == ListingRunStatus.Pending
                && !string.IsNullOrWhiteSpace(_listings[i].WhisperToken))
                return i;
        }

        return -1;
    }

    /// <summary>Returns true when whisper succeeded. Caller may own <see cref="_busy"/>.</summary>
    private async Task<bool> WhisperCurrentAsync()
    {
        var listing = Current;
        if (listing == null)
        {
            _status = "No current listing.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(listing.WhisperToken))
        {
            listing.RunStatus = ListingRunStatus.SkippedNoToken;
            _status = $"[{_currentIndex}] no hideout_token — skipping.";
            Log("warn", _status);
            return false;
        }

        var wasBusy = _busy;
        _busy = true;
        try
        {
            _status = $"Travel to hideout [{_currentIndex}] {listing.DisplayName}…";
            Log("info", _status);

            var error = await _api.WhisperListingAsync(
                listing,
                Settings.SessionCookie.Value,
                Settings.UseEe2Proxy.Value,
                Settings.Ee2ProxyPort.Value,
                _cts?.Token ?? CancellationToken.None).ConfigureAwait(true);

            if (error != null)
            {
                listing.RunStatus = ListingRunStatus.WhisperFailed;
                listing.LastError = error;
                _status = $"Travel to hideout failed [{_currentIndex}]: {error}";
                Log("error", _status);
                return false;
            }

            listing.RunStatus = ListingRunStatus.Whispered;
            _transport = _api.TransportDetail;
            _status = $"OK — travel invite sent to {listing.SellerIgn} for '{listing.DisplayName}' ({listing.PriceText}). Arrive at hideout; shop item will highlight.";
            Log("ok", _status);
            return true;
        }
        finally
        {
            if (!wasBusy)
                _busy = false;
        }
    }

    private void ClearState()
    {
        _listings = [];
        _currentIndex = -1;
        _fetchedAtUtc = null;
        _uniqueMatch = null;
        _matchStatus = "";
        _shopSource = "";
        _autoClickedAddress = 0;
        _status = "Cleared.";
        Log("info", "State cleared.");
    }

    private void UpdateShopMatch()
    {
        _uniqueMatch = null;
        _matchStatus = "";
        _shopSource = "";

        var listing = Current;
        if (listing == null)
            return;

        if (!GameController.Game.IsInGameState)
        {
            _matchStatus = "not in game";
            return;
        }

        var snapshots = GetShopOrTradeSnapshots(out var source);
        if (snapshots == null)
        {
            _matchStatus = "shop/trade closed";
            return;
        }

        _shopSource = source;
        if (snapshots.Count == 0)
        {
            _matchStatus = "no items";
            return;
        }

        var matches = ItemMatcher.FindMatches(listing, snapshots);
        if (matches.Count == 0)
        {
            _matchStatus = "not found";
            return;
        }

        if (matches.Count > 1)
        {
            _matchStatus = $"ambiguous ({matches.Count})";
            return;
        }

        _uniqueMatch = matches[0];
        var cell = listing.StashX is int x && listing.StashY is int y ? $" cell({x},{y})" : "";
        var price = !string.IsNullOrWhiteSpace(matches[0].PublicPrice) ? $" price={matches[0].PublicPrice}" : "";
        _matchStatus = $"unique match{cell}{price}";
    }

    private List<InventoryItemSnapshot> GetShopOrTradeSnapshots(out string source)
    {
        var ui = GameController.IngameState.IngameUi;

        var purchaseHideout = ui.PurchaseWindowHideout;
        if (purchaseHideout is { IsVisible: true } && purchaseHideout.TabContainer?.VisibleStash is { } hideoutStash)
        {
            source = "PurchaseWindowHideout";
            return BuildSnapshots(hideoutStash);
        }

        var purchase = ui.PurchaseWindow;
        if (purchase is { IsVisible: true } && purchase.TabContainer?.VisibleStash is { } purchaseStash)
        {
            source = "PurchaseWindow";
            return BuildSnapshots(purchaseStash);
        }

        var trade = ui.TradeWindow;
        if (trade is { IsVisible: true })
        {
            source = "TradeWindow";
            return BuildSnapshotsFromUiItems(trade.OtherOffer);
        }

        var sell = ui.SellWindow;
        if (sell is { IsVisible: true })
        {
            source = "SellWindow";
            return BuildSnapshotsFromUiItems(sell.OtherOfferItems);
        }

        var sellHideout = ui.SellWindowHideout;
        if (sellHideout is { IsVisible: true })
        {
            source = "SellWindowHideout";
            return BuildSnapshotsFromUiItems(sellHideout.OtherOfferItems);
        }

        source = "";
        return null;
    }

    private List<InventoryItemSnapshot> BuildSnapshots(Inventory stash)
    {
        if (stash == null)
            return [];

        var uiByEntity = new Dictionary<long, NormalInventoryItem>();
        var visible = stash.VisibleInventoryItems;
        if (visible != null)
        {
            foreach (var uiItem in visible)
            {
                var addr = uiItem?.Item?.Address ?? 0;
                if (addr != 0)
                    uiByEntity[addr] = uiItem;
            }
        }

        var snapshots = new List<InventoryItemSnapshot>();
        var slots = stash.ServerInventory?.InventorySlotItems;
        if (slots != null && slots.Count > 0)
        {
            foreach (var slot in slots)
            {
                if (slot?.Item == null || slot.Item.Address == 0)
                    continue;

                uiByEntity.TryGetValue(slot.Item.Address, out var uiItem);
                var baseType = GameController.Files.BaseItemTypes.Translate(slot.Item.Path);
                snapshots.Add(ItemMatcher.Snapshot(slot.Item, baseType, uiItem, slot, slot.PosX, slot.PosY));
            }

            return snapshots;
        }

        return BuildSnapshotsFromUiItems(visible);
    }

    private List<InventoryItemSnapshot> BuildSnapshotsFromUiItems(IEnumerable<NormalInventoryItem> items)
    {
        var snapshots = new List<InventoryItemSnapshot>();
        if (items == null)
            return snapshots;

        foreach (var uiItem in items)
        {
            if (uiItem?.Item == null || uiItem.Item.Address == 0)
                continue;

            var baseType = GameController.Files.BaseItemTypes.Translate(uiItem.Item.Path);
            snapshots.Add(ItemMatcher.Snapshot(uiItem.Item, baseType, uiItem));
        }

        return snapshots;
    }

    private void TryCtrlClick(InventoryItemSnapshot item)
    {
        try
        {
            if (!item.TryGetClientRect(out var rect))
            {
                _status = "Ctrl+Click skipped: invalid item rect.";
                Log("warn", _status);
                return;
            }

            var windowOffset = GameController.Window.GetWindowRectangleTimeCache.TopLeft;
            var clickPos = rect.Center + windowOffset;

            Input.KeyDown(Keys.LControlKey);
            Input.SetCursorPos(clickPos);
            Input.Click(MouseButtons.Left);
            Input.KeyUp(Keys.LControlKey);

            _status = "Ctrl+Clicked matched shop item (accept not automated).";
            Log("ok", _status);
        }
        catch (Exception ex)
        {
            Input.KeyUp(Keys.LControlKey);
            _status = $"Ctrl+Click failed: {Truncate(ex.Message)}";
            Log("error", _status);
        }
    }

    private void Log(string level, string message)
    {
        _log.Add((DateTime.UtcNow, level, message));
        if (_log.Count > 300)
            _log.RemoveRange(0, _log.Count - 300);
    }

    public override void OnPluginDestroyForHotReload()
    {
        _cts?.Cancel();
        base.OnPluginDestroyForHotReload();
    }

    public override void Dispose()
    {
        _cts?.Cancel();
        base.Dispose();
    }

    private static string Truncate(string s, int max = 180)
    {
        if (string.IsNullOrEmpty(s))
            return s;
        return s.Length <= max ? s : s[..max] + "…";
    }
}
