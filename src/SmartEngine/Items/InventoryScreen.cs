using System.Numerics;
using SmartEngine.Ui;
using SmartEngine.Ui.Widgets;

namespace SmartEngine.Items;

/// <summary>
/// The inventory on the screen: the pack's places laid out above the hand's slots, to move things
/// about with the pointer. A click on a place picks up what is in it; the next click puts it down -
/// into an empty place, onto a stack of its own kind (as much as fits), or in exchange for what
/// was there. Picking up with the "half" key held takes half a stack.
/// </summary>
public sealed class InventoryScreen(Inventory inventory)
{
    private const int Columns = Hand.Slots;
    private const float Title = 30f, Hints = 24f;

    private IItem? _carried;      // what has been picked up and not yet put down
    private int _carriedFrom;     // the place it came from: where it goes back to if the screen is closed on it

    /// <summary>True while the screen is up.</summary>
    public bool IsOpen { get; private set; }

    public void Open() => IsOpen = true;

    /// <summary>Takes the screen down; whatever was being carried goes back where it came from, or to the first free place.</summary>
    public void Close()
    {
        IsOpen = false;
        if (_carried is null)
        {
            return;
        }

        if (_carried is IStack stack)
        {
            inventory.Give(stack);
        }
        else
        {
            int back = inventory[_carriedFrom] is null ? _carriedFrom : inventory.FirstFree();
            if (back >= 0)
            {
                inventory.Put(back, _carried);
            }
        }

        _carried = null;
    }

    /// <summary>One frame of the screen, if it is up. Call between the interface's Begin and End, after the hand's.</summary>
    /// <param name="half">The key that takes half a stack is held.</param>
    public void Frame(UiContext ui, bool half)
    {
        if (!IsOpen)
        {
            return;
        }

        UiTheme theme = ui.Theme;
        const float Slot = Hand.SlotSize, Gap = Hand.SlotGap;
        int rows = Inventory.PackSlots / Columns;
        float width = Columns * Slot + (Columns - 1) * Gap;
        float height = rows * Slot + (rows - 1) * Gap;
        UiRect first = Hand.SlotRect(ui.Size, 0);
        UiRect panel = new(first.X - 14f, first.Y - 18f - height - Title - Hints - 14f, width + 28f, height + Title + Hints + 22f);

        ui.Draw.Box(panel, theme.Panel, theme.PanelRadius, 1f, theme.PanelEdge);
        ui.Claim(panel);
        ui.Draw.Text(new Vector2(panel.X + 14f, panel.Y + 9f), "PACK", theme.TextSize * 1.1f, theme.Accent);
        ui.TextIn(
            new UiRect(panel.X, panel.Bottom - Hints - 4f, panel.Width, Hints),
            "click picks up, click puts down   -   Shift + click takes half   -   I or Esc closes", theme.SmallTextSize, theme.DimText);

        // Every place, the hand's as well: where the pointer is, and whether it clicked there.
        for (int slot = 0; slot < inventory.Slots; slot++)
        {
            UiRect rect = slot < Hand.Slots
                ? Hand.SlotRect(ui.Size, slot)
                : new UiRect(
                    first.X + (slot - Hand.Slots) % Columns * (Slot + Gap),
                    panel.Y + Title + 6f + (slot - Hand.Slots) / Columns * (Slot + Gap), Slot, Slot);
            ui.PushScope(slot);
            UiPress press = ui.Press(ui.Id("place"), rect);
            ui.PopScope();
            if (slot >= Hand.Slots)
            {
                Hand.DrawSlot(ui, rect, inventory[slot], number: 0, inHand: false, lit: press.Hovered);
            }
            else if (press.Hovered)
            {
                ui.Draw.Box(rect, UiColour.Clear, theme.ButtonRadius, 2f, theme.Text.WithAlpha(0.6f));
            }

            if (press.Clicked)
            {
                Click(slot, half);
            }
        }

        // What is being carried goes about with the pointer.
        if (_carried is not null && ui.Input.Present)
        {
            UiRect at = new(ui.Input.Pointer.X - 0.5f * Slot, ui.Input.Pointer.Y - 0.5f * Slot, Slot, Slot);
            Hand.DrawSlot(ui, at, _carried, number: 0, inHand: true, lit: false);
        }

        inventory.Tidy();
    }

    private void Click(int slot, bool half)
    {
        IItem? there = inventory[slot];
        if (_carried is null)
        {
            if (there is null)
            {
                return;
            }

            if (half && there is IStack whole && whole.Amount > 1f)
            {
                // Half of it: the stack stays where it is with the rest.
                IStack taken = whole.Empty();
                taken.Amount = MathF.Round(0.5f * whole.Amount);
                whole.Amount -= taken.Amount;
                _carried = taken;
                inventory.Put(slot, whole);
            }
            else
            {
                _carried = there;
                inventory.Put(slot, null);
            }

            _carriedFrom = slot;
            return;
        }

        if (there is null)
        {
            inventory.Put(slot, _carried);
            _carried = null;
        }
        else if (_carried is IStack carried && there is IStack onto && carried.Kind == onto.Kind)
        {
            float goes = MathF.Min(carried.Amount, onto.Most - onto.Amount);
            onto.Amount += goes;
            carried.Amount -= goes;
            inventory.Put(slot, onto);
            if (carried.Amount <= 1e-4f)
            {
                _carried = null;
            }
        }
        else
        {
            inventory.Put(slot, _carried);
            _carried = there;
        }
    }
}
