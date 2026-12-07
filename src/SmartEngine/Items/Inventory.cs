namespace SmartEngine.Items;

/// <summary>
/// Everything the player has: the <see cref="Hand"/>'s slots along the bottom of the screen and,
/// besides, a pack of <see cref="PackSlots"/> more places for what is not wanted in hand just now.
/// A place holds one item - a tool, or a stack of some stuff (<see cref="IStack"/>). The places are
/// numbered through: the hand's first, then the pack's.
/// </summary>
public sealed class Inventory(Hand hand)
{
    /// <summary>How many places the pack has.</summary>
    public const int PackSlots = 24;

    private readonly IItem?[] _pack = new IItem?[PackSlots];

    /// <summary>The hand whose slots are the first places.</summary>
    public Hand Hand => hand;

    /// <summary>How many places there are in all.</summary>
    public int Slots => Hand.Slots + PackSlots;

    /// <summary>Goes up whenever what is carried, or where, changes.</summary>
    public int Version { get; private set; }

    /// <summary>What is in a place, or null.</summary>
    public IItem? this[int slot] => slot < Hand.Slots ? hand.ItemIn(slot) : _pack[slot - Hand.Slots];

    /// <summary>Puts an item into a place (or empties the place with null).</summary>
    public void Put(int slot, IItem? item)
    {
        if (slot < Hand.Slots)
        {
            hand.Put(slot, item);
        }
        else
        {
            _pack[slot - Hand.Slots] = item;
        }

        Version++;
    }

    /// <summary>The first empty place - of the pack, or failing that of the hand - or -1.</summary>
    public int FirstFree()
    {
        for (int slot = Hand.Slots; slot < Slots; slot++)
        {
            if (this[slot] is null)
            {
                return slot;
            }
        }

        for (int slot = 0; slot < Hand.Slots; slot++)
        {
            if (this[slot] is null)
            {
                return slot;
            }
        }

        return -1;
    }

    /// <summary>How much of a kind of stuff is carried, over all its stacks.</summary>
    public float Count(string kind)
    {
        float amount = 0f;
        for (int slot = 0; slot < Slots; slot++)
        {
            if (this[slot] is IStack stack && stack.Kind == kind)
            {
                amount += stack.Amount;
            }
        }

        return amount;
    }

    /// <summary>
    /// Takes in a stack of stuff: onto the stacks of its kind that have room, and what is left
    /// over into empty places, as many as it needs.
    /// </summary>
    /// <returns>How much did not fit: nothing, unless every place is taken.</returns>
    public float Give(IStack stack)
    {
        float left = stack.Amount;
        for (int slot = 0; slot < Slots && left > 0f; slot++)
        {
            if (this[slot] is IStack has && has.Kind == stack.Kind && has.Amount < has.Most)
            {
                float goes = MathF.Min(left, has.Most - has.Amount);
                has.Amount += goes;
                left -= goes;
            }
        }

        while (left > 0f && FirstFree() is >= 0 and int free)
        {
            IStack fresh = stack.Empty();
            fresh.Amount = MathF.Min(left, fresh.Most);
            left -= fresh.Amount;
            Put(free, fresh);
        }

        stack.Amount = left;
        Version++;
        return left;
    }

    /// <summary>Takes so much of a kind of stuff out of what is carried, from the last stack of it first.</summary>
    /// <returns>How much there was to take: less than asked if there is not that much.</returns>
    public float Take(string kind, float amount)
    {
        float got = 0f;
        for (int slot = Slots - 1; slot >= 0 && got < amount; slot--)
        {
            if (this[slot] is IStack stack && stack.Kind == kind)
            {
                float goes = MathF.Min(amount - got, stack.Amount);
                stack.Amount -= goes;
                got += goes;
            }
        }

        Tidy();
        Version++;
        return got;
    }

    /// <summary>Empties the places whose stack has run out.</summary>
    public void Tidy()
    {
        for (int slot = 0; slot < Slots; slot++)
        {
            if (this[slot] is IStack { Amount: <= 1e-4f })
            {
                Put(slot, null);
            }
        }
    }
}
