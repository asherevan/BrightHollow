using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

[Tool]

public partial class ChunkManager : Node
{
	public static ChunkManager Instance { get; private set; }

	private Dictionary<Chunk, Vector2I> _chunkToPosition = new();
	private Dictionary<Vector2I, Chunk> _positionToChunk = new();

	private List<Chunk> _chunks;

	[Export] public PackedScene ChunkScene { get; set; }

	[Export] public int Seed { get; set; } = 0;
	[Export] public bool RandomizeSeed { get; set; } = true;

	[Export] public float CaveSize { get; set; } = 1.0f;
	[Export] public float CaveFrequency { get; set; } = 0.0125f;
	[Export] public float CaveThreshold { get; set; } = 0.25f;
	[Export] public float CaveSurfaceBias { get; set; } = 0.14f;
	[Export] public float CaveDeepBias { get; set; } = 0.08f;
	[Export] public int CaveEntranceMaxDepth { get; set; } = 4;
	[Export] public float CaveVerticalScale { get; set; } = 0.5f;

	public FastNoiseLite TerrainNoise { get; private set; }
	public FastNoiseLite BiomeNoise { get; private set; }
	public FastNoiseLite CaveNoise { get; private set; }
	public FastNoiseLite DecorationNoise { get; private set; }
	public FastNoiseLite StructureNoise { get; private set; }

	private int _computedSeed;
	private Dictionary<Vector2I, Node3D> _structureInstances = new();

	private int _width = 5;

	private Vector3 _playerPosition;
	private object _playerPositionLock = new();

	public override void _Ready()
	{
		Instance = this;

		InitializeNoise();

		_chunks = GetParent().GetChildren().Where(child => child is Chunk).Select(child => child as Chunk).ToList();

		for (int i = _chunks.Count; i < _width * _width; i++)
		{
			var chunk = ChunkScene.Instantiate<Chunk>();
			GetParent().CallDeferred(Node.MethodName.AddChild, chunk);
			_chunks.Add(chunk);
		}

		foreach (var chunk in _chunks)
		{
			chunk.Noise = TerrainNoise;
			chunk.BiomeNoise = BiomeNoise;
			chunk.CaveNoise = CaveNoise;
			chunk.DecorationNoise = DecorationNoise;
		}

		for (int x = 0; x < _width; x++)
		{
			for (int y = 0; y < _width; y++)
			{
				var index = (y * _width) + x;
				var halfwidth = Mathf.FloorToInt(_width / 2f);
				_chunks[index].SetChunkPosition(new Vector2I(x - halfwidth, y - halfwidth));
			}
		}

		if (!Engine.IsEditorHint())
		{
			new Thread(new ThreadStart(ThreadProcess)).Start();
		}
	}

	public void UpdateChunkPosition(Chunk chunk, Vector2I currentPosition, Vector2I previousPosition)
	{
		if (_positionToChunk.TryGetValue(previousPosition, out var chunkAtPosition) && chunkAtPosition == chunk)
		{
			_positionToChunk.Remove(previousPosition);
		}

		_chunkToPosition[chunk] = currentPosition;
		_positionToChunk[currentPosition] = chunk;
	}

	private void InitializeNoise()
	{
		_computedSeed = Seed;
		if (_computedSeed == 0 && RandomizeSeed)
		{
			_computedSeed = (int)GD.Randi();
		}

		if (_computedSeed == 0)
		{
			_computedSeed = 1;
		}

		TerrainNoise = CreateNoise(_computedSeed + 1000, 0.02f);
		BiomeNoise = CreateNoise(_computedSeed + 2000, 0.008f);
		// Use a lower-frequency, fractal, domain-warped noise for larger, connected caves.
		var caveFrequency = CaveFrequency / Mathf.Max(CaveSize, 0.01f);
		CaveNoise = CreateCaveNoise(_computedSeed + 3000, caveFrequency);
		DecorationNoise = CreateNoise(_computedSeed + 4000, 0.12f);
		StructureNoise = CreateNoise(_computedSeed + 5000, 0.02f);

		GD.Seed((ulong)_computedSeed);
	}

	private FastNoiseLite CreateNoise(int seed, float frequency)
	{
		var noise = new FastNoiseLite();
		noise.Seed = seed;
		noise.NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex;
		noise.Frequency = frequency;
		return noise;
	}

	private FastNoiseLite CreateCaveNoise(int seed, float frequency)
	{
		var noise = CreateNoise(seed, frequency);
		noise.FractalType = FastNoiseLite.FractalTypeEnum.Fbm;
		noise.FractalOctaves = 4;
		noise.FractalGain = 0.5f;
		noise.FractalLacunarity = 2.0f;
		noise.DomainWarpEnabled = true;
		noise.DomainWarpType = FastNoiseLite.DomainWarpTypeEnum.Simplex;
		noise.DomainWarpAmplitude = 0.7f;
		return noise;
	}

