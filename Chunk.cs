using Godot;
using System;
using System.Collections.Generic;
using System.Linq.Expressions;
//using System.Numerics;

[Tool]


public partial class Chunk : StaticBody3D
{
	[Export]
	public CollisionShape3D CollisionShape { get; set; }

	[Export]
	public MeshInstance3D MeshInstance { get; set; }

	private List<Node3D> _decorationInstances = new();
	private Dictionary<Decoration, int> _decorationCounts = new();

	public static Vector3I dimensions = new Vector3I(16, 1024, 16);

	private void ClearDecorations()
	{
		foreach (var instance in _decorationInstances)
		{
			if (IsInstanceValid(instance))
			{
				instance.QueueFree();
			}
		}
		_decorationInstances.Clear();
		_decorationCounts.Clear();
	}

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
	private static readonly Aabb[] _fullCubeShape = { new Aabb(Vector3.Zero, Vector3.One) };
	private const float ShapeBoundaryEpsilon = 0.0001f;
	
	private SurfaceTool _surfaceTool = new();
	private SurfaceTool _transparentSurfaceTool = new();
	
	private Block[,,]  _blocks = new Block[dimensions.X, dimensions.Y, dimensions.Z];

	public int[,] _surfaceHeights = new int[dimensions.X, dimensions.Z];

	private int _maxFilledY = 0;
	private bool _hasFaces = false;
	private bool _hasOpaqueFaces = false;
	private bool _hasTransparentFaces = false;
	private bool _needsMaxYRecalc = false;

	public bool _hasBeenModified = false;

	public Vector2I ChunkPosition { get; private set; }

	[Export]
	public FastNoiseLite Noise { get; set; }

	[Export]
	public FastNoiseLite BiomeNoise { get; set; }

	[Export]
	public FastNoiseLite CaveNoise { get; set; }

	[Export]
	public FastNoiseLite DecorationNoise { get; set; }

	// Called when the chunk is placed or remapped in the world.
	public void SetChunkPosition(Vector2I position)
	{
		ChunkManager.Instance.UpdateChunkPosition(this, position, ChunkPosition);
		ChunkPosition = position;
		CallDeferred(Node3D.MethodName.SetGlobalPosition, new Vector3(ChunkPosition.X * dimensions.X, 0, ChunkPosition.Y * dimensions.Z));

		// Defer heavy work to avoid blocking the main thread during repositioning.
		CallDeferred(nameof(Generate));
		CallDeferred(nameof(Update));
		ChunkManager.Instance.CallDeferred(nameof(ChunkManager.EnsureStructureForChunk), this);
	}
	

