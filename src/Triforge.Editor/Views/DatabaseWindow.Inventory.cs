using Avalonia.Controls;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class DatabaseWindow
{
    internal bool CanPlaceInventoryChest { get; set; }
    internal int InventoryChestReward { get; private set; }

    private IEnumerable<int> InventoryItemReferences() => _book == null ? [] : _book.Events
        .SelectMany(e => e.Pages).SelectMany(p => p.Commands)
        .Concat(_book.Common.SelectMany(e => e.Commands))
        .Where(c => c.Op == "ownitem").Select(c => c.Arg(0, 1));

    private bool NewOwnItem(GameSprites.OwnItem source = null)
    {
        var occupied = _sprites.More.OwnItems.Select(i => i.Id).Concat(InventoryItemReferences()).ToHashSet();
        int high = _sprites.More.OwnItems.Select(i => i.Id).DefaultIfEmpty(0).Max();
        int first = high is >= 0 and < 999 ? high + 1 : 1;
        int id = Enumerable.Range(first, 1000 - first).Concat(Enumerable.Range(1, first - 1))
            .FirstOrDefault(i => !occupied.Contains(i));
        if (id == 0)
        {
            _ = Dialogs.Ask(this, "Inventory items", "All available item numbers are in use by items or events.", "OK");
            return false;
        }
        string name = source?.Name?.Trim();
        if (string.IsNullOrEmpty(name)) name = "New item";
        else name = name[..Math.Min(name.Length, 11)] + " copy";
        _sprites.More.OwnItems.Add(new GameSprites.OwnItem
        {
            Id = id, Name = name, Icon = source?.Icon, Does = source?.Does ?? "",
            Common = source?.Common ?? 0, Magic = source?.Magic ?? 0,
        });
        _ownItem = _sprites.More.OwnItems.Count - 1;
        _sprites.NameOwnItems();
        Checkpoint();
        return true;
    }

    private Button NewInventoryItemButton()
    {
        var button = new Button { Name = "NewInventoryItem", Content = "+ New inventory item", Classes = { "gold" } };
        button.Click += (_, _) => { if (NewOwnItem()) ShowItems(); };
        return button;
    }

    private Button PlaceInventoryChestButton(GameSprites.OwnItem item)
    {
        var button = new Button { Name = "PlaceInventoryChest", Content = "Place in a chest", IsEnabled = CanPlaceInventoryChest, Classes = { "gold" } };
        ToolTip.SetTip(button, CanPlaceInventoryChest
            ? "Apply the Database edits, then choose a tile on the current map."
            : "Open an editable map to place a chest.");
        button.Click += (_, _) =>
        {
            InventoryChestReward = item.Id;
            Accept();
        };
        return button;
    }

    internal void TestSelectOwnItem(int id)
    {
        _ownItem = _sprites.More.OwnItems.FindIndex(item => item.Id == id);
        ShowCategory("Items");
    }
}
