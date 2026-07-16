using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ExileCore2;
using ImGuiNET;
using Vector2 = System.Numerics.Vector2;

namespace AutoHustler;

public partial class AutoHustler
{
    private void DrawBotTab()
    {
        var bot = Settings.Bot;

        ImGui.TextWrapped(
            "Bot sends Travel to hideout from a cached fetch (≤10), then Ctrl+Clicks unique shop matches. " +
            "It does not re-fetch every item — only at start, when the list is exhausted, " +
            "or when the cache is older than Refetch after minutes. No P2P trade accept.");

        ImGui.Separator();
        ImGui.Text($"State: {(_botRunning ? "RUNNING" : "idle")}");
        ImGui.Text($"Buys: {_botBuys} / {bot.TargetBuys.Value}");
        ImGui.Text($"Attempted: {_botAttempted}  |  Consecutive misses: {_botMisses}");
        if (_fetchedAtUtc is DateTime fetched)
        {
            var ageSec = (int)(DateTime.UtcNow - fetched).TotalSeconds;
            ImGui.Text($"Cache age: {ageSec}s ({_listings.Count} listings)");
        }
        if (!string.IsNullOrEmpty(_botPhase))
            ImGui.TextWrapped($"Phase: {_botPhase}");

        ImGui.Separator();

        if (!_botRunning)
        {
            if (ImGui.Button("Start bot##ah_bot") && !_busy)
                _ = StartBotAsync();
        }
        else if (ImGui.Button("Stop bot##ah_bot"))
        {
            StopBot("Stopped from Bot tab.");
        }

        ImGui.SameLine();
        ImGui.TextDisabled($"Hotkey: {bot.ToggleHotkey.Value}");

        ImGui.Separator();
        ImGui.Text("Goals & stop policy");
        var target = bot.TargetBuys.Value;
        if (ImGui.SliderInt("Target buys##ah_bot", ref target, 1, 50))
            bot.TargetBuys.Value = target;

        var fetchStart = bot.FetchBeforeStart.Value;
        if (ImGui.Checkbox("Fetch before start##ah_bot", ref fetchStart))
            bot.FetchBeforeStart.Value = fetchStart;

        var refetch = bot.RefetchWhenExhausted.Value;
        if (ImGui.Checkbox("Refetch when list exhausted##ah_bot", ref refetch))
            bot.RefetchWhenExhausted.Value = refetch;

        var refetchMins = bot.RefetchAfterMinutes.Value;
        if (ImGui.SliderInt("Refetch after minutes##ah_bot", ref refetchMins, 0, 30))
            bot.RefetchAfterMinutes.Value = refetchMins;

        var minGap = bot.MinSecondsBetweenRefetches.Value;
        if (ImGui.SliderInt("Min seconds between refetches##ah_bot", ref minGap, 5, 600))
            bot.MinSecondsBetweenRefetches.Value = minGap;

        var stopWhisper = bot.StopOnWhisperFail.Value;
        if (ImGui.Checkbox("Stop on travel fail##ah_bot", ref stopWhisper))
            bot.StopOnWhisperFail.Value = stopWhisper;

        var stopAmb = bot.StopOnAmbiguous.Value;
        if (ImGui.Checkbox("Stop on ambiguous match##ah_bot", ref stopAmb))
            bot.StopOnAmbiguous.Value = stopAmb;

        var skipMiss = bot.SkipOnMiss.Value;
        if (ImGui.Checkbox("Skip on shop/match miss##ah_bot", ref skipMiss))
            bot.SkipOnMiss.Value = skipMiss;

        var maxMiss = bot.MaxConsecutiveMisses.Value;
        if (ImGui.SliderInt("Max consecutive misses##ah_bot", ref maxMiss, 1, 20))
            bot.MaxConsecutiveMisses.Value = maxMiss;

        if (ImGui.CollapsingHeader("Human timing (ms)##ah_bot_timing", ImGuiTreeNodeFlags.DefaultOpen))
        {
            DrawRangePair("Pre-travel", bot.PreWhisperDelayMin, bot.PreWhisperDelayMax);
            DrawRangePair("Post-travel settle", bot.PostWhisperDelayMin, bot.PostWhisperDelayMax);
            DrawRangePair("Shop poll", bot.ShopPollMin, bot.ShopPollMax);

            var shopTimeout = bot.ShopOpenTimeoutMs.Value;
            if (ImGui.SliderInt("Shop open timeout##ah_bot", ref shopTimeout, 2000, 60000))
                bot.ShopOpenTimeoutMs.Value = shopTimeout;

            var stable = bot.MatchStableMs.Value;
            if (ImGui.SliderInt("Match stable time##ah_bot", ref stable, 0, 3000))
                bot.MatchStableMs.Value = stable;

            DrawRangePair("Reaction", bot.ReactionDelayMin, bot.ReactionDelayMax);
            DrawRangePair("Pre-click hover", bot.PreClickDelayMin, bot.PreClickDelayMax);
            DrawRangePair("Ctrl hold", bot.CtrlHoldDelayMin, bot.CtrlHoldDelayMax);
            DrawRangePair("Post-click", bot.PostClickDelayMin, bot.PostClickDelayMax);
            DrawRangePair("Between items", bot.BetweenItemsDelayMin, bot.BetweenItemsDelayMax);
        }

        if (ImGui.CollapsingHeader("Mouse path##ah_bot_mouse", ImGuiTreeNodeFlags.DefaultOpen))
        {
            DrawRangePair("Move duration", bot.MouseMoveDurationMin, bot.MouseMoveDurationMax);

            var steps = bot.MouseMoveSteps.Value;
            if (ImGui.SliderInt("Move steps##ah_bot", ref steps, 1, 40))
                bot.MouseMoveSteps.Value = steps;

            var jitter = bot.ClickJitterPx.Value;
            if (ImGui.SliderInt("Click jitter (px)##ah_bot", ref jitter, 0, 40))
                bot.ClickJitterPx.Value = jitter;
        }

        if (ImGui.CollapsingHeader("Occasional long pause##ah_bot_pause"))
        {
            var chance = bot.LongPauseChancePercent.Value;
            if (ImGui.SliderInt("Chance %##ah_bot", ref chance, 0, 100))
                bot.LongPauseChancePercent.Value = chance;

            DrawRangePair("Long pause", bot.LongPauseMin, bot.LongPauseMax);
        }
    }

