using Godot;

[Tool]
[GlobalClass]

public partial class Block : Resource
{
	[Export] public int Id { get; set; }

	[Export] public Texture2D Texture { get; set; }

	[Export] public Texture2D TopTexture { get; set; }

	[Export] public Texture2D BottomTexture { get; set; }

	// Empty uses a full cube; configured boxes are local to the block cell.
	[Export] public Godot.Collections.Array<Aabb> ShapeBoxes { get; set; } = new();

	[Export] public bool OverlapSideFacesAtCorners { get; set; } = false;

	[Export] public AudioStream BreakSound { get; set; }

	[Export] public AudioStream BreakingSound { get; set; }

	[Export] public AudioStream WalkSound { get; set; }

	[Export] public AudioStream PlaceSound { get; set; }

	[Export] public bool IsTransparent = false;

	private int StrengthRemaining { get; set; }

	public Texture2D[] Textures => new Texture2D[] { Texture, TopTexture, BottomTexture};
	public Block() {}
}
