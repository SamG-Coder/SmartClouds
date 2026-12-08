using System.Diagnostics;
using System.Numerics;
using SmartEarth.Ground;
using SmartEngine.Items;
using SmartEngine.Scene;
using SmartEngine.Ui;
using SmartEngine.Ui.Widgets;

namespace SmartEarth.Tools;

/// <summary>
/// Working the ground by hand: what the spade, the rake and a load of earth in hand have in
/// common. Finds the spot of ground looked at, takes earth out of the ground into what the
/// player carries and tips it back out, and shows on the screen where a tool will bite.
/// </summary>
/// <param name="ground">The ground as it lies, heaps and holes and all (a <see cref="DugGround"/> over this earth).</param>
/// <param name="pack">What the player carries: where dug earth goes, and comes from.</param>
public sealed class Groundwork(Earth earth, IGround ground, Inventory pack)
{
    /// <summary>How far away the ground can be worked (m).</summary>
    public const float Reach = 3.2f;

    /// <summary>How long a refusal stays on the screen (s).</summary>
    private const double RefusalShown = 2.5;

    private string? _refusal;
    private long _refusedAt;

    public Earth Earth => earth;

    public Inventory Pack => pack;

    /// <summary>What the keys and buttons are called, for the hints on the screen.</summary>
    public HandKeys Keys { get; init; } = HandKeys.Usual;

    /// <summary>The point of the ground the camera looks at, if it is within reach.</summary>
    public Vector3? LookedAt(Camera camera)
    {
        const float Step = 0.05f;
        Vector3 from = camera.Position, along = camera.Forward;
        float before = 0f;
        for (float t = Step; t <= Reach; t += Step)
        {
            Vector3 point = from + along * t;
            if (point.Y <= ground.HeightAt(new Vector2(point.X, point.Z)))
            {
                // Somewhere in the last step the look went into the ground: halve it till the place is known.
                float into = t;
                for (int halving = 0; halving < 8; halving++)
                {
                    float middle = 0.5f * (before + into);
                    Vector3 at = from + along * middle;
                    if (at.Y <= ground.HeightAt(new Vector2(at.X, at.Z)))
                    {
                        into = middle;
                    }
                    else
                    {
                        before = middle;
                    }
                }

                return from + along * into;
            }

            before = t;
        }

        return null;
    }

    /// <summary>Takes a spadeful out of the ground at a spot and puts it with what the player carries.</summary>
    /// <returns>What came out.</returns>
    public Spoil Dig(Vector2 spot)
    {
        Spoil spoil = earth.Dig(spot);
        if (spoil.Litres < 0.05f)
        {
            Refuse("Nothing to dig here: the ground is paved or built on.");
            return default;
        }

        float left = pack.Give(new SoilStack(Soil.Topsoil, spoil.Topsoil, this)) + pack.Give(new SoilStack(Soil.Gravel, spoil.Gravel, this));
        if (left > 0.05f)
        {
            // No room for it: it stays where it was dug, as a heap.
            earth.Drop(spot, left, spoil.Gravel > spoil.Topsoil ? Soil.Gravel : Soil.Topsoil);
            Refuse("The pack is full: tip some earth out first.");
        }

        return spoil;
    }

    /// <summary>Tips so many litres of earth out at a spot.</summary>
    /// <returns>How much went down.</returns>
    public float Tip(Vector2 spot, Soil soil, float litres)
    {
        float down = earth.Drop(spot, litres, soil);
        if (down <= 0f)
        {
            Refuse("Earth cannot be tipped out here: the ground is paved or built on.");
        }

        return down;
    }

    /// <summary>
    /// Rakes the ground round a spot towards a level (Earth.Rake): earth that is cut beyond what is
    /// filled goes into the pack - or, with no room there, stays as a heap where it was raked - and
    /// earth to fill with beyond what is cut comes out of it, topsoil first.
    /// </summary>
    public void RakeTo(Vector2 spot, float radius, float strength, float level)
    {
        float topsoil = pack.Count(SoilStack.NameOf(Soil.Topsoil)), gravel = pack.Count(SoilStack.NameOf(Soil.Gravel));
        (_, float brought, float carried) = earth.Rake(spot, radius, strength, level, bring: topsoil + gravel, room: SoilStack.MostLitres);
        if (brought > 0f)
        {
            float fromTopsoil = pack.Take(SoilStack.NameOf(Soil.Topsoil), brought);
            pack.Take(SoilStack.NameOf(Soil.Gravel), brought - fromTopsoil);
        }
        else if (carried > 0f)
        {
            float left = pack.Give(new SoilStack(Soil.Topsoil, carried, this));
            if (left > 0.05f)
            {
                earth.Drop(spot, left, Soil.Topsoil);
                Refuse("The pack is full: what the rake cuts stays where it was.");
            }
        }

        // With nothing to fill with, what lies below the level stays below it.
        if (brought <= 0f && topsoil + gravel <= 0f && level > ground.HeightAt(spot) + 0.01f)
        {
            Refuse("No earth in the pack to fill the low side with: dig some first.");
        }
    }

