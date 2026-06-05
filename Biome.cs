using Godot;
using System;
using System.Linq;

[Tool]
[GlobalClass]

public partial class Biome : Resource
{
	// A readable biome name shown in the editor.
	[Export]
	public string BiomeName { get; set; } = "Default";

	// The block used on the topmost surface of this biome.
	[Export]
	public Block SurfaceBlock { get; set; }

	[Export]
	public Block SubSurfaceBlock { get; set; }

	[Export]
	public Block UndergroundBlock { get; set; }

	[Export]
	public Block WaterBlock { get; set; }

	[Export]
	public int SubSurfaceDepth { get; set; } = 3;

	[Export]
	public float StructureChance { get; set; } = 0.0f;

	// Optional prefab scene to instantiate for this biome during future structure generation.
	[Export]
	public PackedScene StructureTemplate { get; set; }

	// If set, the biome can produce water blocks on low terrain.
	[Export]
	public bool IsWaterBiome { get; set; } = false;

	[Export]
	public Block DecorationBlock { get; set; }

	[Export]
	public float DecorationChance { get; set; } = 0.1f;

	[Export]
	public Decoration[] Decorations { get; set; } = Array.Empty<Decoration>();

	// Multiplier for terrain height in this biome (1.0 = normal, 0.5 = half height, 2.0 = double).
	[Export]
	public float HeightMultiplier { get; set; } = 1.0f;

	// Offset added to terrain height in this biome (positive = higher, negative = lower).
	[Export]
	public float HeightOffset { get; set; } = 0.0f;

	public Block[] Blocks => new Block[] { SurfaceBlock, SubSurfaceBlock, UndergroundBlock, WaterBlock, DecorationBlock }
		.Concat(Decorations?.Select(d => d.BlockType) ?? Array.Empty<Block>())
		.Where(block => block != null)
		.ToArray();

	// Return the block type to generate at the given height inside this biome.
	// This method collapses the configured surface/subsurface/underground palette into
	// a single block selection so chunk generation stays simple.
	public Block GetBlockForHeight(int y, int surfaceHeight, int waterLevel, Block airBlock)
	{
		if (y > surfaceHeight)
		{
			return airBlock;
		}

		if (IsWaterBiome && WaterBlock != null && y <= waterLevel)
		{
			return WaterBlock;
		}

		if (y == surfaceHeight)
		{
			return SurfaceBlock ?? airBlock;
		}

		if (y >= surfaceHeight - SubSurfaceDepth)
		{
			return SubSurfaceBlock ?? SurfaceBlock ?? airBlock;
		}

		return UndergroundBlock ?? SubSurfaceBlock ?? SurfaceBlock ?? airBlock;
	}
}