	public void Generate()
	{
		ClearDecorations();
		var saveData = ChunkSaver.LoadChunk(ChunkManager.Instance.WorldName, ChunkPosition.X, ChunkPosition.Y);

		if (saveData?.BlockIds != null &&
			saveData.BlockIds.GetLength(0) == dimensions.X &&
			saveData.BlockIds.GetLength(1) == dimensions.Y &&
			saveData.BlockIds.GetLength(2) == dimensions.Z)
		{
			_blocks = BlockIDsToBlocks(saveData.BlockIds);
			RebuildLoadedChunkMetadata(saveData.SurfaceHeights);
			_hasBeenModified = false;
			return;
		}

		_hasBeenModified = true;

		_maxFilledY = 0;
		_needsMaxYRecalc = false;
		for (int x = 0; x < dimensions.X; x++)
		{
			for (int z = 0; z < dimensions.Z; z++)
			{
				var globalBlockPosition = ChunkPosition * new Vector2I(dimensions.X, dimensions.Z) + new Vector2(x, z);

				// Base height noise, scaled by global terrain variability.
				var heightNoise = (Noise?.GetNoise2D(globalBlockPosition.X, globalBlockPosition.Y) ?? 0f) * BlockManager.Instance.TerrainVariability;
				var baseGroundHeight = (int)(dimensions.Y * ((heightNoise + 1f) / 2f));

				// Biome selection with blending for smooth transitions.
				var biomeNoise = (BiomeNoise ?? Noise)?.GetNoise2D(globalBlockPosition.X * 0.08f, globalBlockPosition.Y * 0.08f) ?? 0f;
				var biomeIndex = (biomeNoise + 1f) / 2f * (BlockManager.Instance.Biomes?.Length ?? 0);
				var biomeFloor = Mathf.Clamp(Mathf.FloorToInt(biomeIndex), 0, (BlockManager.Instance.Biomes?.Length ?? 1) - 1);
				var biomeCeil = Mathf.Clamp(Mathf.CeilToInt(biomeIndex), 0, (BlockManager.Instance.Biomes?.Length ?? 1) - 1);
				var blendFactor = biomeIndex - biomeFloor;

				Biome biome1 = BlockManager.Instance.Biomes != null && BlockManager.Instance.Biomes.Length > 0 ? BlockManager.Instance.Biomes[biomeFloor] : null;
				Biome biome2 = BlockManager.Instance.Biomes != null && BlockManager.Instance.Biomes.Length > 0 ? BlockManager.Instance.Biomes[biomeCeil] : biome1;

				// Blend height modifiers between adjacent biomes.
				float blendedMultiplier = Mathf.Lerp(biome1?.HeightMultiplier ?? 1.0f, biome2?.HeightMultiplier ?? 1.0f, blendFactor);
				float blendedOffset = Mathf.Lerp(biome1?.HeightOffset ?? 0.0f, biome2?.HeightOffset ?? 0.0f, blendFactor);

				// Apply biome-specific height adjustments.
				var adjustedHeight = baseGroundHeight * blendedMultiplier + blendedOffset;
				var groundHeight = Mathf.Clamp((int)adjustedHeight, 0, dimensions.Y - 1);

				_surfaceHeights[x, z] = groundHeight;
				var waterHeight = Mathf.RoundToInt(dimensions.Y * 0.25f);

				for (int y = 0; y < dimensions.Y; y++)
				{
					Block block;
					var effectiveBiome = biome1 ?? BlockManager.Instance.DefaultBiome;

					if (y > groundHeight)
					{
						block = BlockManager.Instance.Air;
					}
					else if (y == 0)
					{
						block = BlockManager.Instance.Barrier; // Barrier layer to prevent falling out of the world.
					}
					else
					{
						var caveFactor = (CaveNoise ?? Noise)?.GetNoise3D(globalBlockPosition.X, y * ChunkManager.Instance.CaveVerticalScale, globalBlockPosition.Y) ?? -1f;
						var depthFromSurface = groundHeight - y;
						var depthNormalized = Mathf.Clamp(depthFromSurface / (groundHeight + 1f), 0f, 1f);
						var caveThreshold = ChunkManager.Instance.CaveThreshold + (1f - depthNormalized) * ChunkManager.Instance.CaveSurfaceBias - depthNormalized * ChunkManager.Instance.CaveDeepBias;
						var isCave = caveFactor > caveThreshold;

						if (isCave)
						{
							if (depthFromSurface <= ChunkManager.Instance.CaveEntranceMaxDepth)
							{
								for (int yy = y; yy <= groundHeight && yy < dimensions.Y; yy++)
								{
									_blocks[x, yy, z] = BlockManager.Instance.Air;
								}
								// skip processed heights up to surface
								y = groundHeight;
								continue;
							}
							else
							{
								block = BlockManager.Instance.Air;
							}
						}
						else if (effectiveBiome != null)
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
					}

					_blocks[x, y, z] = block;
					if (block != BlockManager.Instance.Air)
					{
						if (y > _maxFilledY) _maxFilledY = y;
					}
				}
			}
		}
	}

