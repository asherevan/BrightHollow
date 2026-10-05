using Godot;
using System;
using System.Threading.Tasks;

[Tool]

public partial class Player : CharacterBody3D
{
	private ShaderMaterial _warpMaterial;
	private Tween _warpTween;

	[Export] public Node3D Head { get; set; }

	[Export] public Camera3D Camera { get; set; }

	[Export] public RayCast3D RayCast { get; set; }

	[Export] public MeshInstance3D BlockHighlight { get; set; }

	[Export] private float _mouseSensitivity = 0.3f;
	[Export] private float _movementSpeed = 4.3f;
	[Export] private float _jumpVelocity = 5f;
	[Export] private float _groundAcceleration = 45f;
	[Export] private float _airAcceleration = 22.5f;
	[Export] private float _groundDeceleration = 15f;
	[Export] private float _airDeceleration = 4f;

	[Export] private bool _isInLobby = false;

	private float _cameraXRotation;

	private float _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();

	private float _sprintMultiplier = 1.5f;

	private float _sneakMultiplier = 0.6f;
	private float _walkSoundTimer = 0f;
	private float _walkSoundInterval = 0.35f; // Play walk sound every 0.35 seconds when moving
	private float _sprintSoundInterval = 0.25f; // Play walk sound every 0.2 seconds when sprinting
	private bool _wasOnFloor = true;
	private bool _jumpHeld;

	private float currentSpeed;

	[Export] private float EdgeDetectionOffset = 0.25f; 
    [Export] private float DownwardCheckDistance = 0.5f;

	private int Health = 20;

	private bool _isSpawning = true;

	[Export] int MaxHealth = 20;

	[ExportGroup("Fall Damage")]
	[Export] private float _safeFallSpeed = 12f;      // Maximum speed you can fall without taking damage (blocks/sec)
	[Export] private float _damageVelocityRatio = 2f; // How much damage is taken per unit of speed over the safe limit

	[ExportGroup("Health UI")]
	[Export] public Texture2D FullHeartTexture { get; set; }
	[Export] public Texture2D EmptyHeartTexture { get; set; }

	[Export] public Texture2D HalfHeartTexture { get; set; }
	
	// Direct path hookup to the container containing your 10 TextureRects
	[Export] public HBoxContainer HeartsContainer { get; set; }

	// A list to store the 10 TextureRect node links for blazing-fast access
	private Godot.Collections.Array<TextureRect> _heartRects = new Godot.Collections.Array<TextureRect>();


	private float _previousVerticalVelocity = 0f;
	
	private CanvasLayer _pauseMenu;

	public static Player Instance { get; private set; }

	public override async void _Ready()
	{
		Instance = this;
		Velocity = Vector3.Zero;

		if (!_isInLobby)
		{
			var savedPosition = ChunkSaver.LoadPlayerPosition(ChunkManager.SelectedWorldName);
			if (savedPosition.HasValue)
			{
				GlobalPosition = savedPosition.Value;
				Velocity = Vector3.Zero;
			}
		}

		Input.MouseMode = Input.MouseModeEnum.Captured;
		if (Camera != null)
		{
			Camera.Current = true;
		}

		// Initialize floor state for landing detection
		_wasOnFloor = IsOnFloor();
		
		_pauseMenu = null;
		if (HasNode("%PauseMenuCanvas"))
		{
			_pauseMenu = GetNode<CanvasLayer>("%PauseMenuCanvas");
		}

		if (HeartsContainer != null)
		{
			// Read all children from the HBoxContainer and save them if they are TextureRects
			foreach (Node child in HeartsContainer.GetChildren())
			{
				if (child is TextureRect rect)
				{
					_heartRects.Add(rect);
				}
			}
		}
		else
		{
			if (!_isInLobby)
			{
				GD.PrintErr("[PlayerUI] HeartsContainer is not assigned in the Inspector!");
			}
		}

		// Cache the shader material reference safely on start up
		var colorrect = GetNode<ColorRect>("TransitionLayer/ColorRect");
		_warpMaterial = colorrect.Material as ShaderMaterial;

		// Update to initial health (20) on game startup
		SetHealth(Health);

		SetSpawningFalse();

		await ClearWarpSequence();
	}

