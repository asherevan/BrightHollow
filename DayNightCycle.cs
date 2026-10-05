using Godot;
using System;

public partial class DayNightCycle : DirectionalLight3D
{
	private const float DayDurationSeconds = 20.0f * 60.0f; // 20 minutes

	// Color definitions for Day and Night
	private readonly Color _dayTopColor = new Color("#4a8ff0");
	private readonly Color _dayHorizonColor = new Color("#a1c6ff");

	private readonly Color _nightTopColor = new Color("#020208");
	private readonly Color _nightHorizonColor = new Color("#050515");

	private WorldEnvironment _worldEnv;
	private float _sunAngle = 0.0f;
	public float SunAngle => _sunAngle;

	public override void _Ready()
	{
		_sunAngle = Rotation.X; //
		if (ChunkSaver.LoadWorldTime(ChunkManager.SelectedWorldName) is float savedTime)
		{
			_sunAngle = Mathf.PosMod(savedTime, Mathf.Tau);
			Rotation = new Vector3(_sunAngle, Rotation.Y, Rotation.Z);
		}

		// Try to automatically find the WorldEnvironment node in the scene tree
		_worldEnv = GetTree().Root.FindChild("WorldEnvironment", true, false) as WorldEnvironment;

		if (_worldEnv == null)
		{
			GD.PrintErr("DayNightCycle Warning: Could not find a 'WorldEnvironment' node in the scene. Sky colors will not animate.");
		}
	}

	public override void _Process(double delta)
	{
		// 1. Your original angle calculation and rotation
		_sunAngle = Mathf.PosMod(_sunAngle + (float)delta * Mathf.Tau / DayDurationSeconds, Mathf.Tau); //
		Rotation = new Vector3(_sunAngle, Rotation.Y, Rotation.Z); //

		// 2. Animate the sky if the WorldEnvironment exists
		if (_worldEnv?.Environment?.Sky?.SkyMaterial is ProceduralSkyMaterial skyMat)
		{
			// Calculate how high the sun vector points (-1.0 is midnight, 1.0 is noon)
			Vector3 sunDirection = GlobalTransform.Basis.Z;
			float sunHeight = sunDirection.Y;

			// Smoothly map the height into a 0.0 (night) to 1.0 (day) weight
			// The -0.2 to 0.2 creates a smooth sunset transition zone right at the horizon
			float blendWeight = Mathf.Remap(sunHeight, -0.2f, 0.2f, 0.0f, 1.0f);
			blendWeight = Mathf.Clamp(blendWeight, 0.0f, 1.0f);

			// Interpolate the sky and horizon colors
			skyMat.SkyTopColor = _nightTopColor.Lerp(_dayTopColor, blendWeight);
			skyMat.SkyHorizonColor = _nightHorizonColor.Lerp(_dayHorizonColor, blendWeight);
			skyMat.GroundHorizonColor = _nightHorizonColor.Lerp(_dayHorizonColor, blendWeight);
		}
	}
}