	private void RebuildLoadedChunkMetadata(int[,] savedSurfaceHeights)
	{
		_maxFilledY = 0;
		_needsMaxYRecalc = false;

		for (int x = 0; x < dimensions.X; x++)
		{
			for (int z = 0; z < dimensions.Z; z++)
			{
				if (savedSurfaceHeights != null &&
					savedSurfaceHeights.GetLength(0) == dimensions.X &&
					savedSurfaceHeights.GetLength(1) == dimensions.Z)
				{
					_surfaceHeights[x, z] = savedSurfaceHeights[x, z];
				}
				else
				{
					_surfaceHeights[x, z] = 0;
				}

				for (int y = dimensions.Y - 1; y >= 0; y--)
				{
					if (_blocks[x, y, z] == BlockManager.Instance.Air)
					{
						continue;
					}

					if (savedSurfaceHeights == null ||
						savedSurfaceHeights.GetLength(0) != dimensions.X ||
						savedSurfaceHeights.GetLength(1) != dimensions.Z)
					{
						_surfaceHeights[x, z] = y;
					}
					if (y > _maxFilledY)
					{
						_maxFilledY = y;
					}
					break;
				}
			}
		}
	}

	public void Update()
	{
		_surfaceTool.Begin(Mesh.PrimitiveType.Triangles);
		_transparentSurfaceTool.Begin(Mesh.PrimitiveType.Triangles);

		_hasFaces = false;
		_hasOpaqueFaces = false;
		_hasTransparentFaces = false;

		if (_needsMaxYRecalc)
		{
			_needsMaxYRecalc = false;
			_maxFilledY = 0;
			for (int x = 0; x < dimensions.X; x++)
			{
				for (int z = 0; z < dimensions.Z; z++)
				{
					for (int y = dimensions.Y - 1; y >= 0; y--)
					{
						if (_blocks[x, y, z] != BlockManager.Instance.Air)
						{
							if (y > _maxFilledY) _maxFilledY = y;
							break;
						}
					}
				}
			}
		}

		// Only iterate up to the highest filled Y to avoid scanning huge empty vertical space.
		var maxY = Mathf.Clamp(_maxFilledY, 0, dimensions.Y - 1);
		for (int x = 0; x < dimensions.X; x++)
		{
			for (int y = 0; y <= maxY; y++)
			{
				for (int z = 0; z < dimensions.Z; z++)
				{
					CreateBlockMesh(new Vector3I(x, y, z));
				}
			}
		}

		// Safely clear out old unmanaged graphics memory before assigning the new one
		if (MeshInstance.Mesh != null)
		{
			MeshInstance.Mesh.Dispose();
			MeshInstance.Mesh = null;
		}
	
		if (CollisionShape.Shape != null)
		{
			CollisionShape.Shape.Dispose();
			CollisionShape.Shape = null;
		}

		if (!_hasFaces)
		{
			MeshInstance.Mesh = null;
			CollisionShape.Shape = null;
			return;
		}

		var mesh = new ArrayMesh();
		if (_hasOpaqueFaces)
		{
			_surfaceTool.SetMaterial(BlockManager.Instance.ChunkMaterial);
			_surfaceTool.Commit(mesh);
		}
		if (_hasTransparentFaces)
		{
			_transparentSurfaceTool.SetMaterial(BlockManager.Instance.TransparentChunkMaterial);
			_transparentSurfaceTool.Commit(mesh);
		}

		MeshInstance.Mesh = mesh;
		if (mesh != null)
		{
			CollisionShape.Shape = mesh.CreateTrimeshShape();
		}
	}

	private void CreateBlockMesh(Vector3I blockPosition)
	{
		var block = _blocks[blockPosition.X, blockPosition.Y, blockPosition.Z];

		if (block == BlockManager.Instance.Air) return;

		var shapeBoxes = block.ShapeBoxes;
		if (shapeBoxes == null || shapeBoxes.Count == 0)
		{
			foreach (var shapeBox in _fullCubeShape)
			{
				CreateBoxMesh(block, shapeBox, blockPosition);
			}
			return;
		}

		foreach (var shapeBox in shapeBoxes)
		{
			CreateBoxMesh(block, shapeBox, blockPosition);
		}
	}

