using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ExileCore2.Shared.Attributes;
using ExileCore2.Shared.Interfaces;
using ExileCore2.Shared.Nodes;

namespace AutoHustler;

public class AutoHustlerSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(false);

    [Menu("Use Exiled Exchange 2 proxy", "Route trade API calls through EE2's local /proxy (uses its Electron session cookies). Keep EE2 open and logged in.")]
    public ToggleNode UseEe2Proxy { get; set; } = new(true);

    [Menu("EE2 proxy port (0 = auto)", "Leave 0 to auto-detect. Set manually if auto-detect fails.")]
    public RangeNode<int> Ee2ProxyPort { get; set; } = new(0, 0, 65535);

    [Menu("Search JSON (optional)", "Only needed if URL recovery fails.")]
    public TextNode SearchJson { get; set; } = new("");

    [Menu("Session Cookie (fallback)", "Used for direct mode / travel Origin retry. Never logged.")]
    public TextNode SessionCookie { get; set; } = new("");

    [Menu("Fetch count", "How many results to fetch (max 10). Reused for Travel to hideout (next).")]
    public RangeNode<int> FetchCount { get; set; } = new(10, 1, 10);

    [Menu("Start index", "First listing to travel to after a fresh fetch")]
    public RangeNode<int> ListingIndex { get; set; } = new(0, 0, 9);

    [Menu("Fetch + Travel to hideout", "Search/fetch then travel to the start-index listing hideout")]
    public HotkeyNodeV2 RunSearchHotkey { get; set; } = new(Keys.None);

    [Menu("Travel to hideout (next)", "Travel to the next pending listing hideout without re-fetching")]
    public HotkeyNodeV2 WhisperNextHotkey { get; set; } = new(Keys.None);

    [Menu("Auto Ctrl+Click on unique match", "Once per matched item when shop/trade is open")]
    public ToggleNode EnableCtrlClick { get; set; } = new(false);

    [Menu("Ctrl+Click hotkey", "Manual Ctrl+Click of the unique match")]
    public HotkeyNodeV2 CtrlClickHotkey { get; set; } = new(Keys.None);

    [Menu("Highlight Color")]
    public ColorNode HighlightColor { get; set; } = new(Color.Lime);

    [Menu("Highlight Thickness")]
    public RangeNode<int> HighlightThickness { get; set; } = new(3, 1, 10);

    [Menu("Status Panel X")]
    public RangeNode<int> StatusPanelX { get; set; } = new(20, 0, 4000);

    [Menu("Status Panel Y")]
    public RangeNode<int> StatusPanelY { get; set; } = new(200, 0, 4000);

    // Drawn only on the Bot tab (custom ImGui) — keep out of Settings.
    [IgnoreMenu]
    public BotSettings Bot { get; set; } = new();

    // Active URL + named presets — managed on Trades / Control tabs.
    [IgnoreMenu]
    public TextNode TradeUrl { get; set; } = new("");

    [IgnoreMenu]
    public List<TradePreset> Trades { get; set; } = [];

    [IgnoreMenu]
    public int SelectedTradeIndex { get; set; } = -1;
}
