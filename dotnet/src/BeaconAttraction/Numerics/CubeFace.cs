namespace BeaconAttraction.Numerics;

/// <summary>
/// A face of the cube centered at a vertex (MODEL.md §7, cone k-d tree): the directions whose
/// largest component, in absolute value, is on <see cref="Axis"/> and has sign
/// <see cref="Sign"/>. In <c>d</c> dimensions there are <c>2d</c> faces, numbered by
/// <see cref="Index"/>: axis x positive, axis x negative, axis y positive, and so on.
/// </summary>
/// <param name="Axis">The axis of the largest component: 0 for x, 1 for y, 2 for z, …</param>
/// <param name="Sign">The sign of that component: 1 or −1.</param>
internal readonly record struct CubeFace(int Axis, int Sign)
{
    /// <summary>The face's number, from 0 to <c>2d − 1</c>.</summary>
    public int Index => (2 * Axis) + (Sign > 0 ? 0 : 1);

    /// <summary>The face numbered <paramref name="index"/>.</summary>
    public static CubeFace FromIndex(int index) => new(index / 2, index % 2 == 0 ? 1 : -1);
}
