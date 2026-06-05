using Godot;
using System;

[Tool]

public partial class Player : CharacterBody3D
{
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

	private float _cameraXRotation;

	private float _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();

	private float _sprintMultiplier = 1.5f;
	private float _walkSoundTimer = 0f;
	private float _walkSoundInterval = 0.35f; // Play walk sound every 0.35 seconds when moving
	private float _sprintSoundInterval = 0.25f; // Play walk sound every 0.2 seconds when sprinting
	private bool _wasOnFloor = true;

	public static Player Instance { get; private set; }

	public override void _Ready()
	{
		Instance = this;

		Input.MouseMode = Input.MouseModeEnum.Captured;
		if (Camera != null)
		{
			Camera.Current = true;
		}

		// Initialize floor state for landing detection
		_wasOnFloor = IsOnFloor();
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
	}

	public override void _Process(double delta)
	{
		if (RayCast.IsColliding() && RayCast.GetCollider() is Chunk chunk)
		{
			BlockHighlight.Visible = true;

			var blockPosition = RayCast.GetCollisionPoint() - 0.5f * RayCast.GetCollisionNormal();

			var intBlockPosition = new Vector3I(Mathf.FloorToInt(blockPosition.X), Mathf.FloorToInt(blockPosition.Y), Mathf.FloorToInt(blockPosition.Z));
			BlockHighlight.GlobalPosition = intBlockPosition + new Vector3(0.5f, 0.5f, 0.5f);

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
			}
			
			if (Input.IsActionJustPressed("Place"))
			{
				var placePosition = (Vector3I)(intBlockPosition + RayCast.GetCollisionNormal());
				ChunkManager.Instance.SetBlock(placePosition, BlockManager.Instance.Stone);
				if (BlockManager.Instance.Stone != null && AudioManager.Instance != null)
				{
					AudioManager.Instance.PlayBlockSound(BlockManager.Instance.Stone, "place", placePosition + new Vector3(0.5f, 0.5f, 0.5f));
				}
			}
		}
		else
		{
			BlockHighlight.Visible = false;
		}
		if (Input.IsActionJustPressed("Escape"))
		{
			if (Input.MouseMode == Input.MouseModeEnum.Captured)
			{
				Input.MouseMode = Input.MouseModeEnum.Visible;
			}
			else
			{
				Input.MouseMode = Input.MouseModeEnum.Captured;
			}
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		var velocity = Velocity;

		if (!IsOnFloor())
		{
			velocity.Y -= _gravity * (float)delta;
		}

		if (Input.IsActionJustPressed("Jump") && IsOnFloor())
		{
			velocity.Y = _jumpVelocity;
		}

		var inputDirection = Input.GetVector("Left", "Right", "Back", "Forward").Normalized();

		var direction = Vector3.Zero;

		var isSprinting = Input.IsActionPressed("Sprint");
		var currentSpeed = isSprinting ? _movementSpeed * _sprintMultiplier : _movementSpeed;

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

		Velocity = velocity;
		MoveAndSlide();

		// Detect landing: if we were not on the floor but now are, play immediate walk/land sound
		if (!_wasOnFloor && IsOnFloor())
		{
			PlayWalkSound();
			_walkSoundTimer = 0f;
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
		var spaceState = GetWorld3D().DirectSpaceState;
		var query = PhysicsRayQueryParameters3D.Create(GlobalPosition, GlobalPosition + Vector3.Down * 2f);
		var result = spaceState.IntersectRay(query);

		if (result.Count == 0)
		{
			return;
		}

		if (result["collider"].As<Chunk>() is not Chunk chunk)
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
}