	private void CreateBoxMesh(Block block, Aabb shapeBox, Vector3I blockPosition)
	{
		CreateBoxFaceMesh(block, shapeBox, _top, Vector3I.Up, block.TopTexture ?? block.Texture, blockPosition);
		CreateBoxFaceMesh(block, shapeBox, _bottom, Vector3I.Down, block.BottomTexture ?? block.Texture, blockPosition);
		CreateBoxFaceMesh(block, shapeBox, _left, Vector3I.Left, block.Texture, blockPosition);
		CreateBoxFaceMesh(block, shapeBox, _right, Vector3I.Right, block.Texture, blockPosition);
		CreateBoxFaceMesh(block, shapeBox, _front, Vector3I.Forward, block.Texture, blockPosition);
		CreateBoxFaceMesh(block, shapeBox, _back, Vector3I.Back, block.Texture, blockPosition);
	}

	private void CreateBoxFaceMesh(Block block, Aabb shapeBox, int[] face, Vector3I direction, Texture2D texture, Vector3I blockPosition)
	{
		if (!ShouldRenderBoxFace(block, shapeBox, direction, blockPosition))
		{
			return;
		}

		var boxEnd = shapeBox.End;
		var vertices = new Vector3[4];
		for (int i = 0; i < face.Length; i++)
		{
			var cubeVertex = _vertices[face[i]];
			var x = cubeVertex.X == 0 ? shapeBox.Position.X : boxEnd.X;
			var y = cubeVertex.Y == 0 ? shapeBox.Position.Y : boxEnd.Y;
			var z = cubeVertex.Z == 0 ? shapeBox.Position.Z : boxEnd.Z;
			if (block.OverlapSideFacesAtCorners && direction.X != 0)
			{
				z = cubeVertex.Z;
			}
			else if (block.OverlapSideFacesAtCorners && direction.Z != 0)
			{
				x = cubeVertex.X;
			}
			else if (block.OverlapSideFacesAtCorners && direction.Y != 0)
			{
				x = cubeVertex.X;
				z = cubeVertex.Z;
			}

			vertices[i] = blockPosition + new Vector3(x, y, z);
		}

		CreateFaceMesh(vertices, blockPosition, texture, block.IsTransparent);
	}

	private bool ShouldRenderBoxFace(Block block, Aabb shapeBox, Vector3I direction, Vector3I blockPosition)
	{
		if (block.IsTransparent)
		{
			return true;
		}

		var axis = direction.X != 0 ? 0 : direction.Y != 0 ? 1 : 2;
		var positiveDirection = direction.X + direction.Y + direction.Z > 0;
		var faceCoordinate = GetAxisValue(positiveDirection ? shapeBox.End : shapeBox.Position, axis);
		var cellBoundary = positiveDirection ? 1f : 0f;

		if (Mathf.Abs(faceCoordinate - cellBoundary) > ShapeBoundaryEpsilon)
		{
			return true;
		}

		var neighborPosition = blockPosition + direction;
		var neighbor = GetBlockAtMeshPosition(neighborPosition);
		if (neighbor == BlockManager.Instance.Air)
		{
			return true;
		}

		if (neighbor == null)
		{
			return true;
		}

		if (neighbor.IsTransparent)
		{
			return true;
		}

		var neighborBoxes = neighbor.ShapeBoxes;
		if (neighborBoxes == null || neighborBoxes.Count == 0)
		{
			return !DoesBoxCoverFace(_fullCubeShape[0], shapeBox, axis, positiveDirection);
		}

		foreach (var neighborBox in neighborBoxes)
		{
			if (DoesBoxCoverFace(neighborBox, shapeBox, axis, positiveDirection))
			{
				return false;
			}
		}

		return true;
	}

