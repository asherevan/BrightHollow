using Godot;
using System;

public partial class PauseMenu : CanvasLayer
{
	private Button _resumeButton;
	private Button _mainMenuButton;

	public override void _Ready()
	{
		_resumeButton = GetNode<Button>("%ResumeButton");
		_mainMenuButton = GetNode<Button>("%MainMenuButton");

		_resumeButton.Pressed += OnResumeButtonPressed;
		_mainMenuButton.Pressed += OnMainMenuButtonPressed;
	}

	public override void _Input(InputEvent @event)
	{
		// Check if the player pressed the Escape key
		if (@event.IsActionPressed("Escape"))
		{
			TogglePause();
		}
	}

	private void TogglePause()
	{
		// Flip the visibility of the canvas layer
		Visible = !Visible;
		
		// Tell the Godot engine to freeze or unfreeze time
		GetTree().Paused = Visible;

		// Release or capture the mouse cursor so the player can click buttons
		if (Visible)
			Input.MouseMode = Input.MouseModeEnum.Visible;
		else
			Input.MouseMode = Input.MouseModeEnum.Captured;
	}

	private void OnResumeButtonPressed()
	{
		TogglePause(); // Unpauses the game
	}

	private void OnMainMenuButtonPressed()
	{
		ChunkManager.Instance.SaveChunks();

		GetTree().Paused = false; // Unpause engine before shifting scenes
		GetTree().ChangeSceneToFile("res://Lobby.tscn");
	}
}
