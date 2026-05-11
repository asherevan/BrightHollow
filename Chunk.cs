using Godot;
using System;
using System.Linq.Expressions;
//using System.Numerics;

[Tool]


public partial class Chunk : StaticBody3D
{
	[Export]
	public CollisionShape3D CollisionShape { get; set; }

	[Export]
	public MeshInstance3D MeshInstance { get; set; }

	public static Vector3I dimensions = new Vector3I(16, 256, 16);

	private static readonly Vector3I[] _vertices = new Vector3I[]
	{
		new Vector3I(0, 0, 0),
		new Vector3I(1, 0, 0),
		new Vector3I(0, 1, 0),
		new Vector3I(1, 1, 0),
		new Vector3I(0, 0, 1),
		new Vector3I(1, 0, 1),
		new Vector3I(0, 1, 1),
		new Vector3I(1, 1, 1)
	};

	private static readonly int[] _top = new int[] { 2, 3, 7, 6 };
	private static readonly int[] _bottom = new int[] { 0, 4, 5, 1 };
	private static readonly int[] _left = new int[] { 6, 4, 0, 2 };
	private static readonly int[] _right = new int[] { 3, 1, 5, 7 };
	private static readonly int[] _back = new int[] { 7, 5, 4, 6 };
	private static readonly int[] _front = new int[] { 2, 0, 1, 3 };
	
	private SurfaceTool _surfaceTool = new();
	
	private Block[,,]  _blocks = new Block[dimensions.X, dimensions.Y, dimensions.Z];

	private int[,] _surfaceHeights = new int[dimensions.X, dimensions.Z];

	public Vector2I ChunkPosition { get; private set; }

	[Export]
	public FastNoiseLite Noise { get; set; }

	[Export]
	public FastNoiseLite BiomeNoise { get; set; }

	// Called when the chunk is placed or remapped in the world.
	public void SetChunkPosition(Vector2I position)
	{
		ChunkManager.Instance.UpdateChunkPosition(this, position, ChunkPosition);
		ChunkPosition = position;
		CallDeferred(Node3D.MethodName.SetGlobalPosition, new Vector3(ChunkPosition.X * dimensions.X, 0, ChunkPosition.Y * dimensions.Z));

		Generate();
		Update();
	}
	

	public void Generate()
	{
		for (int x = 0; x < dimensions.X; x++)
		{
			for (int y = 0; y < dimensions.Y; y++)
			{
				for (int z = 0; z < dimensions.Z; z++)
				{
					Block block;

					var globalBlockPosition = ChunkPosition * new Vector2I(dimensions.X, dimensions.Z) + new Vector2(x, z);

					// Base height noise, scaled by global terrain variability.
					var heightNoise = (Noise?.GetNoise2D(globalBlockPosition.X, globalBlockPosition.Y) ?? 0f) * BlockManager.Instance.TerrainVariability;
					var baseGroundHeight = (int)(dimensions.Y * ((heightNoise + 1f) / 2f));

					// Biome selection with blending for smooth transitions.
					var biomeNoise = (BiomeNoise ?? Noise)?.GetNoise2D(globalBlockPosition.X * 0.1f, globalBlockPosition.Y * 0.1f) ?? 0f;
					var biomeIndex = (biomeNoise + 1f) / 2f * (BlockManager.Instance.Biomes?.Length ?? 0);
					var biomeFloor = Mathf.FloorToInt(biomeIndex);
					var biomeCeil = Mathf.CeilToInt(biomeIndex);
					var blendFactor = biomeIndex - biomeFloor;

					Biome biome1 = BlockManager.Instance.Biomes != null && biomeFloor < BlockManager.Instance.Biomes.Length ? BlockManager.Instance.Biomes[biomeFloor] : null;
					Biome biome2 = BlockManager.Instance.Biomes != null && biomeCeil < BlockManager.Instance.Biomes.Length ? BlockManager.Instance.Biomes[biomeCeil] : biome1;

					// Blend height modifiers between adjacent biomes.
					float blendedMultiplier = Mathf.Lerp(biome1?.HeightMultiplier ?? 1.0f, biome2?.HeightMultiplier ?? 1.0f, blendFactor);
					float blendedOffset = Mathf.Lerp(biome1?.HeightOffset ?? 0.0f, biome2?.HeightOffset ?? 0.0f, blendFactor);

					// Apply biome-specific height adjustments.
					var adjustedHeight = baseGroundHeight * blendedMultiplier + blendedOffset;
					var groundHeight = Mathf.Clamp((int)adjustedHeight, 0, dimensions.Y - 1);

					_surfaceHeights[x, z] = groundHeight;

					var waterHeight = Mathf.RoundToInt(dimensions.Y * 0.25f);

					// Choose block based on blended biome properties (use biome1 for simplicity, or blend block types too).
					var effectiveBiome = biome1 ?? BlockManager.Instance.DefaultBiome;
					if (effectiveBiome != null)
					{
						block = effectiveBiome.GetBlockForHeight(y, groundHeight, waterHeight, BlockManager.Instance.Air);
					}
					else
					{
						// Preserve legacy behavior when no biomes are configured.
						if (y < groundHeight / 2)
						{
							block = BlockManager.Instance.Stone;
						}
						else if (y < groundHeight)
						{
							block = BlockManager.Instance.Dirt;
						}
						else if (y == groundHeight)
						{
							block = BlockManager.Instance.Grass;
						}
						else
						{
							block = BlockManager.Instance.Air;
						}
					}

					_blocks[x, y, z] = block;
				}
			}
		}
	}

