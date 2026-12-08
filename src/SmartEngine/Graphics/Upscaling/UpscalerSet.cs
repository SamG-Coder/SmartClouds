namespace SmartEngine.Graphics.Upscaling;

/// <summary>
/// The upscalers a renderer offers, in the order they are shown: the built-in ones, and whatever
/// modules add (a vendor's - DLSS, FSR, XeSS - lives in a module of its own and adds itself here).
/// Chosen by id; an id that is not offered, or one that cannot be used here, falls back to the first.
/// </summary>
public sealed class UpscalerSet : IDisposable
{
    private readonly List<IUpscaler> _all = [];

    /// <summary>Every upscaler offered, usable here or not.</summary>
    public IReadOnlyList<IUpscaler> All => _all;

    /// <summary>Offers an upscaler. Its id must be one not offered yet.</summary>
    public void Add(IUpscaler upscaler)
    {
        if (_all.Any(other => other.Id == upscaler.Id))
        {
            throw new ArgumentException($"An upscaler '{upscaler.Id}' is offered already.", nameof(upscaler));
        }

        _all.Add(upscaler);
    }

    /// <summary>
    /// The upscaler with this id, if it is offered and can be used here with what the renderer makes;
    /// otherwise the first that can (and why the one asked for cannot, in <paramref name="why"/>).
    /// </summary>
    public IUpscaler Choose(string? id, UpscalerNeeds provided, out string? why)
    {
        why = null;
        IUpscaler? asked = _all.FirstOrDefault(upscaler => string.Equals(upscaler.Id, id, StringComparison.OrdinalIgnoreCase));
        if (asked is not null && WhyNot(asked, provided) is not { } reason)
        {
            return asked;
        }

        why = id is null ? null : asked is null ? $"there is no upscaler '{id}'" : WhyNot(asked, provided);
        return _all.First(upscaler => WhyNot(upscaler, provided) is null);
    }

    /// <summary>Null if an upscaler can be used here with what the renderer makes; otherwise why not.</summary>
    public static string? WhyNot(IUpscaler upscaler, UpscalerNeeds provided)
    {
        if (upscaler.Unavailable is { } unavailable)
        {
            return unavailable;
        }

        UpscalerNeeds missing = upscaler.Needs & ~provided;
        return missing == UpscalerNeeds.None ? null : $"needs {Describe(missing)}, which the renderer does not make yet";
    }

    private static string Describe(UpscalerNeeds needs)
    {
        List<string> parts = [];
        if (needs.HasFlag(UpscalerNeeds.Jitter)) parts.Add("a camera moved by a fraction of a pixel each frame");
        if (needs.HasFlag(UpscalerNeeds.MotionVectors)) parts.Add("motion vectors");
        if (needs.HasFlag(UpscalerNeeds.SingleSample)) parts.Add("a scene drawn with one sample a pixel");
        return string.Join(" and ", parts);
    }

    public void Dispose()
    {
        foreach (IUpscaler upscaler in _all)
        {
            upscaler.Dispose();
        }
    }
}