    private static void DrawRangePair(
        string label,
        ExileCore2.Shared.Nodes.RangeNode<int> minNode,
        ExileCore2.Shared.Nodes.RangeNode<int> maxNode)
    {
        var min = minNode.Value;
        var max = maxNode.Value;
        var ceiling = Math.Max(maxNode.Max, Math.Max(minNode.Max, Math.Max(min, max)));
        if (ImGui.SliderInt($"{label} min##ah_{label}", ref min, minNode.Min, ceiling))
            minNode.Value = min;
        if (ImGui.SliderInt($"{label} max##ah_{label}", ref max, maxNode.Min, ceiling))
            maxNode.Value = Math.Max(minNode.Value, max);
        if (minNode.Value > maxNode.Value)
            maxNode.Value = minNode.Value;
    }

    private async Task StartBotAsync()
    {
        if (_busy || _botRunning)
            return;

        _botRunning = true;
        _busy = true;
        _botBuys = 0;
        _botMisses = 0;
        _botAttempted = 0;
        _botPhase = "starting";
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        var bot = Settings.Bot;

        Log("info", $"Bot started — target {bot.TargetBuys.Value} buys.");
        _status = $"Bot running — 0 / {bot.TargetBuys.Value}";

        try
        {
            if (bot.FetchBeforeStart.Value || _listings.Count == 0)
            {
                _botPhase = "fetching";
                if (!await FetchListingsAsync(ct).ConfigureAwait(true))
                {
                    FinishBot("Bot stopped: fetch failed.", warn: true);
                    return;
                }
            }

            var searchFrom = Math.Clamp(Settings.ListingIndex.Value, 0, Math.Max(0, _listings.Count - 1));
            var lastFetchAttemptUtc = _fetchedAtUtc ?? DateTime.UtcNow;

            while (!ct.IsCancellationRequested && _botBuys < bot.TargetBuys.Value)
            {
                if (ShouldRefetchByAge(bot, lastFetchAttemptUtc))
                {
                    _botPhase = "periodic refetch (cache age)";
                    Log("info", "Bot: cache aged out — refetching.");
                    if (!await FetchListingsAsync(ct).ConfigureAwait(true))
                    {
                        FinishBot("Bot stopped: periodic refetch failed.", warn: true);
                        return;
                    }

                    lastFetchAttemptUtc = DateTime.UtcNow;
                    searchFrom = 0;
                }

                var next = FindNextPendingIndex(searchFrom);
                if (next < 0)
                    next = FindNextPendingIndex(0);

                if (next < 0)
                {
                    if (bot.RefetchWhenExhausted.Value
                        && CanRefetchNow(bot, lastFetchAttemptUtc))
                    {
                        _botPhase = "refetching (list exhausted)";
                        Log("info", "Bot: list exhausted — refetching.");
                        if (!await FetchListingsAsync(ct).ConfigureAwait(true))
                        {
                            FinishBot("Bot stopped: refetch failed.", warn: true);
                            return;
                        }

                        lastFetchAttemptUtc = DateTime.UtcNow;
                        searchFrom = 0;
                        next = FindNextPendingIndex(0);
                    }

                    if (next < 0)
                    {
                        FinishBot("Bot stopped: no pending listings left.", warn: true);
                        return;
                    }
                }

                _currentIndex = next;
                _uniqueMatch = null;
                _autoClickedAddress = 0;
                _botAttempted++;
                searchFrom = next + 1;

                var listing = Current;
                _botPhase = $"pre-travel [{next}] {listing?.DisplayName}";
                await HumanDelayAsync(bot.PreWhisperDelayMin.Value, bot.PreWhisperDelayMax.Value, ct)
                    .ConfigureAwait(true);

                _botPhase = $"Travel to hideout [{next}]";
                var whispered = await WhisperCurrentAsync().ConfigureAwait(true);
                if (!whispered)
                {
                    if (listing?.RunStatus == ListingRunStatus.SkippedNoToken)
                        continue;

                    if (bot.StopOnWhisperFail.Value)
                    {
                        FinishBot($"Bot stopped: Travel to hideout failed [{next}].", warn: true);
                        return;
                    }

                    continue;
                }

                _botPhase = "post-travel settle";
                await HumanDelayAsync(bot.PostWhisperDelayMin.Value, bot.PostWhisperDelayMax.Value, ct)
                    .ConfigureAwait(true);

                _botPhase = "waiting for shop / unique match";
                var wait = await WaitForStableUniqueMatchAsync(ct).ConfigureAwait(true);
                if (wait == MatchWaitResult.Cancelled)
                    return;

                if (wait == MatchWaitResult.Ambiguous)
                {
                    listing.RunStatus = ListingRunStatus.SkippedMiss;
                    listing.LastError = "ambiguous match";
                    if (bot.StopOnAmbiguous.Value)
                    {
                        FinishBot($"Bot stopped: ambiguous match [{next}].", warn: true);
                        return;
                    }

                    _botMisses++;
                    if (_botMisses >= bot.MaxConsecutiveMisses.Value)
                    {
                        FinishBot($"Bot stopped: {_botMisses} consecutive misses.", warn: true);
                        return;
                    }

                    continue;
                }

                if (wait != MatchWaitResult.Matched)
                {
                    listing.RunStatus = ListingRunStatus.SkippedMiss;
                    listing.LastError = _matchStatus;
                    Log("warn", $"Bot miss [{next}]: {_matchStatus}");

                    if (!bot.SkipOnMiss.Value)
                    {
                        FinishBot($"Bot stopped: miss [{next}] ({_matchStatus}).", warn: true);
                        return;
                    }

                    _botMisses++;
                    if (_botMisses >= bot.MaxConsecutiveMisses.Value)
                    {
                        FinishBot($"Bot stopped: {_botMisses} consecutive misses.", warn: true);
                        return;
                    }

                    continue;
                }

                _botPhase = "reaction";
                await HumanDelayAsync(bot.ReactionDelayMin.Value, bot.ReactionDelayMax.Value, ct)
                    .ConfigureAwait(true);

                if (_uniqueMatch == null)
                {
                    listing.RunStatus = ListingRunStatus.SkippedMiss;
                    listing.LastError = "match lost before click";
                    _botMisses++;
                    continue;
                }

                _botPhase = $"buying [{next}]";
                var clicked = await HumanizedCtrlClickAsync(_uniqueMatch, ct).ConfigureAwait(true);
                if (!clicked)
                {
                    listing.RunStatus = ListingRunStatus.SkippedMiss;
                    listing.LastError = "ctrl+click failed";
                    if (!bot.SkipOnMiss.Value)
                    {
                        FinishBot($"Bot stopped: Ctrl+Click failed [{next}].", warn: true);
                        return;
                    }

                    _botMisses++;
                    continue;
                }

                listing.RunStatus = ListingRunStatus.Bought;
                _botBuys++;
                _botMisses = 0;
                _autoClickedAddress = _uniqueMatch.Address;
                Log("ok", $"Bot buy {_botBuys}/{bot.TargetBuys.Value}: [{next}] {listing.DisplayName}");
                _status = $"Bot buy {_botBuys}/{bot.TargetBuys.Value}";

                _botPhase = "post-click";
                await HumanDelayAsync(bot.PostClickDelayMin.Value, bot.PostClickDelayMax.Value, ct)
                    .ConfigureAwait(true);

                if (_botBuys >= bot.TargetBuys.Value)
                    break;

                _botPhase = "between items";
                await HumanDelayAsync(bot.BetweenItemsDelayMin.Value, bot.BetweenItemsDelayMax.Value, ct)
                    .ConfigureAwait(true);

                if (_rng.Next(100) < bot.LongPauseChancePercent.Value)
                {
                    _botPhase = "long pause";
                    await HumanDelayAsync(bot.LongPauseMin.Value, bot.LongPauseMax.Value, ct)
                        .ConfigureAwait(true);
                }
            }

            if (!ct.IsCancellationRequested)
                FinishBot($"Bot finished — {_botBuys}/{bot.TargetBuys.Value} buys.", warn: false);
        }
        catch (OperationCanceledException)
        {
            // StopBot/hotkey already logged.
            if (_botRunning)
                FinishBot("Bot cancelled.", warn: true);
        }
        catch (Exception ex)
        {
            Log("error", $"Bot error: {Truncate(ex.Message)}");
            FinishBot($"Bot error: {Truncate(ex.Message)}", warn: true);
        }
        finally
        {
            _botRunning = false;
            _busy = false;
            _botPhase = "";
        }
    }