	private static bool DoesBoxCoverFace(Aabb neighborBox, Aabb shapeBox, int axis, bool positiveDirection)
	{
		var oppositeCoordinate = GetAxisValue(positiveDirection ? neighborBox.Position : neighborBox.End, axis);
		var oppositeBoundary = positiveDirection ? 0f : 1f;
		if (Mathf.Abs(oppositeCoordinate - oppositeBoundary) > ShapeBoundaryEpsilon)
		{
			return false;
		}

		for (int otherAxis = 0; otherAxis < 3; otherAxis++)
		{
			if (otherAxis == axis)
			{
				continue;
			}

			var faceMin = GetAxisValue(shapeBox.Position, otherAxis);
			var faceMax = GetAxisValue(shapeBox.End, otherAxis);
			var neighborMin = GetAxisValue(neighborBox.Position, otherAxis);
			var neighborMax = GetAxisValue(neighborBox.End, otherAxis);
			if (neighborMin > faceMin + ShapeBoundaryEpsilon || neighborMax < faceMax - ShapeBoundaryEpsilon)
			{
				return false;
			}
		}

		return true;
	}

	private static float GetAxisValue(Vector3 value, int axis)
	{
		return axis switch
		{
			0 => value.X,
			1 => value.Y,
			_ => value.Z
		};
	}

	private Block GetBlockAtMeshPosition(Vector3I blockPosition)
	{
		if (blockPosition.X >= 0 && blockPosition.X < dimensions.X &&
			blockPosition.Y >= 0 && blockPosition.Y < dimensions.Y &&
			blockPosition.Z >= 0 && blockPosition.Z < dimensions.Z)
		{
			return _blocks[blockPosition.X, blockPosition.Y, blockPosition.Z];
		}

		if (ChunkManager.Instance == null)
		{
			return BlockManager.Instance.Air;
		}

		var globalBlockPosition = new Vector3I(
			ChunkPosition.X * dimensions.X + blockPosition.X,
			blockPosition.Y,
			ChunkPosition.Y * dimensions.Z + blockPosition.Z);

		return ChunkManager.Instance.GetBlockAtGlobalPosition(globalBlockPosition);
	}

	private void CreateFaceMesh(Vector3[] vertices, Vector3I blockPosition, Texture2D texture, bool isTransparent)
	{
		_hasFaces = true;
		if (isTransparent)
		{
			_hasTransparentFaces = true;
		}
		else
		{
			_hasOpaqueFaces = true;
		}

		var surfaceTool = isTransparent ? _transparentSurfaceTool : _surfaceTool;
		var texturePosition = BlockManager.Instance.GetTextureAtlasPosition(texture);
		var textureAtlasSize = BlockManager.Instance.TextureAtlasSize;

		var uvOffset = texturePosition / textureAtlasSize;
		var uvWidth = 1f / textureAtlasSize.X;
		var uvHeight = 1f / textureAtlasSize.Y;

		var uvA = uvOffset;
		var uvB = uvOffset + new Vector2(0, uvHeight);
		var uvC = uvOffset + new Vector2(uvWidth, uvHeight);
		var uvD = uvOffset + new Vector2(uvWidth, 0);

		var a = vertices[0];
		var b = vertices[1];
		var c = vertices[2];
		var d = vertices[3];
		var uvTriangle1 = new Vector2[] { uvA, uvB, uvC };
		var uvTriangle2 = new Vector2[] { uvA, uvC, uvD };

		var triangle1 = new Vector3[] { a, b, c };
		var triangle2 = new Vector3[] { a, c, d };

		var normal = ((Vector3)(c - a)).Cross(((Vector3)(b-a))).Normalized();
		var normals = new Vector3[] { normal, normal, normal };

		surfaceTool.AddTriangleFan(triangle1, uvTriangle1, normals: normals);
		surfaceTool.AddTriangleFan(triangle2, uvTriangle2, normals: normals);
	}