	public override void _Input(InputEvent @event)
	{
		if (@event is InputEventMouseMotion)
		{
			var mouseMotion = @event as InputEventMouseMotion;
			var deltaX = mouseMotion.Relative.Y * _mouseSensitivity;
			var deltaY = -mouseMotion.Relative.X * _mouseSensitivity;

			Head.RotateY(Mathf.DegToRad(deltaY));
			if (_cameraXRotation + deltaX > -90 && _cameraXRotation + deltaX < 90)
			{
				Camera.RotateX(Mathf.DegToRad(-deltaX));
				_cameraXRotation += deltaX;
			}
		}
		else if (@event.IsPressed() && @event.IsAction("Jump"))
		{
			_jumpHeld = Input.IsActionPressed("Jump");
		}
		else if (@event.IsReleased() && @event.IsAction("Jump"))
		{
			_jumpHeld = false;
		}
	}

	public override void _Process(double delta)
	{
		if (_isInLobby)
		{
			if (BlockHighlight != null)
			{
				BlockHighlight.Visible = false;
			}
			return;
		}

		if (RayCast == null)
		{
			return;
		}

		Chunk chunk = null;
		bool hasChunkHit = false;
		if (RayCast.IsColliding() && RayCast.GetCollider() is Chunk hitChunk)
		{
			chunk = hitChunk;
			hasChunkHit = true;
		}

		if (BlockHighlight != null)
		{
			BlockHighlight.Visible = hasChunkHit;
		}

		if (!hasChunkHit)
		{
			return;
		}

		var blockPosition = RayCast.GetCollisionPoint() - 0.5f * RayCast.GetCollisionNormal();
		var intBlockPosition = new Vector3I(Mathf.FloorToInt(blockPosition.X), Mathf.FloorToInt(blockPosition.Y), Mathf.FloorToInt(blockPosition.Z));

		if (BlockHighlight != null)
		{
			BlockHighlight.GlobalPosition = intBlockPosition + new Vector3(0.5f, 0.5f, 0.5f);
		}

		if (Input.IsActionJustPressed("Break"))
		{
			var localBlockPosition = new Vector3I(
				intBlockPosition.X - chunk.ChunkPosition.X * Chunk.dimensions.X,
				intBlockPosition.Y,
				intBlockPosition.Z - chunk.ChunkPosition.Y * Chunk.dimensions.Z);
			var blockToBreak = chunk.GetBlock(localBlockPosition);
			if (blockToBreak != null && blockToBreak != BlockManager.Instance.Air && AudioManager.Instance != null)
			{
				AudioManager.Instance.PlayBlockSound(blockToBreak, "break", intBlockPosition + new Vector3(0.5f, 0.5f, 0.5f));
			}
			if (blockToBreak != BlockManager.Instance.Barrier) // Prevent breaking the bedrock layer.
			{
				chunk.SetBlock(localBlockPosition, BlockManager.Instance.Air);
			}
			chunk._hasBeenModified = true;
		}
		
		if (Input.IsActionJustPressed("Place"))
		{
			Vector3 playerPosition = new Vector3(Mathf.FloorToInt(this.GlobalPosition.X), Mathf.FloorToInt(this.GlobalPosition.Y), Mathf.FloorToInt(this.GlobalPosition.Z));
			var placePosition = (Vector3I)(intBlockPosition + RayCast.GetCollisionNormal());

			if (playerPosition == placePosition || playerPosition == placePosition + new Vector3(0, -1, 0))
			{
				return; // Prevent placing a block in the same position as the player.
			}
			ChunkManager.Instance.SetBlock(placePosition, BlockManager.Instance.Leaves);
			if (BlockManager.Instance.Leaves != null && AudioManager.Instance != null)
			{
				AudioManager.Instance.PlayBlockSound(BlockManager.Instance.Leaves, "place", placePosition + new Vector3(0.5f, 0.5f, 0.5f));
			}
		}
		chunk._hasBeenModified = true;
	}

