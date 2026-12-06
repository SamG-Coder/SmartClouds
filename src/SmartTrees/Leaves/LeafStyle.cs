namespace SmartTrees.Leaves;

/// <summary>
/// The kinds of leaf the leaves sub-module can draw. What each looks like is written in
/// <c>Shaders/leaves/leaf_styles.glsl</c>; the numbers here must match the LEAF_ constants there.
/// </summary>
public enum LeafStyle
{
    /// <summary>A broad, glossy, dark green leaf with a pointed tip, on a stalk (a street pear).</summary>
    Broad = 0,

    /// <summary>A narrow, soft, light green leaf a few centimetres long, crowded along the twig (a paperbark).</summary>
    Narrow = 1,
}