	private void PlaceDecorations()
	{
		_decorationCounts.Clear();
		for (int x = 0; x < dimensions.X; x++)
		{
			for (int z = 0; z < dimensions.Z; z++)
			{
				var globalBlockPosition = ChunkPosition * new Vector2I(dimensions.X, dimensions.Z) + new Vector2I(x, z);
				var groundHeight = _surfaceHeights[x, z];
				var decorations = GetDecorationsForPosition(globalBlockPosition);

				foreach (var deco in decorations)
				{
					if (deco == null)
					{
						continue;
					}

					var maxPerChunk = Math.Max(deco.MaxPerChunk, 1);
					var currentCount = _decorationCounts.TryGetValue(deco, out var count) ? count : 0;
					if (currentCount >= maxPerChunk)
					{
						continue;
					}

					var noiseX = globalBlockPosition.X * deco.NoiseScale + deco.SeedOffset * 13;
					var noiseZ = globalBlockPosition.Y * deco.NoiseScale + deco.SeedOffset * 37;
					var decorationFactor = (DecorationNoise ?? Noise)?.GetNoise2D(noiseX, noiseZ) ?? 0f;
					var placementChance = (decorationFactor + 1f) / 2f;

					if (placementChance > deco.Chance)
					{
						continue;
					}

					if (!CanPlaceDecoration(x, z, groundHeight, deco))
					{
						continue;
					}

					ApplyDecoration(x, z, groundHeight, deco);
					_decorationCounts[deco] = _decorationCounts.TryGetValue(deco, out var previousCount) ? previousCount + 1 : 1;
				}
			}
		}
	}

	private Decoration[] GetDecorationsForPosition(Vector2I globalBlockPosition)
	{
		var biome = GetBiomeForGlobalPosition(globalBlockPosition);
		if (biome == null)
		{
			return Array.Empty<Decoration>();
		}

		if (biome.Decorations == null || biome.Decorations.Length == 0)
		{
			if (biome.DecorationBlock != null)
			{
				return new Decoration[]
				{
					new Decoration
					{
						DecorationName = "LegacyDecoration",
						BlockType = biome.DecorationBlock,
						Chance = biome.DecorationChance,
						NoiseScale = 0.12f
					}
				};
			}
			return Array.Empty<Decoration>();
		}

		return biome.Decorations;
	}

	private Biome GetBiomeForGlobalPosition(Vector2I globalBlockPosition)
	{
		var biomeNoise = (BiomeNoise ?? Noise)?.GetNoise2D(globalBlockPosition.X * 0.08f, globalBlockPosition.Y * 0.08f) ?? 0f;
		var biomeIndex = (biomeNoise + 1f) / 2f * (BlockManager.Instance.Biomes?.Length ?? 0);
		var biomeFloor = Mathf.Clamp(Mathf.FloorToInt(biomeIndex), 0, (BlockManager.Instance.Biomes?.Length ?? 1) - 1);
		return BlockManager.Instance.Biomes != null && BlockManager.Instance.Biomes.Length > 0 ? BlockManager.Instance.Biomes[biomeFloor] : null;
	}

	private bool CanPlaceDecoration(int x, int z, int groundHeight, Decoration deco)
	{
		if (groundHeight < 0 || groundHeight + deco.Size.Y >= dimensions.Y)
		{
			return false;
		}

		if (groundHeight + 1 >= dimensions.Y || _blocks[x, groundHeight + 1, z] != BlockManager.Instance.Air)
		{
			return false;
		}

		for (int dx = 0; dx < deco.Size.X; dx++)
		{
			for (int dz = 0; dz < deco.Size.Z; dz++)
			{
				var targetX = x + dx;
				var targetZ = z + dz;
				if (targetX >= dimensions.X || targetZ >= dimensions.Z)
				{
					return false;
				}

				for (int dy = 0; dy < deco.Size.Y; dy++)
				{
					var targetY = groundHeight + 1 + dy;
					if (targetY >= dimensions.Y || _blocks[targetX, targetY, targetZ] != BlockManager.Instance.Air)
					{
						return false;
					}
				}
			}
		}

		return true;
	}

