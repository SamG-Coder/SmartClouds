using System.Diagnostics;
using System.Numerics;
using SmartEngine.Items;
using SmartEngine.Scene;
using SmartEngine.Ui;

namespace SmartEarth.Tools;

/// <summary>
/// The rake. Drawn over lawn it tears the grass off and leaves the earth bare; drawn over earth
/// it levels it - to the level of the ground where the stroke began, for as long as the button is
/// held, wherever the rake is drawn to: heaps are pulled down and hollows filled, and on a slope the
/// high side is cut and the low side filled till the ground is flat, as a building needs it. Earth
/// is not made or lost: what is cut beyond what is filled goes into the pack, and what is filled
/// beyond what is cut comes out of it - dig first, to have earth to fill with. The main button
/// rakes where the player looks; the other rakes wider.
/// </summary>
public sealed class Rake(Groundwork work) : IItem
{
    /// <summary>How far round the spot looked at the rake works (m), and with the other button.</summary>
    private const float Width = 0.30f, Wide = 0.46f;

    /// <summary>Pulls of the rake a second while a button is held.</summary>
    private const float PullsPerSecond = 3.2f;

    private long _last;

    /// <summary>The level this stroke rakes to (m): set where it began; null between strokes.</summary>
    private float? _level;

    public string Name => "Rake";

    public bool InHand(UiContext ui, Camera camera, in HandInput input)
    {
        long now = Stopwatch.GetTimestamp();
        float seconds = _last == 0 ? 0f : MathF.Min((float)Stopwatch.GetElapsedTime(_last, now).TotalSeconds, 0.05f);
        _last = now;

        Vector3? at = work.LookedAt(camera);
        float radius = input.AltUse ? Wide : Width;
        bool raking = input.Use || input.AltUse;
        if (!raking)
        {
            _level = null;
        }
        else if (at is { } spot && seconds > 0f)
        {
            Vector2 on = new(spot.X, spot.Z);
            float level = _level ??= work.Earth.LevelAround(on, radius);
            work.RakeTo(on, radius, PullsPerSecond * seconds, level);
        }

        work.Show(ui, camera, at, radius, ui.Format(
            $"Rake       hold {work.Keys.Use}: rake level - to where you began, earth from and to the pack     hold {work.Keys.AltUse}: rake wide"));
        return false;
    }

    public void PutAway()
    {
        _last = 0;
        _level = null;
    }

    public void DrawIcon(UiDrawList draw, UiRect within, UiColour ink)
    {
        // A long handle to a head across it, with its teeth.
        float w = within.Width, h = within.Height;
        Vector2 top = new(within.X + 0.84f * w, within.Y + 0.06f * h), head = new(within.X + 0.30f * w, within.Y + 0.66f * h);
        Vector2 along = Vector2.Normalize(head - top), across = new(-along.Y, along.X);
        draw.Line(top, head, 0.08f * w, ink);
        draw.Line(head - across * 0.30f * w, head + across * 0.30f * w, 0.09f * w, ink);
        for (int tooth = -2; tooth <= 2; tooth++)
        {
            Vector2 root = head + across * (tooth * 0.14f * w);
            draw.Line(root, root + along * 0.20f * h, 0.05f * w, ink);
        }
    }
}