	public void Update()
	{
		_surfaceTool.Begin(Mesh.PrimitiveType.Triangles);

		for (int x = 0; x < dimensions.X; x++)
		{
			for (int y = 0; y < dimensions.Y; y++)
			{
				for (int z = 0; z < dimensions.Z; z++)
				{
					CreateBlockMesh(new Vector3I(x, y, z));
				}
			}
		}

		_surfaceTool.SetMaterial(BlockManager.Instance.ChunkMaterial);
		var mesh = _surfaceTool.Commit();

		MeshInstance.Mesh = mesh;
		CollisionShape.Shape = mesh.CreateTrimeshShape();
	}

	private void CreateBlockMesh(Vector3I blockPosition)
	{
		var block = _blocks[blockPosition.X, blockPosition.Y, blockPosition.Z];

		if (block == BlockManager.Instance.Air) return;

		// Optimization: Skip generating side faces for blocks well below the local surface height,
		// assuming they are underground and not visible (accounts for varying terrain and potential caves).
		var localSurfaceHeight = _surfaceHeights[blockPosition.X, blockPosition.Z];
		var isUnderground = blockPosition.Y < localSurfaceHeight - 2; // Margin to avoid cutting off near-surface blocks change the 2 if faces get cut off unexpectedly

		if (CheckTransparent(blockPosition + Vector3I.Up))
		{
			CreateFaceMesh(_top, blockPosition, block.TopTexture ?? block.Texture);
		}

		if (CheckTransparent(blockPosition + Vector3I.Down))
		{
			CreateFaceMesh(_bottom, blockPosition, block.BottomTexture ?? block.Texture);
		}

		if (!isUnderground)
		{
			if (CheckTransparent(blockPosition + Vector3I.Left))
			{
				CreateFaceMesh(_left, blockPosition, block.Texture);
			}

			if (CheckTransparent(blockPosition + Vector3I.Right))
			{
				CreateFaceMesh(_right, blockPosition, block.Texture);
			}

			if (CheckTransparent(blockPosition + Vector3I.Forward))
			{
				CreateFaceMesh(_front, blockPosition, block.Texture);
			}

			if (CheckTransparent(blockPosition + Vector3I.Back))
			{
				CreateFaceMesh(_back, blockPosition, block.Texture);
			}
		}
	}

	private void CreateFaceMesh(int[] face, Vector3I blockPosition, Texture2D texture)
	{
		var texturePosition = BlockManager.Instance.GetTextureAtlasPosition(texture);
		var textureAtlasSize = BlockManager.Instance.TextureAtlasSize;

		var uvOffset = texturePosition / textureAtlasSize;
		var uvWidth = 1f / textureAtlasSize.X;
		var uvHeight = 1f / textureAtlasSize.Y;

		var uvA = uvOffset + new Vector2(0, 0);
		var uvB = uvOffset + new Vector2(0, uvHeight);
		var uvC = uvOffset + new Vector2(uvWidth, uvHeight);
		var uvD = uvOffset + new Vector2(uvWidth, 0);

		var a = _vertices[face[0]] + blockPosition;
		var b = _vertices[face[1]] + blockPosition;
		var c = _vertices[face[2]] + blockPosition;
		var d = _vertices[face[3]] + blockPosition;

		var uvTriangle1 = new Vector2[] { uvA, uvB, uvC };
		var uvTriangle2 = new Vector2[] { uvA, uvC, uvD };

		var triangle1 = new Vector3[] { a, b, c };
		var triangle2 = new Vector3[] { a, c, d };

		var normal = ((Vector3)(c - a)).Cross(((Vector3)(b-a))).Normalized();
		var normals = new Vector3[] { normal, normal, normal };

		_surfaceTool.AddTriangleFan(triangle1, uvTriangle1, normals: normals);
		_surfaceTool.AddTriangleFan(triangle2, uvTriangle2, normals: normals);
	}

	private bool CheckTransparent(Vector3I blockPosition)
	{
		if (blockPosition.X < 0 || blockPosition.X >= dimensions.X) return true;
		if (blockPosition.Y < 0 || blockPosition.Y >= dimensions.Y) return true;
		if (blockPosition.Z < 0 || blockPosition.Z >= dimensions.Z) return true;

		return _blocks[blockPosition.X, blockPosition.Y, blockPosition.Z] == BlockManager.Instance.Air;
	}

	public void SetBlock(Vector3I blockPosition, Block block)
	{
		_blocks[blockPosition.X, blockPosition.Y, blockPosition.Z] = block;
		Update();
	}

	public Block GetBlock(Vector3I blockPosition)
	{
		if (blockPosition.X < 0 || blockPosition.X >= dimensions.X ||
			blockPosition.Y < 0 || blockPosition.Y >= dimensions.Y ||
			blockPosition.Z < 0 || blockPosition.Z >= dimensions.Z)
		{
			return null;
		}
		return _blocks[blockPosition.X, blockPosition.Y, blockPosition.Z];
	}

} // Outer chunk class braces
