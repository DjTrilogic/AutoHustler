using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.Elements.InventoryElements;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.PoEMemory.Models;
using ExileCore2.Shared;
using Vector2 = System.Numerics.Vector2;

namespace AutoHustler;

public sealed class InventoryItemSnapshot
{
    public NormalInventoryItem UiItem { get; init; }
    public ServerInventory.InventSlotItem SlotItem { get; init; }
    public Entity Entity { get; init; }
    public string BaseName { get; init; } = "";
    public string UniqueName { get; init; } = "";
    public string TypeLine { get; init; } = "";
    public int ItemLevel { get; init; }
    public int? PosX { get; init; }
    public int? PosY { get; init; }
    public string PublicPrice { get; init; } = "";

    public long Address =>
        UiItem?.Address ?? SlotItem?.Address ?? Entity?.Address ?? 0;

    public bool TryGetClientRect(out RectangleF rect)
    {
        if (UiItem != null)
        {
            rect = UiItem.GetClientRectCache;
            return rect.Width > 1 && rect.Height > 1;
        }

        if (SlotItem != null)
        {
            rect = SlotItem.GetClientRect();
            return rect.Width > 1 && rect.Height > 1;
        }

        rect = default;
        return false;
    }

    public Vector2 ClickCenter
    {
        get
        {
            if (TryGetClientRect(out var rect))
                return rect.Center;
            return Vector2.Zero;
        }
    }
}

public static class ItemMatcher
{
    private static readonly Regex PublicPriceRegex = new(
        @"^(?:~(?:b/o|c/o|price)\s+)?(?<amount>[\d.]+)\s+(?<currency>\S+)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static InventoryItemSnapshot Snapshot(
        Entity entity,
        BaseItemType baseItemType,
        NormalInventoryItem uiItem = null,
        ServerInventory.InventSlotItem slotItem = null,
        int? posX = null,
        int? posY = null)
    {
        var baseName = baseItemType?.BaseName ?? "";
        var uniqueName = "";
        var itemLevel = 0;
        var publicPrice = "";

        if (entity != null && entity.Address != 0)
        {
            if (entity.TryGetComponent<Mods>(out var mods))
            {
                uniqueName = Normalize(mods.UniqueName) ?? "";
                itemLevel = mods.ItemLevel;
            }

            if (entity.TryGetComponent<Base>(out var @base))
            {
                if (itemLevel == 0)
                    itemLevel = @base.CurrencyItemLevel;
                publicPrice = @base.PublicPrice ?? "";
                if (string.IsNullOrWhiteSpace(baseName) && !string.IsNullOrWhiteSpace(@base.Name))
                    baseName = @base.Name;
            }
        }

        if (posX == null && slotItem != null)
            posX = slotItem.PosX;
        if (posY == null && slotItem != null)
            posY = slotItem.PosY;

        var typeLine = string.IsNullOrWhiteSpace(uniqueName) ? baseName : uniqueName;

        return new InventoryItemSnapshot
        {
            UiItem = uiItem,
            SlotItem = slotItem,
            Entity = entity,
            BaseName = baseName,
            UniqueName = uniqueName,
            TypeLine = typeLine,
            ItemLevel = itemLevel,
            PosX = posX,
            PosY = posY,
            PublicPrice = publicPrice,
        };
    }

    public static bool Matches(SelectedListing listing, InventoryItemSnapshot item)
    {
        if (listing == null || item == null)
            return false;

        // 1) Grid cell from trade API stash.x / stash.y (strongest when present).
        if (listing.StashX is int sx && listing.StashY is int sy && item.PosX is int px && item.PosY is int py)
        {
            if (px != sx || py != sy)
                return false;
        }

        // 2) PublicPrice on Base vs listing price (when both available).
        if (listing.HasPrice && !string.IsNullOrWhiteSpace(item.PublicPrice))
        {
            if (!PricesEqual(listing, item.PublicPrice))
                return false;
        }

        // 3) Identity checks.
        if (listing.Ilvl is int expectedIlvl && expectedIlvl > 0 && item.ItemLevel > 0 && expectedIlvl != item.ItemLevel)
            return false;

        if (!string.IsNullOrWhiteSpace(listing.BaseType))
        {
            if (!NamesEqual(listing.BaseType, item.BaseName))
                return false;
        }

        if (!string.IsNullOrWhiteSpace(listing.Name))
        {
            if (NamesEqual(listing.Name, item.UniqueName) || NamesEqual(listing.Name, item.TypeLine))
                return true;
            return false;
        }

        if (!string.IsNullOrWhiteSpace(listing.TypeLine))
        {
            return NamesEqual(listing.TypeLine, item.TypeLine)
                   || NamesEqual(listing.TypeLine, item.BaseName)
                   || NamesEqual(listing.TypeLine, item.UniqueName);
        }

        return !string.IsNullOrWhiteSpace(listing.BaseType)
               || (listing.StashX != null && item.PosX != null);
    }

    public static List<InventoryItemSnapshot> FindMatches(
        SelectedListing listing,
        IEnumerable<InventoryItemSnapshot> items)
    {
        var matches = new List<InventoryItemSnapshot>();
        if (listing == null || items == null)
            return matches;

        foreach (var item in items)
        {
            if (Matches(listing, item))
                matches.Add(item);
        }

        return matches;
    }

    public static bool PricesEqual(SelectedListing listing, string publicPrice)
    {
        if (!TryParsePublicPrice(publicPrice, out var amount, out var currency))
            return false;

        if (listing.PriceAmount is not double expectedAmount)
            return false;

        if (Math.Abs(expectedAmount - amount) > 0.0001)
            return false;

        return NamesEqual(listing.PriceCurrency, currency);
    }

    public static bool TryParsePublicPrice(string publicPrice, out double amount, out string currency)
    {
        amount = 0;
        currency = "";
        if (string.IsNullOrWhiteSpace(publicPrice))
            return false;

        var m = PublicPriceRegex.Match(publicPrice.Trim());
        if (!m.Success)
            return false;

        if (!double.TryParse(m.Groups["amount"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out amount))
            return false;

        currency = m.Groups["currency"].Value;
        return true;
    }

    private static bool NamesEqual(string a, string b)
    {
        a = Normalize(a);
        b = Normalize(b);
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
            return false;
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string s)
    {
        if (string.IsNullOrEmpty(s))
            return s;
        return s.Replace('\u2019', '\'')
            .Replace('\u2018', '\'')
            .Replace('\u02BC', '\'')
            .Trim();
    }
}