	public override void _PhysicsProcess(double delta)
	{
		var velocity = Velocity;

		if (!IsOnFloor())
		{
			velocity.Y -= _gravity * (float)delta;
		}

		if (_jumpHeld && IsOnFloor())
		{
			velocity.Y = _jumpVelocity;
			_jumpHeld = false;
		}

		_previousVerticalVelocity = velocity.Y;

		var inputDirection = Input.GetVector("Left", "Right", "Back", "Forward").Normalized();

		var direction = Vector3.Zero;

		bool isSprinting = Input.IsActionPressed("Sprint");
		bool isSneaking = Input.IsActionPressed("Sneak") && IsOnFloor();

		if (isSprinting) {
			currentSpeed = _movementSpeed * _sprintMultiplier;
		}
		else if (isSneaking) {
			currentSpeed = _movementSpeed * _sneakMultiplier;
		}
		else {
			currentSpeed = _movementSpeed;
		}

		if (inputDirection != Vector2.Zero)
		{
			direction += inputDirection.X * Head.GlobalBasis.X;
			direction += inputDirection.Y * -Head.GlobalBasis.Z;
			direction = direction.Normalized();
		}

		var horizontalVelocity = new Vector3(velocity.X, 0, velocity.Z);
		var targetVelocity = direction == Vector3.Zero ? Vector3.Zero : direction * currentSpeed;
		var accel = IsOnFloor() ? _groundAcceleration : _airAcceleration;

		horizontalVelocity = horizontalVelocity.MoveToward(targetVelocity, accel * (float)delta);

		if (targetVelocity == Vector3.Zero)
		{
			var deceleration = IsOnFloor() ? _groundDeceleration : _airDeceleration;
			horizontalVelocity = horizontalVelocity.MoveToward(Vector3.Zero, deceleration * (float)delta);
		}

		velocity.X = horizontalVelocity.X;
		velocity.Z = horizontalVelocity.Z;

		if (isSneaking)
		{
			// Pass horizontalVelocity as a reference variable so the edge sensor can halt the internal MoveToward memory
			velocity = PreventLedgeFall(velocity, (float)delta, ref horizontalVelocity);
		}


		Velocity = velocity;
		MoveAndSlide();

		// Detect landing: if we were not on the floor but now are, play immediate walk/land sound
		if (!_wasOnFloor && IsOnFloor())
		{
			CheckFallDamage();
			PlayWalkSound();
			_walkSoundTimer = 0f;
			//if (_isSpawning) GetTree().CreateTimer(1.0f).Timeout += SetSpawningFalse; // Delay it slightly because otherwise it respawns you forever.
		}

		_wasOnFloor = IsOnFloor();

		// Play walk sound while moving on the ground.
		if (IsOnFloor() && (Mathf.Abs(velocity.X) > 0.1f || Mathf.Abs(velocity.Z) > 0.1f))
		{
			var currentInterval = isSprinting ? _sprintSoundInterval : _walkSoundInterval;
			_walkSoundTimer += (float)delta;
			if (_walkSoundTimer >= currentInterval)
			{
				_walkSoundTimer = 0f;
				PlayWalkSound();
			}
		}
		else
		{
			_walkSoundTimer = 0f;
		}
	}

	private void PlayWalkSound()
	{
		if (_isInLobby)
		{
			return;
		}

		var spaceState = GetWorld3D().DirectSpaceState;
		var query = PhysicsRayQueryParameters3D.Create(GlobalPosition, GlobalPosition + Vector3.Down * 2f);
		var result = spaceState.IntersectRay(query);

		if (result.Count == 0)
		{
			return;
		}

		var collider = result["collider"].As<GodotObject>();
		if (collider is not Chunk chunk)
		{
			return;
		}

		var blockPosition = result["position"].AsVector3() + Vector3.Down * 0.5f;
		var intBlockPosition = new Vector3I(Mathf.FloorToInt(blockPosition.X), Mathf.FloorToInt(blockPosition.Y), Mathf.FloorToInt(blockPosition.Z));

		var localBlockPosition = new Vector3I(
			intBlockPosition.X - chunk.ChunkPosition.X * Chunk.dimensions.X,
			intBlockPosition.Y,
			intBlockPosition.Z - chunk.ChunkPosition.Y * Chunk.dimensions.Z);
		var block = chunk.GetBlock(localBlockPosition);

		if (block != null && block != BlockManager.Instance.Air && AudioManager.Instance != null)
		{
			AudioManager.Instance.PlayBlockSound(block, "walk", GlobalPosition);
		}
	}

