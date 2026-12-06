namespace SmartTrees.Bark;

/// <summary>
/// The kinds of bark the bark sub-module can draw. What each looks like is written in
/// <c>Shaders/bark/bark_styles.glsl</c>; the numbers here must match the BARK_ constants there.
/// </summary>
public enum BarkStyle
{
    /// <summary>Dark grey-brown bark broken into small plates by a net of shallow cracks (a street pear).</summary>
    Plated = 0,

    /// <summary>
    /// Pale, soft bark in papery layers, torn into long strips by deep furrows that wind around the
    /// trunk (a paperbark).
    /// </summary>
    Papery = 1,
}