	public void EnsureStructureForChunk(Chunk chunk)
	{
		if (chunk == null)
		{
			return;
		}

		if (_structureInstances.ContainsKey(chunk.ChunkPosition))
		{
			return;
		}

		var sampleX = chunk.ChunkPosition.X * Chunk.dimensions.X + Chunk.dimensions.X / 2;
		var sampleZ = chunk.ChunkPosition.Y * Chunk.dimensions.Z + Chunk.dimensions.Z / 2;
		var biomeNoise = BiomeNoise?.GetNoise2D(sampleX * 0.08f, sampleZ * 0.08f) ?? 0f;
		var biomeIndex = Mathf.Clamp((int)((biomeNoise + 1f) / 2f * (BlockManager.Instance.Biomes?.Length ?? 0)), 0, (BlockManager.Instance.Biomes?.Length ?? 1) - 1);
		var biome = BlockManager.Instance.Biomes != null && BlockManager.Instance.Biomes.Length > 0 ? BlockManager.Instance.Biomes[biomeIndex] : null;

		if (biome == null || biome.StructureTemplate == null || biome.StructureChance <= 0f)
		{
			return;
		}

		var structureNoise = StructureNoise?.GetNoise2D(chunk.ChunkPosition.X, chunk.ChunkPosition.Y) ?? -1f;
		var placementChance = (structureNoise + 1f) / 2f;
		if (placementChance > biome.StructureChance)
		{
			return;
		}

		var localX = Chunk.dimensions.X / 2;
		var localZ = Chunk.dimensions.Z / 2;
		var surfaceY = chunk.GetSurfaceHeight(localX, localZ);
		var globalX = chunk.ChunkPosition.X * Chunk.dimensions.X + localX;
		var globalZ = chunk.ChunkPosition.Y * Chunk.dimensions.Z + localZ;

		var instance = biome.StructureTemplate.Instantiate<Node3D>();
		instance.GlobalPosition = new Vector3(globalX, surfaceY + 1, globalZ);
		GetParent().AddChild(instance);
		_structureInstances[chunk.ChunkPosition] = instance;
	}

	public void SetBlock(Vector3I globalPosition, Block block)
	{
		var chunkTilePosition = new Vector2I(Mathf.FloorToInt(globalPosition.X / (float)Chunk.dimensions.X), Mathf.FloorToInt(globalPosition.Z / (float)Chunk.dimensions.Z));
		lock (_positionToChunk)
		{
			if (_positionToChunk.TryGetValue(chunkTilePosition, out var chunk))
			{
				var localPosition = new Vector3I(
					globalPosition.X - chunk.ChunkPosition.X * Chunk.dimensions.X,
					globalPosition.Y,
					globalPosition.Z - chunk.ChunkPosition.Y * Chunk.dimensions.Z);
				chunk.SetBlock(localPosition, block);
			}
		}
	}

	public Block GetBlockAtGlobalPosition(Vector3I globalPosition)
	{
		var chunkTilePosition = new Vector2I(Mathf.FloorToInt(globalPosition.X / (float)Chunk.dimensions.X), Mathf.FloorToInt(globalPosition.Z / (float)Chunk.dimensions.Z));
		lock (_positionToChunk)
		{
			if (_positionToChunk.TryGetValue(chunkTilePosition, out var chunk))
			{
				var localPosition = new Vector3I(
					globalPosition.X - chunk.ChunkPosition.X * Chunk.dimensions.X,
					globalPosition.Y,
					globalPosition.Z - chunk.ChunkPosition.Y * Chunk.dimensions.Z);
				var block = chunk.GetBlock(localPosition);
				return block ?? BlockManager.Instance.Air;
			}
		}

		return BlockManager.Instance.Air;
	}

    public override void _PhysicsProcess(double delta)
    {
		if (!Engine.IsEditorHint())
		{
        	lock (_playerPositionLock)
			{
				_playerPosition = Player.Instance.GlobalPosition;
			}
		}
    }

	private void ThreadProcess()
	{
		while (IsInstanceValid(this))
		{
			int playerChunkX, playerChunkZ;
			lock(_playerPositionLock)
			{
				playerChunkX = Mathf.FloorToInt(_playerPosition.X / Chunk.dimensions.X);
				playerChunkZ = Mathf.FloorToInt(_playerPosition.Z / Chunk.dimensions.Z);
			}

			foreach (var chunk in _chunks)
			{
				var chunkPosition = _chunkToPosition[chunk];

				var chunkX = chunkPosition.X;
				var chunkZ = chunkPosition.Y;

				var newChunkX = (int)(Mathf.PosMod(chunkX - playerChunkX + _width / 2, _width) + playerChunkX - _width / 2);
				var newChunkZ = (int)(Mathf.PosMod(chunkZ - playerChunkZ + _width / 2, _width) + playerChunkZ - _width / 2);

				if (newChunkX != chunkX || newChunkZ != chunkZ)
				{
					if (_structureInstances.TryGetValue(chunkPosition, out var oldStructure))
    				{
    				    if (IsInstanceValid(oldStructure))
    				    {
    				        oldStructure.CallDeferred(Node.MethodName.QueueFree);
    				    }
    				    _structureInstances.Remove(chunkPosition);
    				}
					
					lock(_positionToChunk)
					{
						if (_positionToChunk.ContainsKey(chunkPosition))
						{
							_positionToChunk.Remove(chunkPosition);
						}

						var newPosition = new Vector2I(newChunkX, newChunkZ);

						_chunkToPosition[chunk] = newPosition;
						_positionToChunk[newPosition] = chunk;

						chunk.CallDeferred(nameof(Chunk.SetChunkPosition), newPosition);
					}

					Thread.Sleep(100);
				}
			}

			Thread.Sleep(100);
		}
	}

	public int GetBlockHeightAtPosition(Vector3I position)
	{
		Vector2I pos = new Vector2I(position.X, position.Y);
		Chunk chunk = _positionToChunk[pos];
		int height = chunk._surfaceHeights[pos.X, pos.Y];

		return height;
	}
}
