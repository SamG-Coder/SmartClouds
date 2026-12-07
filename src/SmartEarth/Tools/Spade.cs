using System.Numerics;
using SmartEarth.Ground;
using SmartEngine.Items;
using SmartEngine.Scene;
using SmartEngine.Ui;

namespace SmartEarth.Tools;

/// <summary>
/// The spade: digs. With it in hand the main button takes a spadeful out of the ground looked at -
/// the earth goes into the pack, topsoil first and, deeper down, the gravelly earth under it - and
/// the other button tips a spadeful of what is carried back out. Held, either goes on working.
/// </summary>
public sealed class Spade(Groundwork work) : IItem
{
    private Repeating _dig, _tip;
    private Soil _tipping = Soil.Topsoil;

    public string Name => "Spade";

    public bool InHand(UiContext ui, Camera camera, in HandInput input)
    {
        Inventory pack = work.Pack;
        float topsoil = pack.Count(SoilStack.NameOf(Soil.Topsoil)), gravel = pack.Count(SoilStack.NameOf(Soil.Gravel));

        // What gets tipped out: the kind chosen, or whichever there is any of.
        if (input.Turn)
        {
            _tipping = _tipping == Soil.Topsoil ? Soil.Gravel : Soil.Topsoil;
        }

        Soil tipping = pack.Count(SoilStack.NameOf(_tipping)) > 0f ? _tipping : topsoil > 0f ? Soil.Topsoil : gravel > 0f ? Soil.Gravel : _tipping;

        Vector3? at = work.LookedAt(camera);
        bool dig = _dig.Fires(input.Use), tip = _tip.Fires(input.AltUse, first: 0.30, then: 0.18);
        if (at is { } spot)
        {
            Vector2 on = new(spot.X, spot.Z);
            if (dig)
            {
                Spoil spoil = work.Dig(on);
                if (spoil.Litres > 0f)
                {
                    _tipping = spoil.Gravel > spoil.Topsoil ? Soil.Gravel : Soil.Topsoil;   // what was just dug is what goes back first
                }
            }
            else if (tip)
            {
                float carried = pack.Take(SoilStack.NameOf(tipping), SoilStack.Spadeful);
                if (carried <= 0f)
                {
                    work.Refuse("No earth in the pack to tip out.");
                }
                else if (work.Tip(on, tipping, carried) < carried)
                {
                    pack.Give(new SoilStack(tipping, carried, work));
                }
            }
        }

        work.Show(ui, camera, at, 0.17f, ui.Format(
            $"Spade       {work.Keys.Use}: dig     {work.Keys.AltUse}: tip out {SoilStack.NameOf(tipping)}     {work.Keys.Turn}: the other earth       carrying {topsoil:0} L topsoil, {gravel:0} L gravel"));
        return false;
    }

    public void PutAway()
    {
        _dig.Forget();
        _tip.Forget();
    }

    public void DrawIcon(UiDrawList draw, UiRect within, UiColour ink)
    {
        // A handle with a grip across its top, down to a blade.
        float w = within.Width, h = within.Height;
        Vector2 top = new(within.X + 0.74f * w, within.Y + 0.08f * h), neck = new(within.X + 0.40f * w, within.Y + 0.56f * h);
        draw.Line(top + new Vector2(-0.10f * w, -0.07f * h), top + new Vector2(0.10f * w, 0.07f * h), 0.10f * w, ink);
        draw.Line(top, neck, 0.09f * w, ink);
        draw.Line(neck, new Vector2(within.X + 0.20f * w, within.Y + 0.84f * h), 0.30f * w, ink);
    }
}
