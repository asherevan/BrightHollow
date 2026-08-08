using Godot;

[Tool]
[GlobalClass]

public partial class Block : Resource
{
	[Export] public string Id { get; set; }

	[Export] public Texture2D Texture { get; set; }

	[Export] public Texture2D TopTexture { get; set; }

	[Export] public Texture2D BottomTexture { get; set; }

	[Export] public AudioStream BreakSound { get; set; }

	[Export] public AudioStream BreakingSound { get; set; }

	[Export] public AudioStream WalkSound { get; set; }

	[Export] public AudioStream PlaceSound { get; set; }

	private int StrengthRemaining { get; set; }

	public Texture2D[] Textures => new Texture2D[] { Texture, TopTexture, BottomTexture};
	public Block() {}
}
