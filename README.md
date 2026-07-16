# AutoHustler

ExileApi2 plugin for Path of Exile 2 trade searches: fetch listings, **Travel to hideout**, highlight the matching item in their hideout shop, and optionally Ctrl+Click to buy. A **Bot** tab can automate multiple buys with human-like delays.

It does **not** accept player-to-player trade windows.

## Requirements

1. **ExileApi2** — plugin loads under `Plugins/Source/AutoHustler` (or your compiled plugins folder).
2. **Exiled Exchange 2 (EE2) must be running** — and logged in to pathofexile.com in EE2’s built-in browser.
   - AutoHustler talks to the trade API through EE2’s local proxy (`http://127.0.0.1:{port}/proxy/...`), which injects your session cookies.
   - If EE2 is closed, search / fetch / Travel to hideout will fail (unless you switch to the cookie fallback in Settings).
3. **In-game** for hideout travel and shop matching — hideout tokens expire quickly (~5 minutes).

### Optional fallback auth

If you cannot use EE2’s proxy, disable **Use Exiled Exchange 2 proxy** and paste a **Session Cookie** in Settings. Prefer the EE2 proxy when possible; never share or log cookies.

## Build

```bash
# Windows PowerShell
$env:ExileCore2Package = "C:/Games/ExileApi2"
dotnet build AutoHustler.csproj
```

## Quick start

1. Start **Exiled Exchange 2** and log in.
2. Start PoE2 + ExileApi2; enable **AutoHustler**.
3. Open the plugin UI → **Trades** tab → add named trade search URLs.
4. **Control** tab → pick a trade from the dropdown → **Detect EE2** (optional) → **Fetch + Travel to hideout**.
5. Arrive at the seller’s hideout; the matching shop item should highlight.
6. Optional: enable auto Ctrl+Click, or use the **Bot** tab to buy N items with randomized timings.

## Tabs

| Tab | Purpose |
|-----|---------|
| **Control** | Select active trade, fetch / Travel to hideout, status |
| **Trades** | Save / edit / delete named trade URLs |
| **Listings** | Cached fetch results; Travel to hideout on a specific row |
| **Bot** | Automate up to N buys (delays, mouse path, stop policies) |
| **Log** | Colored plugin log |
| **Settings** | Proxy, hotkeys, highlight, fetch count (Bot options stay on **Bot**) |

## How matching works

After you arrive at a hideout shop (`PurchaseWindowHideout` preferred), AutoHustler looks for a **unique** match using:

1. Stash cell (`stash.x` / `stash.y`) when available  
2. Listed price vs `PublicPrice` when available  
3. Base type / name / item level  

If zero or two+ items match → no highlight and no click (fail-safe).

## Bot notes

- Works from a **cached fetch** (≤10 listings); does **not** re-fetch every Travel to hideout.
- Refetches when the list is exhausted and/or when the cache is older than **Refetch after minutes** (default 4), with a minimum gap between refetches.
- Shop Ctrl+Click only — **no** final trade accept automation.

## Troubleshooting

| Symptom | Check |
|---------|--------|
| Fetch / Travel to hideout fails | Is **Exiled Exchange 2** open and logged in? Try **Detect EE2**. |
| Wrong / no proxy port | Set **EE2 proxy port** manually (0 = auto-detect). |
| Travel 403 / token errors | Be in-game; tokens expire; fetch again for fresh listings. |
| No highlight | Shop closed, item sold, or ambiguous match — see Match status on Control. |
