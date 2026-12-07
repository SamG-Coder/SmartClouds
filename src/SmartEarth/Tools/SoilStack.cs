using System.Numerics;
using SmartEarth.Ground;
using SmartEngine.Items;
using SmartEngine.Scene;
using SmartEngine.Ui;

namespace SmartEarth.Tools;

/// <summary>
/// Earth that is carried: so many litres of one kind, as it came out of the ground. In hand it
/// is tipped out where the player looks, a spadeful at a time, and lies there as a heap.
/// </summary>
public sealed class SoilStack(Soil soil, float litres, Groundwork work) : IStack
{
    /// <summary>Litres one place holds: a good barrowful.</summary>
    public const float MostLitres = 120f;

    /// <summary>Litres tipped out at a time.</summary>
    public const float Spadeful = 4f;

    private Repeating _tip;

    public Soil Soil => soil;

    public string Name => NameOf(soil);

    public string Kind => NameOf(soil);

    public float Amount { get; set; } = litres;

    public float Most => MostLitres;

    public string AmountText => Amount >= 9.95f ? $"{Amount:0} L" : $"{Amount:0.#} L";

    public IStack Empty() => new SoilStack(soil, 0f, work);

    /// <summary>What a kind of earth is called.</summary>
    public static string NameOf(Soil soil) => soil == Soil.Gravel ? "Gravel" : "Topsoil";

    public bool InHand(UiContext ui, Camera camera, in HandInput input)
    {
        Vector3? at = work.LookedAt(camera);
        if (_tip.Fires(input.Use, first: 0.30, then: 0.16) && at is { } spot && Amount > 0f)
        {
            Amount -= work.Tip(new Vector2(spot.X, spot.Z), soil, MathF.Min(Spadeful, Amount));
        }

        work.Show(ui, camera, at, 0.22f, ui.Format($"{Name}  -  {AmountText} in hand       {work.Keys.Use}: tip it out, hold for more"));
        return false;
    }

    public void PutAway() => _tip.Forget();

    public void DrawIcon(UiDrawList draw, UiRect within, UiColour ink)
    {
        // A heap of it, in its own colour.
        UiColour earth = soil == Soil.Gravel ? UiColour.Rgb(176, 142, 98) : UiColour.Rgb(112, 86, 62);
        float w = within.Width, h = within.Height;
        draw.Box(new UiRect(within.X + 0.04f * w, within.Y + 0.62f * h, 0.92f * w, 0.30f * h), earth, 0.15f * h);
        draw.Box(new UiRect(within.X + 0.18f * w, within.Y + 0.40f * h, 0.64f * w, 0.36f * h), earth, 0.18f * h);
        draw.Box(new UiRect(within.X + 0.34f * w, within.Y + 0.22f * h, 0.32f * w, 0.30f * h), earth, 0.15f * h);
    }
}
