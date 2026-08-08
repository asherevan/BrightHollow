using Godot;
using System;

public partial class LobbyPauseMenu : Godot.CanvasLayer
{
	private Button _exitButton;
	private Button _cancelButton;

	public override void _Ready()
	{
		_exitButton = GetNode<Button>("%Exit");
		_cancelButton = GetNode<Button>("%Cancel");

		_exitButton.Pressed += OnExitButtonPressed;
		_cancelButton.Pressed += OnCancelButtonPressed;
	}

	public override void _Process(double delta)
	{
	}

	public override void _Input(InputEvent @event)
	{
		if (@event.IsActionPressed("Escape"))
		{
			this.Visible = !this.Visible;
			GetTree().Paused = this.Visible;

			if (Visible)
				Input.MouseMode = Input.MouseModeEnum.Visible;
			else
				Input.MouseMode = Input.MouseModeEnum.Captured;
		}
	}

	public void OnExitButtonPressed()
	{
		GetTree().Quit();
	}

	public void OnCancelButtonPressed()
	{
		this.Visible = false;
		GetTree().Paused = false;
		Input.MouseMode = Input.MouseModeEnum.Captured;
	}
}
