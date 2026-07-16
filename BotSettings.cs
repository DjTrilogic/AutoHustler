using System.Windows.Forms;
using ExileCore2.Shared.Attributes;
using ExileCore2.Shared.Nodes;

namespace AutoHustler;

// Drawn only on the Bot tab — not via base Settings menu.
public class BotSettings
{
    [Menu("Target buys", "Stop after this many successful shop Ctrl+Clicks")]
    public RangeNode<int> TargetBuys { get; set; } = new(3, 1, 50);

    [Menu("Fetch before start", "Search/fetch once when the bot starts (or if the cache is empty)")]
    public ToggleNode FetchBeforeStart { get; set; } = new(true);

    [Menu("Refetch when list exhausted", "If pending listings run out before target buys, fetch again")]
    public ToggleNode RefetchWhenExhausted { get; set; } = new(true);

    [Menu("Refetch after minutes", "If the cached fetch is older than this, refresh before the next travel (0 = never by age). Hideout tokens go stale ~5 min.")]
    public RangeNode<int> RefetchAfterMinutes { get; set; } = new(4, 0, 30);

    [Menu("Min seconds between refetches", "Hard floor so age/exhaust refetch cannot spam the trade API")]
    public RangeNode<int> MinSecondsBetweenRefetches { get; set; } = new(30, 5, 600);

    [Menu("Stop on travel fail", "Stop the bot if Travel to hideout fails")]
    public ToggleNode StopOnWhisperFail { get; set; } = new(true);

    [Menu("Stop on ambiguous match")]
    public ToggleNode StopOnAmbiguous { get; set; } = new(true);

    [Menu("Skip on shop/match miss", "If shop never opens or item not found, skip listing instead of stopping")]
    public ToggleNode SkipOnMiss { get; set; } = new(true);

    [Menu("Max consecutive misses", "Stop bot after this many skipped misses in a row")]
    public RangeNode<int> MaxConsecutiveMisses { get; set; } = new(3, 1, 20);

    [Menu("Start / Stop hotkey")]
    public HotkeyNodeV2 ToggleHotkey { get; set; } = new(Keys.None);

    // --- Timing (ms), each action uses random between Min and Max ---

    [Menu("Pre-travel delay min (ms)", "Human pause before Travel to hideout")]
    public RangeNode<int> PreWhisperDelayMin { get; set; } = new(400, 0, 10000);

    [Menu("Pre-travel delay max (ms)")]
    public RangeNode<int> PreWhisperDelayMax { get; set; } = new(1200, 0, 15000);

    [Menu("Post-travel settle min (ms)", "Wait after travel invite before looking for shop")]
    public RangeNode<int> PostWhisperDelayMin { get; set; } = new(1500, 0, 20000);

    [Menu("Post-travel settle max (ms)")]
    public RangeNode<int> PostWhisperDelayMax { get; set; } = new(2800, 0, 30000);

    [Menu("Shop open timeout (ms)", "Give up waiting for PurchaseWindow")]
    public RangeNode<int> ShopOpenTimeoutMs { get; set; } = new(15000, 2000, 60000);

    [Menu("Shop poll interval min (ms)")]
    public RangeNode<int> ShopPollMin { get; set; } = new(120, 50, 2000);

    [Menu("Shop poll interval max (ms)")]
    public RangeNode<int> ShopPollMax { get; set; } = new(280, 50, 3000);

    [Menu("Match stable time (ms)", "Unique match must persist this long before acting")]
    public RangeNode<int> MatchStableMs { get; set; } = new(350, 0, 3000);

    [Menu("Reaction delay min (ms)", "Pause after stable match before moving mouse")]
    public RangeNode<int> ReactionDelayMin { get; set; } = new(250, 0, 5000);

    [Menu("Reaction delay max (ms)")]
    public RangeNode<int> ReactionDelayMax { get; set; } = new(700, 0, 8000);

    [Menu("Mouse move duration min (ms)")]
    public RangeNode<int> MouseMoveDurationMin { get; set; } = new(180, 0, 2000);

    [Menu("Mouse move duration max (ms)")]
    public RangeNode<int> MouseMoveDurationMax { get; set; } = new(420, 0, 3000);

    [Menu("Mouse move steps", "Higher = smoother path")]
    public RangeNode<int> MouseMoveSteps { get; set; } = new(12, 1, 40);

    [Menu("Click position jitter (px)", "Random offset from item center")]
    public RangeNode<int> ClickJitterPx { get; set; } = new(6, 0, 40);

    [Menu("Pre-click delay min (ms)", "Hover pause after mouse arrives")]
    public RangeNode<int> PreClickDelayMin { get; set; } = new(80, 0, 2000);

    [Menu("Pre-click delay max (ms)")]
    public RangeNode<int> PreClickDelayMax { get; set; } = new(220, 0, 3000);

    [Menu("Ctrl hold before click min (ms)")]
    public RangeNode<int> CtrlHoldDelayMin { get; set; } = new(40, 0, 500);

    [Menu("Ctrl hold before click max (ms)")]
    public RangeNode<int> CtrlHoldDelayMax { get; set; } = new(120, 0, 800);

    [Menu("Post-click delay min (ms)")]
    public RangeNode<int> PostClickDelayMin { get; set; } = new(500, 0, 10000);

    [Menu("Post-click delay max (ms)")]
    public RangeNode<int> PostClickDelayMax { get; set; } = new(1100, 0, 15000);

    [Menu("Between items delay min (ms)", "Pause before starting next listing")]
    public RangeNode<int> BetweenItemsDelayMin { get; set; } = new(800, 0, 20000);

    [Menu("Between items delay max (ms)")]
    public RangeNode<int> BetweenItemsDelayMax { get; set; } = new(1800, 0, 30000);

    [Menu("Occasional long pause chance (%)", "Random extra think-time between items")]
    public RangeNode<int> LongPauseChancePercent { get; set; } = new(15, 0, 100);

    [Menu("Long pause min (ms)")]
    public RangeNode<int> LongPauseMin { get; set; } = new(2000, 0, 30000);

    [Menu("Long pause max (ms)")]
    public RangeNode<int> LongPauseMax { get; set; } = new(5000, 0, 60000);
}