    private void StopBot(string reason) => FinishBot(reason, warn: true, cancel: true);

    private void FinishBot(string reason, bool warn, bool cancel = false)
    {
        if (cancel)
            _cts?.Cancel();
        _botRunning = false;
        _botPhase = "";
        _status = reason;
        Log(warn ? "warn" : "ok", reason);
    }

    private bool ShouldRefetchByAge(BotSettings bot, DateTime lastFetchAttemptUtc)
    {
        if (bot.RefetchAfterMinutes.Value <= 0)
            return false;
        if (!CanRefetchNow(bot, lastFetchAttemptUtc))
            return false;

        var fetched = _fetchedAtUtc ?? lastFetchAttemptUtc;
        return (DateTime.UtcNow - fetched).TotalMinutes >= bot.RefetchAfterMinutes.Value;
    }

    private static bool CanRefetchNow(BotSettings bot, DateTime lastFetchAttemptUtc) =>
        (DateTime.UtcNow - lastFetchAttemptUtc).TotalSeconds >= bot.MinSecondsBetweenRefetches.Value;

    private enum MatchWaitResult
    {
        Matched,
        Timeout,
        Ambiguous,
        Cancelled,
    }

    private async Task<MatchWaitResult> WaitForStableUniqueMatchAsync(CancellationToken ct)
    {
        var bot = Settings.Bot;
        var deadline = DateTime.UtcNow.AddMilliseconds(bot.ShopOpenTimeoutMs.Value);
        DateTime? stableSince = null;
        long stableAddress = 0;

        while (!ct.IsCancellationRequested)
        {
            if (DateTime.UtcNow >= deadline)
                return MatchWaitResult.Timeout;

            // Tick updates match state; read current snapshot.
            if (_matchStatus.StartsWith("ambiguous", StringComparison.OrdinalIgnoreCase))
                return MatchWaitResult.Ambiguous;

            if (_uniqueMatch != null && _uniqueMatch.Address != 0)
            {
                if (_uniqueMatch.Address != stableAddress)
                {
                    stableAddress = _uniqueMatch.Address;
                    stableSince = DateTime.UtcNow;
                }
                else if (stableSince.HasValue
                         && (DateTime.UtcNow - stableSince.Value).TotalMilliseconds >= bot.MatchStableMs.Value)
                {
                    return MatchWaitResult.Matched;
                }
            }
            else
            {
                stableSince = null;
                stableAddress = 0;
            }

            await HumanDelayAsync(bot.ShopPollMin.Value, bot.ShopPollMax.Value, ct).ConfigureAwait(true);
        }

        return MatchWaitResult.Cancelled;
    }