	private void CheckFallDamage()
	{
		if (_isSpawning) return; // So that the player is not damaged when the game loads and it drops them from the build height

		float fallSpeed = Mathf.Abs(_previousVerticalVelocity);

		if (fallSpeed > _safeFallSpeed)
		{
			float excessSpeed = fallSpeed - _safeFallSpeed;

			int damageToTake = Mathf.FloorToInt(excessSpeed * _damageVelocityRatio);

			if (damageToTake > 0)
			{
				TakeDamage(damageToTake);
			}
		}
	}

	public void TakeDamage(int amount)
	{
		SetHealth(Health - amount);

		if (Health <= 0) {
			SetHealth(20);
			_isSpawning = true;

			Velocity = Vector3.Zero;
			_previousVerticalVelocity = 0f;

			// 3. Teleport the player safely
			GlobalPosition = new Vector3(0, 512, 0);

			// 4. Force Godot's physics solver to clear its internal history cache
			// This prevents MoveAndSlide() from conflicting with the manual position change.
			ResetPhysicsInterpolation();

			SetSpawningFalse();
		}
	}

	public void SetHealth(int health)
	{
		// Clamp health to make sure it doesn't fall below zero or go above twenty max points
		Health = Mathf.Clamp(health, 0, 20);

		// If the Ready array cache hasn't loaded yet, escape early to prevent errors
		if (_heartRects.Count == 0) return;

		for (int i = 0; i < _heartRects.Count; i++)
		{
			// Each heart slot handles 2 HP points:
			// Slot 0 checks for 2 HP, Slot 1 checks for 4 HP, Slot 2 checks for 6 HP...
			int heartValueThreshold = (i + 1) * 2;

			if (Health >= heartValueThreshold)
			{
				// Player health meets or exceeds this container's threshold -> Full Heart
				_heartRects[i].Texture = FullHeartTexture;
			}
			else if (Health == heartValueThreshold - 1)
			{
				_heartRects[i].Texture = HalfHeartTexture;
			}
			else
			{
				// Player health is below this container's threshold value -> Empty Heart
				_heartRects[i].Texture = EmptyHeartTexture;
			}
		}
	}
	private async void SetSpawningFalse()
	{
		await Task.Delay(15000);

		_isSpawning = false;
	}

	public async Task TriggerWarpSequence()
	{
		// Disable normal player movement inputs here so they stop running
		// Input.MouseMode = Input.MouseModeEnum.Visible; // Optionally unlock mouse

		// Use a Godot Tween to animate the warp_intensity from 0.0 to 1.0 over 3 seconds
		_warpTween?.Kill();
		Tween tween = CreateTween();
		_warpTween = tween;
		tween.TweenProperty(_warpMaterial, "shader_parameter/warp_intensity", 1.0f, 3.0f)
			 .SetTrans(Tween.TransitionType.Expo)
			 .SetEase(Tween.EaseType.In);

		while (tween.IsRunning())
		{
			await ToSignal(GetTree(), "process_frame");
		}
	}

	public async Task FadeWarpSequence()
	{
		_warpTween?.Kill();

		if (_warpMaterial == null)
			return;

		Tween tween = CreateTween();
		_warpTween = tween;
		tween.TweenProperty(_warpMaterial, "shader_parameter/warp_intensity", 0.0f, 0.5f)
			 .SetTrans(Tween.TransitionType.Sine)
			 .SetEase(Tween.EaseType.InOut);
		while (tween.IsRunning())
		{
			await ToSignal(GetTree(), "process_frame");
		}
	}

	public async Task FadeToScene(string scenePath)
	{
		if (_warpMaterial != null)
		{
			_warpMaterial.SetShaderParameter("shader_parameter/warp_intensity", 5.0f);
			Tween tween = CreateTween();
			tween.TweenProperty(_warpMaterial, "shader_parameter/warp_intensity", 0.0f, 0.5f)
				 .SetTrans(Tween.TransitionType.Sine)
				 .SetEase(Tween.EaseType.InOut);
			await ToSignal(tween, "finished");
		}
		else
		{
			await Task.Delay(200);
		}

		if (IsInsideTree())
		{
			GetTree().ChangeSceneToFile(scenePath);
		}
	}
	
