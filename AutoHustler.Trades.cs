using System;
using System.Linq;
using ImGuiNET;
using Vector2 = System.Numerics.Vector2;
using Vector4 = System.Numerics.Vector4;

namespace AutoHustler;

public partial class AutoHustler
{
    private string _newTradeName = "";
    private string _newTradeUrl = "";

    private void EnsureTradePresetsMigrated()
    {
        Settings.Trades ??= [];

        if (Settings.Trades.Count == 0)
        {
            var legacy = Settings.TradeUrl.Value?.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(legacy))
            {
                Settings.Trades.Add(new TradePreset { Name = "Default", Url = legacy });
                Settings.SelectedTradeIndex = 0;
            }

            return;
        }

        if (Settings.SelectedTradeIndex < 0 || Settings.SelectedTradeIndex >= Settings.Trades.Count)
            Settings.SelectedTradeIndex = 0;

        SyncActiveTradeFromSelection();
    }

    private TradePreset SelectedTrade =>
        Settings.SelectedTradeIndex >= 0 && Settings.SelectedTradeIndex < Settings.Trades.Count
            ? Settings.Trades[Settings.SelectedTradeIndex]
            : null;

    private void SyncActiveTradeFromSelection()
    {
        var trade = SelectedTrade;
        if (trade == null)
            return;

        Settings.TradeUrl.Value = trade.Url ?? "";
    }

    private void SelectTrade(int index)
    {
        if (index < 0 || index >= Settings.Trades.Count)
            return;

        Settings.SelectedTradeIndex = index;
        SyncActiveTradeFromSelection();
        Log("info", $"Selected trade '{Settings.Trades[index].Name}'.");
    }

    private void DrawTradeSelector(string idSuffix)
    {
        EnsureTradePresetsMigrated();

        if (Settings.Trades.Count == 0)
        {
            ImGui.TextDisabled("No saved trades — add some in the Trades tab.");
            var url = Settings.TradeUrl.Value ?? "";
            if (ImGui.InputText($"Trade URL##ah_url_{idSuffix}", ref url, 1024))
                Settings.TradeUrl.Value = url;
            return;
        }

        var labels = Settings.Trades
            .Select((t, i) => string.IsNullOrWhiteSpace(t.Name) ? $"Trade {i + 1}" : t.Name)
            .ToArray();
        var current = Math.Clamp(Settings.SelectedTradeIndex, 0, labels.Length - 1);
        if (ImGui.Combo($"Trade##ah_sel_{idSuffix}", ref current, labels, labels.Length))
            SelectTrade(current);

        var selected = SelectedTrade;
        if (selected != null)
        {
            ImGui.TextDisabled(Truncate(selected.Url ?? "", 90));
            var url = selected.Url ?? "";
            if (ImGui.InputText($"URL##ah_edit_{idSuffix}", ref url, 1024))
            {
                selected.Url = url;
                Settings.TradeUrl.Value = url;
            }
        }
    }

    private void DrawTradesTab()
    {
        EnsureTradePresetsMigrated();

        ImGui.TextWrapped(
            "Save named trade search URLs here. Control and Bot use the selected trade " +
            "from the dropdown (active URL is kept in sync).");

        ImGui.Separator();
        DrawTradeSelector("trades");

        ImGui.Separator();
        ImGui.Text("Add trade");
        ImGui.InputText("Name##ah_new_name", ref _newTradeName, 128);
        ImGui.InputText("URL##ah_new_url", ref _newTradeUrl, 1024);
        if (ImGui.Button("Add##ah_add_trade"))
        {
            var name = (_newTradeName ?? "").Trim();
            var url = (_newTradeUrl ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
            {
                Log("warn", "Name and URL are required to add a trade.");
            }
            else
            {
                Settings.Trades.Add(new TradePreset { Name = name, Url = url });
                SelectTrade(Settings.Trades.Count - 1);
                _newTradeName = "";
                _newTradeUrl = "";
                Log("ok", $"Added trade '{name}'.");
            }
        }

        ImGui.Separator();
        if (Settings.Trades.Count == 0)
        {
            ImGui.TextDisabled("No trades yet.");
            return;
        }

        if (ImGui.BeginTable("##ah_trades", 4,
                ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable,
                new Vector2(-1, 280)))
        {
            ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 28);
            ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthFixed, 140);
            ImGui.TableSetupColumn("URL");
            ImGui.TableSetupColumn("Actions", ImGuiTableColumnFlags.WidthFixed, 120);
            ImGui.TableHeadersRow();

            for (var i = 0; i < Settings.Trades.Count; i++)
            {
                var trade = Settings.Trades[i];
                var isSelected = i == Settings.SelectedTradeIndex;
                ImGui.TableNextRow();
                if (isSelected)
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0,
                        ImGui.ColorConvertFloat4ToU32(new Vector4(0.15f, 0.35f, 0.15f, 0.55f)));

                ImGui.TableNextColumn();
                ImGui.Text(isSelected ? $"[{i}]" : $"{i}");

                ImGui.TableNextColumn();
                var name = trade.Name ?? "";
                if (ImGui.InputText($"##ah_tname_{i}", ref name, 128))
                    trade.Name = name;

                ImGui.TableNextColumn();
                var url = trade.Url ?? "";
                if (ImGui.InputText($"##ah_turl_{i}", ref url, 1024))
                {
                    trade.Url = url;
                    if (isSelected)
                        Settings.TradeUrl.Value = url;
                }

                ImGui.TableNextColumn();
                if (ImGui.SmallButton($"Use##u{i}"))
                    SelectTrade(i);

                ImGui.SameLine();
                if (ImGui.SmallButton($"Del##d{i}"))
                {
                    var removedName = trade.Name;
                    Settings.Trades.RemoveAt(i);
                    if (Settings.Trades.Count == 0)
                    {
                        Settings.SelectedTradeIndex = -1;
                        Settings.TradeUrl.Value = "";
                    }
                    else
                    {
                        var next = Math.Clamp(Settings.SelectedTradeIndex, 0, Settings.Trades.Count - 1);
                        if (Settings.SelectedTradeIndex >= i)
                            next = Math.Max(0, Settings.SelectedTradeIndex - 1);
                        SelectTrade(next);
                    }

                    Log("info", $"Removed trade '{removedName}'.");
                    break;
                }
            }

            ImGui.EndTable();
        }
    }
}
