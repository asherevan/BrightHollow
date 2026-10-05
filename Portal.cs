using Godot;
using System;

public partial class Portal : MeshInstance3D // Root node is Node3D
{
	[Export] public string VoxelGameScenePath = "res://Level.tscn";
	[Export] public string WorldName = "DefaultWorld";

	private StandardMaterial3D _mat1;
	private StandardMaterial3D _mat2;
	private StandardMaterial3D _mat3;
	private float _timePassed = 0.0f;
	private bool _playerInsidePortal;
	private int _portalAttempt;

	public override void _Ready()
	{
		// 1. Fetch materials using the exact nested hierarchy path from your image
		_mat1 = GetNode<MeshInstance3D>("PortalTrigger/PortalGlass/Layer1").GetActiveMaterial(0) as StandardMaterial3D;
		_mat2 = GetNode<MeshInstance3D>("PortalTrigger/PortalGlass/Layer2").GetActiveMaterial(0) as StandardMaterial3D;
		_mat3 = GetNode<MeshInstance3D>("PortalTrigger/PortalGlass/Layer3").GetActiveMaterial(0) as StandardMaterial3D;

		// 1. Find out how many block materials this object has
		int surfaceCount = GetSurfaceOverrideMaterialCount();

		for (int i = 0; i < surfaceCount; i++)
		{
			// 2. Grab the material for this specific block surface
			Material activeMat = GetActiveMaterial(i);

			// 3. Check if it's a standard 3D material
			if (activeMat is StandardMaterial3D standardMat)
			{
				// 4. Force Godot to render it with crisp Nearest-Neighbor filtering
				standardMat.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
				
				// 5. Apply the fixed material back onto the block surface
				SetSurfaceOverrideMaterial(i, standardMat);
			}
		}

		// 2. Get our newly converted Area3D detector node and hook into its signal
		var triggerArea = GetNode<Area3D>("PortalTrigger");
		triggerArea.BodyEntered += OnPortalCrossed;
		triggerArea.BodyExited += OnPortalLeft;
	}

	public override void _Process(double delta)
	{
		// Keep your green wavy texture scrolling alive safely
		_timePassed += (float)delta;

		if (_mat1 != null) _mat1.Uv1Offset = new Vector3(_timePassed * 0.05f, _timePassed * 0.05f, 0);
		if (_mat2 != null) _mat2.Uv1Offset = new Vector3(_timePassed * -0.1f, 0, 0);
		if (_mat3 != null) _mat3.Uv1Offset = new Vector3(0, _timePassed * -0.07f, 0);
	}

	private async void OnPortalCrossed(Node3D body)
	{
		// Verify it's your playable character script
		if (body is Player player)
		{
			// Kick off the light-speed warp shader sequence on the player canvas
			_playerInsidePortal = true;
			int attempt = ++_portalAttempt;
			await player.TriggerWarpSequence();

			if (!_playerInsidePortal || attempt != _portalAttempt)
				return;

			if (string.IsNullOrWhiteSpace(WorldName))
			{
				GD.PushError($"Portal '{Name}' has no destination world name.");
				return;
			}

			var chunkManager = ChunkManager.Instance;
			if (chunkManager != null && GodotObject.IsInstanceValid(chunkManager))
			{
				chunkManager.SaveChunks();
			}
			ChunkManager.SelectedWorldName = WorldName;

			var error = GetTree().ChangeSceneToFile(VoxelGameScenePath);
			if (error != Error.Ok)
			{
				GD.PushError($"Portal '{Name}' failed to load scene '{VoxelGameScenePath}': {error}");
			}
		}
	}

	private async void OnPortalLeft(Node3D body)
	{
		if (body is Player player)
		{
			_playerInsidePortal = false;
			_portalAttempt++;
			await player.FadeWarpSequence();
		}
	}
}
