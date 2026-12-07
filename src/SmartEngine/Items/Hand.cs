using System.Numerics;
using SmartEngine.Scene;
using SmartEngine.Ui;
using SmartEngine.Ui.Widgets;

namespace SmartEngine.Items;

/// <summary>
/// What the player carries: <see cref="Slots"/> numbered places along the bottom of the screen,
/// each holding an item or nothing, and at most one of them in hand. Taking another in hand puts
/// the first away. The hand draws its slots and passes each frame on to the item in hand; what an
/// item is and does is the item's own business (<see cref="IItem"/>).
/// </summary>
public sealed class Hand
{
    /// <summary>How many slots there are: one to each of the keys 1 to 8.</summary>
    public const int Slots = 8;

    private readonly IItem?[] _items = new IItem?[Slots];

    /// <summary>Which slot is in hand, from 0; -1 while the hand is empty.</summary>
    public int Selected { get; private set; } = -1;

    /// <summary>The item in hand, or null: the hand is empty, or the slot it is on is.</summary>
    public IItem? Item => Selected >= 0 ? _items[Selected] : null;

    /// <summary>The item in a slot, or null.</summary>
    public IItem? ItemIn(int slot) => _items[slot];

    /// <summary>Puts an item into a slot (or empties it with null).</summary>
    public void Put(int slot, IItem? item)
    {
        if (slot == Selected)
        {
            _items[slot]?.PutAway();
        }

        _items[slot] = item;
    }

    /// <summary>Takes a slot in hand, or with -1 nothing. A number that is neither is ignored.</summary>
    public void Select(int slot)
    {
        if (slot >= -1 && slot < Slots && slot != Selected)
        {
            Item?.PutAway();
            Selected = slot;
        }
    }

    /// <summary>What a slot's number key does: takes the slot in hand, or, if it is in hand already, puts it away.</summary>
    public void Toggle(int slot) => Select(slot == Selected ? -1 : slot);

    /// <summary>Takes the slot so many along in hand, round and round: what a mouse wheel does.</summary>
    public void Step(int by)
    {
        if (by != 0)
        {
            int from = Selected >= 0 ? Selected : by > 0 ? -1 : 0;
            Select(((from + by) % Slots + Slots) % Slots);
        }
    }

    /// <summary>The first slot that holds a given item, or -1.</summary>
    public int SlotOf(IItem item) => Array.IndexOf(_items, item);

    /// <summary>
    /// One frame: lets the item in hand do its work and draws the slots. Call between the
    /// interface's Begin and End.
    /// </summary>
    /// <returns>True if the item in hand is using the mouse itself this frame.</returns>
    public bool Frame(UiContext ui, Camera camera, in HandInput input)
    {
        bool holdsMouse = Item?.InHand(ui, camera, in input) ?? false;
        DrawSlots(ui);
        return holdsMouse;
    }

    private void DrawSlots(UiContext ui)
    {
        const float Slot = 58f, Gap = 6f, FromBottom = 18f, Label = 15f;
        UiTheme theme = ui.Theme;
        float width = Slots * Slot + (Slots - 1) * Gap;
        float left = MathF.Round(0.5f * (ui.Size.X - width));
        float top = ui.Size.Y - FromBottom - Slot;

        for (int i = 0; i < Slots; i++)
        {
            bool inHand = i == Selected;
            UiRect slot = new(left + i * (Slot + Gap), top, Slot, Slot);
            ui.Draw.Box(slot, theme.Panel, theme.ButtonRadius, inHand ? 2f : 1f, inHand ? theme.Accent : theme.PanelEdge);
            ui.Draw.Text(new Vector2(slot.X + 6f, slot.Y + 3f), ui.Format($"{i + 1}"), theme.SmallTextSize, inHand ? theme.Accent : theme.DimText);
            if (_items[i] is { } item)
            {
                UiColour ink = inHand ? theme.Text : theme.DimText;
                item.DrawIcon(ui.Draw, new UiRect(slot.X + 15f, slot.Y + 8f, Slot - 30f, Slot - 30f), ink);
                ui.TextIn(new UiRect(slot.X, slot.Y + Slot - Label - 4f, Slot, Label), item.Name, theme.SmallTextSize - 1f, ink);
            }
        }
    }
}