    /// <summary>Says why something could not be done, on the screen for a moment.</summary>
    public void Refuse(string why)
    {
        _refusal = why;
        _refusedAt = Stopwatch.GetTimestamp();
    }

    /// <summary>
    /// Draws what every tool for the ground shows: a mark in the middle of the screen, a ring on
    /// the ground where the tool will work, a line of hints, and the last refusal while it is fresh.
    /// </summary>
    /// <param name="at">The point of the ground looked at, or null.</param>
    /// <param name="radius">How far round that point the tool works (m).</param>
    public void Show(UiContext ui, Camera camera, Vector3? at, float radius, ReadOnlySpan<char> hints)
    {
        UiTheme theme = ui.Theme;
        Vector2 middle = 0.5f * ui.Size;
        UiColour ink = theme.Text.WithAlpha(at is null ? 0.4f : 0.85f);
        ui.Draw.Line(middle - new Vector2(7f, 0f), middle + new Vector2(7f, 0f), 1.5f, ink);
        ui.Draw.Line(middle - new Vector2(0f, 7f), middle + new Vector2(0f, 7f), 1.5f, ink);

        if (at is { } spot)
        {
            // The ring lies on the ground as the ground lies.
            const int Points = 28;
            Matrix4x4 toScreen = camera.ViewProjection(ui.Size.X / ui.Size.Y);
            Vector2? last = null;
            for (int n = 0; n <= Points; n++)
            {
                float turn = n * MathF.Tau / Points;
                Vector2 on = new(spot.X + radius * MathF.Cos(turn), spot.Z + radius * MathF.Sin(turn));
                Vector4 clip = Vector4.Transform(new Vector4(on.X, ground.HeightAt(on) + 0.012f, on.Y, 1f), toScreen);
                Vector2? here = clip.W > 0.05f
                    ? new Vector2((clip.X / clip.W * 0.5f + 0.5f) * ui.Size.X, (clip.Y / clip.W * 0.5f + 0.5f) * ui.Size.Y)
                    : null;
                if (last is { } a && here is { } b)
                {
                    ui.Draw.Line(a, b, 1.5f, theme.Text.WithAlpha(0.55f));
                }

                last = here;
            }
        }

        float width = ui.Draw.Font.Measure(hints, theme.SmallTextSize);
        UiRect plate = new(MathF.Round(0.5f * (ui.Size.X - width)) - 12f, ui.Size.Y - 120f, width + 24f, 26f);
        ui.Draw.Box(plate, theme.Panel, 13f);
        ui.TextIn(plate, hints, theme.SmallTextSize, theme.Text);

        if (_refusal is not null && Stopwatch.GetElapsedTime(_refusedAt).TotalSeconds < RefusalShown)
        {
            float wide = ui.Draw.Font.Measure(_refusal, theme.TextSize);
            UiRect note = new(MathF.Round(0.5f * (ui.Size.X - wide)) - 14f, ui.Size.Y - 158f, wide + 28f, 30f);
            ui.Draw.Box(note, theme.Panel, 15f, 1f, theme.Accent);
            ui.TextIn(note, _refusal, theme.TextSize, theme.Text);
        }
    }
}

/// <summary>A button of the mouse that works once when it is pressed and then, held, again and again.</summary>
internal struct Repeating
{
    private bool _was;
    private long _next;

    /// <summary>True in the frame the button does its work.</summary>
    /// <param name="first">How long after the press the first repeat comes (s), and how long after each repeat the next.</param>
    public bool Fires(bool held, double first = 0.34, double then = 0.22)
    {
        long now = Stopwatch.GetTimestamp();
        bool fires = false;
        if (held && !_was)
        {
            fires = true;
            _next = now + (long)(first * Stopwatch.Frequency);
        }
        else if (held && now >= _next)
        {
            fires = true;
            _next = now + (long)(then * Stopwatch.Frequency);
        }

        _was = held;
        return fires;
    }

    public void Forget() => _was = true;
}
