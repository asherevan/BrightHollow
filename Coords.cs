using Godot;
using System;

public partial class Coords : Label
{
	private object _playerPositionLock = new();
	private Vector3 _playerPosition = new Vector3();

	// Called when the node enters the scene tree for the first time.
	public override void _Ready()
	{
	}

	// Called every frame. 'delta' is the elapsed time since the previous frame.
	public override void _Process(double delta)
	{
		lock (_playerPositionLock)
		{
			Text = $"{Math.Round(_playerPosition.X, 1)}, {Math.Round(_playerPosition.Y, 1)}, {Math.Round(_playerPosition.Z, 1)}";
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		lock (_playerPositionLock)
		{
			_playerPosition = Player.Instance.Position;
		}
	}
}
