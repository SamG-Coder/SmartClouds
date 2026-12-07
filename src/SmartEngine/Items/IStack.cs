namespace SmartEngine.Items;

/// <summary>
/// So much of some stuff, carried as one item: earth by the litre, say. Stuff of one kind runs
/// together - what is picked up goes onto a stack of its kind that has room before it takes a
/// place of its own (<see cref="Inventory"/>) - and a stack that has run out is gone.
/// </summary>
public interface IStack : IItem
{
    /// <summary>What the stuff is: stacks of the same kind are the same stuff, and can be put together.</summary>
    string Kind { get; }

    /// <summary>How much there is.</summary>
    float Amount { get; set; }

    /// <summary>How much one place can hold.</summary>
    float Most { get; }

    /// <summary>The amount as it is shown on the stack's place: "37 L", say.</summary>
    string AmountText { get; }

    /// <summary>Another stack of the same stuff, holding nothing yet.</summary>
    IStack Empty();
}
