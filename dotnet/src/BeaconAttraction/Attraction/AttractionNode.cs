namespace BeaconAttraction;

/// <summary>
/// A node of an attraction path or tree (MODEL.md §6). A node is a value: it holds no links.
/// The roots (ends) are <see cref="BeaconNode"/>, <see cref="DeadVertexNode"/> and
/// <see cref="DeadEdgeNode"/>; every other node is a plain <see cref="VertexNode"/>.
/// </summary>
public abstract record AttractionNode;
