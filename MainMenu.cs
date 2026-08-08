using Godot;
using System;

public partial class MainMenu : Control
{
	private Button _startButton;
	private Button _quitButton;
	// Called when the node enters the scene tree for the first time.
	public override void _Ready()
	{
		_startButton = GetNode<Button>("%StartButton");
		_quitButton = GetNode<Button>("%QuitButton");
		
		_startButton.Pressed += OnStartButtonPressed;
		_quitButton.Pressed += OnQuitButtonPressed;
	}

	// Called every frame. 'delta' is the elapsed time since the previous frame.
	public override void _Process(double delta)
	{
	}
	
	private void OnStartButtonPressed() {
		GetTree().ChangeSceneToFile("res://Level.tscn");
	}
	
	private void OnQuitButtonPressed() {
		GetTree().Quit();
	}
}