    private async Task<bool> HumanizedCtrlClickAsync(InventoryItemSnapshot item, CancellationToken ct)
    {
        try
        {
            if (!item.TryGetClientRect(out var rect))
            {
                Log("warn", "Bot Ctrl+Click skipped: invalid item rect.");
                return false;
            }

            var bot = Settings.Bot;
            var windowOffset = GameController.Window.GetWindowRectangleTimeCache.TopLeft;
            var jitter = bot.ClickJitterPx.Value;
            var jx = jitter <= 0 ? 0 : _rng.Next(-jitter, jitter + 1);
            var jy = jitter <= 0 ? 0 : _rng.Next(-jitter, jitter + 1);
            var target = rect.Center + windowOffset + new Vector2(jx, jy);

            await MoveMouseHumanAsync(target, ct).ConfigureAwait(true);
            await HumanDelayAsync(bot.PreClickDelayMin.Value, bot.PreClickDelayMax.Value, ct)
                .ConfigureAwait(true);

            Input.KeyDown(Keys.LControlKey);
            await HumanDelayAsync(bot.CtrlHoldDelayMin.Value, bot.CtrlHoldDelayMax.Value, ct)
                .ConfigureAwait(true);
            Input.Click(MouseButtons.Left);
            Input.KeyUp(Keys.LControlKey);

            Log("ok", "Bot Ctrl+Clicked matched shop item.");
            return true;
        }
        catch (OperationCanceledException)
        {
            Input.KeyUp(Keys.LControlKey);
            throw;
        }
        catch (Exception ex)
        {
            Input.KeyUp(Keys.LControlKey);
            Log("error", $"Bot Ctrl+Click failed: {Truncate(ex.Message)}");
            return false;
        }
    }

