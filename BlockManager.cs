using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

[Tool]

public partial class BlockManager : Node
{
	[Export]
	public Block Air { get; set; }

	[Export]
	public Block Stone { get; set; }

	[Export]
	public Block Dirt { get; set; }

	[Export]
	public Block Grass { get; set; }

	[Export]
	public Block Water { get; set; }

	[Export]
	public Block Sand { get; set; }

	[Export]
	public Block Barrier { get; set; }

	[Export] 
	public Block Cactus { get; set; }

	[Export]
	public Block Leaves { get; set; }

	// Configure biome resources in the editor to drive terrain variation.
	[Export]
	public Biome[] Biomes { get; set; } = Array.Empty<Biome>();

	// Global multiplier for terrain height variation (1.0 = normal, 0.5 = flatter, 2.0 = more extreme).
	[Export]
	public float TerrainVariability { get; set; } = 1.0f;

	public Biome DefaultBiome => Biomes != null && Biomes.Length > 0 ? Biomes[0] : null;

	private readonly Dictionary<int, Block> _blocksById = new();
	private readonly Dictionary<Texture2D, Vector2I> _atlasLookup = new();

	private int _gridWidth = 4;
	private int _gridHeight;

	private Vector2I BlockTextureSize { get; } = new(16, 16);

	public Vector2 TextureAtlasSize { get; private set; }

	public static BlockManager Instance { get; private set; }

	public StandardMaterial3D ChunkMaterial { get; private set; }

	public StandardMaterial3D TransparentChunkMaterial { get; private set; }

	public void BuildBlockDictionary()
	{
		_blocksById.Clear();

		var blocks = new[] { Air, Stone, Dirt, Grass, Water, Sand, Barrier, Cactus, Leaves };
		foreach (var block in blocks)
		{
			if (block == null)
			{
				continue;
			}

			if (block.Id == 0 || block.Id < 0)
			{
				continue;
			}

			if (_blocksById.ContainsKey(block.Id))
			{
				GD.PushWarning($"Duplicate block Id '{block.Id}' in BlockManager. The later one will be used.");
			}

			_blocksById[block.Id] = block;
		}
	}

	public Block GetBlockById(int id)
	{
		return _blocksById.TryGetValue(id, out var block) ? block : null;
	}

	public override void _Ready()
	{
		Instance = this;
		BuildBlockDictionary();

		var blockTextures = new Block[] { Air, Stone, Dirt, Grass, Water, Sand, Barrier, Cactus, Leaves }
			.Concat(Biomes?.SelectMany(biome => biome.Blocks) ?? Array.Empty<Block>())
			.Where(block => block is not null)
			.SelectMany(block => block.Textures)
			.Where(texture => texture is not null)
			.Distinct()
			.ToArray();

		for (int i = 0; i < blockTextures.Length; i++)
		{
			var texture = blockTextures[i];
			_atlasLookup.Add(texture, new Vector2I(i % _gridWidth, Mathf.FloorToInt(i / _gridWidth)));
		}

		_gridHeight = Mathf.CeilToInt(blockTextures.Length / (float)_gridWidth);

		var image = Image.CreateEmpty(_gridWidth * BlockTextureSize.X, _gridHeight * BlockTextureSize.Y, false, Image.Format.Rgba8);

		for (var x = 0; x < _gridWidth; x++)
		{
			for (var y = 0; y < _gridHeight; y++)
			{
				var imgIndex = x + y * _gridWidth;

				if (imgIndex >= blockTextures.Length) continue;

				var currentImage = blockTextures[imgIndex].GetImage();
				currentImage.Convert(Image.Format.Rgba8);

				image.BlitRect(currentImage, new Rect2I(Vector2I.Zero, BlockTextureSize), new Vector2I(x, y) * BlockTextureSize);
			}
		}
		var textureAtlas = ImageTexture.CreateFromImage(image);

		ChunkMaterial = new()
		{
			AlbedoTexture = textureAtlas,
			TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
			Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor
		};

		TransparentChunkMaterial = new()
		{
			AlbedoTexture = textureAtlas,
			TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
			Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};

		TextureAtlasSize = new Vector2(_gridWidth, _gridHeight);

		GD.Print($"Done loading {blockTextures.Length} images to make {_gridWidth} x {_gridHeight} atlas");
	}

	public Vector2I GetTextureAtlasPosition(Texture2D texture)
	{
		if (texture == null || !_atlasLookup.ContainsKey(texture))
		{
			return Vector2I.Zero;
		}
		else
		{
			return _atlasLookup[texture];
		}
	}

	// Convert a normalized noise value (-1..1) into a biome index.
	// The biome array order determines terrain transitions in the world.
	public Biome GetBiomeForValue(float biomeValue)
	{
		if (Biomes == null || Biomes.Length == 0)
		{
			return null;
		}

		var index = Mathf.Clamp((int)((biomeValue + 1f) / 2f * Biomes.Length), 0, Biomes.Length - 1);
		return Biomes[index];
	}

}
