using Godot;
using System;

[Tool]
[GlobalClass]

public partial class Decoration : Resource
{
	[Export]
	public string DecorationName { get; set; } = "Decoration";

	[Export]
	public PackedScene SceneTemplate { get; set; }

	[Export]
	public Block BlockType { get; set; }

	[Export]
	public Vector3I Size { get; set; } = new Vector3I(1, 1, 1);

	[Export]
	public float Chance { get; set; } = 0.1f;

	[Export]
	public int MaxPerChunk { get; set; } = 1;

	[Export]
	public float NoiseScale { get; set; } = 0.12f;

	[Export]
	public int SeedOffset { get; set; } = 0;
}