	private void ApplyDecoration(int x, int z, int groundHeight, Decoration deco)
	{
		if (deco.SceneTemplate != null)
		{
			var globalX = ChunkPosition.X * dimensions.X + x;
			var globalZ = ChunkPosition.Y * dimensions.Z + z;
			var instance = deco.SceneTemplate.Instantiate<Node3D>();
			instance.Name = deco.DecorationName;
			instance.GlobalPosition = new Vector3(globalX, groundHeight + 1, globalZ);
			AddChild(instance);
			_decorationInstances.Add(instance);
		}
		else if (deco.BlockType != null)
		{
			for (int dx = 0; dx < deco.Size.X; dx++)
			{
				for (int dy = 0; dy < deco.Size.Y; dy++)
				{
					for (int dz = 0; dz < deco.Size.Z; dz++)
					{
						var targetX = x + dx;
						var targetY = groundHeight + 1 + dy;
						var targetZ = z + dz;
						if (targetX < dimensions.X && targetY < dimensions.Y && targetZ < dimensions.Z)
						{
							_blocks[targetX, targetY, targetZ] = deco.BlockType;
						}
					}
				}
			}
		}
	}

	public void SetBlock(Vector3I blockPosition, Block block)
	{
		if (block == null)
		{
			throw new ArgumentNullException(nameof(block));
		}

		if (blockPosition.X < 0 || blockPosition.X >= dimensions.X ||
			blockPosition.Y < 0 || blockPosition.Y >= dimensions.Y ||
			blockPosition.Z < 0 || blockPosition.Z >= dimensions.Z)
		{
			throw new ArgumentOutOfRangeException(nameof(blockPosition), "Block position must be inside the chunk.");
		}

		_blocks[blockPosition.X, blockPosition.Y, blockPosition.Z] = block;
		_hasBeenModified = true;

		// Maintain an approximate _maxFilledY. If we add a block above current max, grow it.
		if (block != BlockManager.Instance.Air && blockPosition.Y > _maxFilledY)
		{
			_maxFilledY = blockPosition.Y;
		}
		else if (block == BlockManager.Instance.Air && blockPosition.Y == _maxFilledY)
		{
			// Mark for lazy recalculation on next Update to avoid immediate heavy scans.
			_needsMaxYRecalc = true;
		}

		// Defer mesh updates to avoid blocking the caller.
		CallDeferred(nameof(Update));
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

	public int GetSurfaceHeight(int x, int z)
	{
		if (x < 0 || x >= dimensions.X || z < 0 || z >= dimensions.Z)
		{
			return 0;
		}
		return _surfaceHeights[x, z];
	}

	public int[,,] GetBlockIDs()
	{
		int[,,] IDs = new int[dimensions.X, dimensions.Y, dimensions.Z];

		for (int x = 0; x < IDs.GetLength(0); x++)
		{
			for (int y = 0; y < IDs.GetLength(1); y++)
			{
				for (int z = 0; z < IDs.GetLength(2); z++)
				{
					var block = _blocks[x, y, z];
					IDs[x, y, z] = block != null ? block.Id : (BlockManager.Instance != null && BlockManager.Instance.Air != null ? BlockManager.Instance.Air.Id : -1);
				}
			}
		}

		return IDs;
	}

	public Block[,,] BlockIDsToBlocks(int[,,] ids)
	{
		if (ids == null)
		{
			return new Block[dimensions.X, dimensions.Y, dimensions.Z];
		}

		var blocks = new Block[ids.GetLength(0), ids.GetLength(1), ids.GetLength(2)];
		for (int x = 0; x < ids.GetLength(0); x++)
		{
			for (int y = 0; y < ids.GetLength(1); y++)
			{
				for (int z = 0; z < ids.GetLength(2); z++)
				{
					var id = ids[x, y, z];
					blocks[x, y, z] = BlockManager.Instance != null ? BlockManager.Instance.GetBlockById(id) ?? BlockManager.Instance.Air : null;
				}
			}
		}

		return blocks;
	}

} // Outer chunk class braces
