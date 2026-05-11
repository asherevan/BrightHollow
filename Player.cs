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

	private float _cameraXRotation;

	private float _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();

	private float _sprintMultiplier = 1.5f;
	private float _walkSoundTimer = 0f;
	private float _walkSoundInterval = 0.35f; // Play walk sound every 0.35 seconds when moving
	private float _sprintSoundInterval = 0.2f; // Play walk sound every 0.2 seconds when sprinting

	public static Player Instance { get; private set; }

	public override void _Ready()
	{
		Instance = this;

		Input.MouseMode = Input.MouseModeEnum.Captured;
		if (Camera != null)
		{
			Camera.Current = true;
		}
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
				var blockToBreak = chunk.GetBlock((Vector3I)(intBlockPosition - chunk.GlobalPosition));
				if (blockToBreak != null && blockToBreak != BlockManager.Instance.Air && AudioManager.Instance != null)
				{
					AudioManager.Instance.PlayBlockSound(blockToBreak, "break", intBlockPosition + new Vector3(0.5f, 0.5f, 0.5f));
				}
				chunk.SetBlock((Vector3I)(intBlockPosition - chunk.GlobalPosition), BlockManager.Instance.Air);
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

		direction += inputDirection.X * Head.GlobalBasis.X;

		direction += inputDirection.Y * -Head.GlobalBasis.Z;

		var isSprinting = Input.IsActionPressed("Sprint");
		var currentSpeed = isSprinting ? _movementSpeed * _sprintMultiplier : _movementSpeed;

		velocity.X = direction.X * currentSpeed;
		velocity.Z = direction.Z * currentSpeed;

		Velocity = velocity;
		MoveAndSlide();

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

		var block = chunk.GetBlock((Vector3I)(intBlockPosition - chunk.GlobalPosition));

		if (block != null && block != BlockManager.Instance.Air && AudioManager.Instance != null)
		{
			AudioManager.Instance.PlayBlockSound(block, "walk", GlobalPosition);
		}
	}
}