	public async Task ClearWarpSequence()
	{
		// 1. Force the screen to remain completely black initially while chunks generate
		if (_warpMaterial != null)
		{
			_warpMaterial.SetShaderParameter("shader_parameter/warp_intensity", 5.0f);
		}

		// 2. Introduce a quick 0.5 second safety delay to let the engine render the baseline ground mesh
		await Task.Delay(500);

		// 3. Smoothly run the tween backwards from 1.0 down to 0.0 to fade vision back in
		if (_warpMaterial != null)
		{
			Tween tween = CreateTween();
			tween.TweenProperty(_warpMaterial, "shader_parameter/warp_intensity", 0.0f, 1.2f)
				 .SetTrans(Tween.TransitionType.Quad)
				 .SetEase(Tween.EaseType.Out);

			await ToSignal(tween, "finished");
		}
	}

	private Vector3 PreventLedgeFall(Vector3 currentVelocity, float delta, ref Vector3 horizontalPhysicsVelocity)
	{
		if (Mathf.IsZeroApprox(currentVelocity.X) && Mathf.IsZeroApprox(currentVelocity.Z))
		{
			return currentVelocity;
		}

		Vector3 modifiedVelocity = currentVelocity;

		// Prepare parameters for Godot's low-level physics body motion tester
		var physicsTestParameters = new PhysicsTestMotionParameters3D();
		physicsTestParameters.From = GlobalTransform; // Match our capsule size, shape, and rotation

		// --- 1. EVALUATE THE X-AXIS SEPARATELY ---
		if (!Mathf.IsZeroApprox(currentVelocity.X))
		{
			float dirX = Mathf.Sign(currentVelocity.X);
			// Predict our future X position including the edge buffer offset
			Vector3 testStepX = new Vector3(currentVelocity.X * delta + (dirX * EdgeDetectionOffset), 0, 0);

			// Check if we would hit a wall or obstacle on X first
			physicsTestParameters.Motion = testStepX;
			bool hitWallX = PhysicsServer3D.BodyTestMotion(GetRid(), physicsTestParameters);

			if (!hitWallX)
			{
				// Teleport our virtual physics tester directly to the future horizontal position
				Transform3D futureTransformX = GlobalTransform;
				futureTransformX.Origin += testStepX;

				var groundTestParameters = new PhysicsTestMotionParameters3D();
				groundTestParameters.From = futureTransformX;
				groundTestParameters.Motion = Vector3.Down * DownwardCheckDistance; // Force a strict vertical drop-down

				// If dropping straight down from our future position hits absolutely nothing -> LEDGE!
				bool foundGroundX = PhysicsServer3D.BodyTestMotion(GetRid(), groundTestParameters);
				if (!foundGroundX)
				{
					modifiedVelocity.X = 0f;
					horizontalPhysicsVelocity.X = 0f;
				}
			}
		}

		// --- 2. EVALUATE THE Z-AXIS SEPARATELY ---
		if (!Mathf.IsZeroApprox(currentVelocity.Z))
		{
			float dirZ = Mathf.Sign(currentVelocity.Z);
			Vector3 testStepZ = new Vector3(0, 0, currentVelocity.Z * delta + (dirZ * EdgeDetectionOffset));

			physicsTestParameters.Motion = testStepZ;
			bool hitWallZ = PhysicsServer3D.BodyTestMotion(GetRid(), physicsTestParameters);

			if (!hitWallZ)
			{
				Transform3D futureTransformZ = GlobalTransform;
				futureTransformZ.Origin += testStepZ;

				var groundTestParameters = new PhysicsTestMotionParameters3D();
				groundTestParameters.From = futureTransformZ;
				groundTestParameters.Motion = Vector3.Down * DownwardCheckDistance;

				bool foundGroundZ = PhysicsServer3D.BodyTestMotion(GetRid(), groundTestParameters);
				if (!foundGroundZ)
				{
					modifiedVelocity.Z = 0f;
					horizontalPhysicsVelocity.Z = 0f;
				}
			}
		}

		return modifiedVelocity;
	}
}