    private async Task MoveMouseHumanAsync(Vector2 target, CancellationToken ct)
    {
        var bot = Settings.Bot;
        var start = Input.ForceMousePosition;
        var steps = Math.Max(1, bot.MouseMoveSteps.Value);
        var duration = RandomBetween(bot.MouseMoveDurationMin.Value, bot.MouseMoveDurationMax.Value);
        var stepMs = Math.Max(1, duration / steps);

        for (var i = 1; i <= steps; i++)
        {
            ct.ThrowIfCancellationRequested();
            var t = i / (float)steps;
            // Ease-in-out for less linear motion.
            var eased = t < 0.5f ? 2f * t * t : 1f - MathF.Pow(-2f * t + 2f, 2f) / 2f;
            var pos = Vector2.Lerp(start, target, eased);
            // Small path wobble that fades near the end.
            if (i < steps && bot.ClickJitterPx.Value > 0)
            {
                var wobble = (1f - t) * Math.Min(3, bot.ClickJitterPx.Value);
                pos += new Vector2(
                    (float)(_rng.NextDouble() * 2 - 1) * wobble,
                    (float)(_rng.NextDouble() * 2 - 1) * wobble);
            }

            Input.SetCursorPos(pos);
            await Task.Delay(stepMs, ct).ConfigureAwait(true);
        }

        Input.SetCursorPos(target);
    }

    private async Task HumanDelayAsync(int minMs, int maxMs, CancellationToken ct)
    {
        var ms = RandomBetween(minMs, maxMs);
        if (ms <= 0)
            return;
        await Task.Delay(ms, ct).ConfigureAwait(true);
    }

    private int RandomBetween(int min, int max)
    {
        if (max < min)
            (min, max) = (max, min);
        return min >= max ? min : _rng.Next(min, max + 1);
    }
}
