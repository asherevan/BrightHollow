using Godot;
using System;
using System.Collections.Generic;

public partial class AudioManager : Node
{
	public static AudioManager Instance { get; private set; }

	[Export] public AudioStream BackgroundMusic { get; set; }
	[Export] public AudioStream[] BackgroundMusicTracks { get; set; } = Array.Empty<AudioStream>();
	[Export] public float MinBackgroundDelay { get; set; } = 120f;
	[Export] public float MaxBackgroundDelay { get; set; } = 480f;
	[Export] public string MusicBus { get; set; } = "Music";
	[Export] public string SfxBus { get; set; } = "Master";
	[Export] public float MusicVolumeDb { get; set; } = -10f;
	[Export] public float SfxVolumeDb { get; set; } = 0f;

	private AudioStreamPlayer _backgroundPlayer;
	private Timer _musicDelayTimer;
	private RandomNumberGenerator _rng = new();

	public override void _Ready()
	{
		Instance = this;
		_rng.Randomize();

		if (BackgroundMusicTracks == null || BackgroundMusicTracks.Length == 0)
		{
			if (BackgroundMusic != null)
			{
				BackgroundMusicTracks = new AudioStream[] { BackgroundMusic };
			}
		}

		_backgroundPlayer = new AudioStreamPlayer();
		_backgroundPlayer.Bus = GetValidBus(MusicBus);
		_backgroundPlayer.VolumeDb = MusicVolumeDb;
		_backgroundPlayer.Finished += OnBackgroundMusicFinished;
		AddChild(_backgroundPlayer);

		_musicDelayTimer = new Timer();
		_musicDelayTimer.OneShot = true;
		_musicDelayTimer.Timeout += OnMusicDelayTimeout;
		AddChild(_musicDelayTimer);

		PlayNextBackgroundTrack();
	}

	private void OnBackgroundMusicFinished()
	{
		if (_musicDelayTimer == null)
		{
			return;
		}

		var delay = _rng.RandfRange(MinBackgroundDelay, MaxBackgroundDelay);
		_musicDelayTimer.WaitTime = delay;
		_musicDelayTimer.Start();
	}

	private void OnMusicDelayTimeout()
	{
		PlayNextBackgroundTrack();
	}

	private void PlayNextBackgroundTrack()
	{
		var tracks = BackgroundMusicTracks;
		if (tracks == null || tracks.Length == 0)
		{
			return;
		}

		var index = (int)_rng.RandiRange(0, tracks.Length - 1);
		var nextTrack = tracks[index];
		if (nextTrack == null)
		{
			return;
		}

		_backgroundPlayer.Stream = nextTrack;
		_backgroundPlayer.Play();
	}

	public void PlaySound3D(AudioStream stream, Vector3 position, string bus = null)
	{
		if (stream == null)
		{
			return;
		}

		var chosenBus = GetValidBus(bus ?? SfxBus);

		bool hasListener = Player.Instance != null && Player.Instance.Camera != null && Player.Instance.Camera.Current;

		if (!hasListener)
		{
			PlaySound2D(stream, chosenBus);
			return;
		}

		var player = new AudioStreamPlayer3D();
		player.Stream = stream;
		player.Bus = chosenBus;
		player.VolumeDb = SfxVolumeDb;
		player.MaxDistance = 100f;
		player.UnitSize = 1f;
		player.AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance;
		player.Finished += () => player.QueueFree();

		AddChild(player);
		player.GlobalPosition = position;
		player.Play();
	}

	private void PlaySound2D(AudioStream stream, string bus = null)
	{
		if (stream == null)
		{
			return;
		}

		var chosenBus = GetValidBus(bus ?? SfxBus);

		var player = new AudioStreamPlayer();
		player.Stream = stream;
		player.Bus = chosenBus;
		player.VolumeDb = SfxVolumeDb;
		player.Finished += () => player.QueueFree();

		AddChild(player);
		player.Play();
	}

	public void PlayBlockSound(Block block, string soundType, Vector3 position)
	{
		AudioStream stream = null;
		switch (soundType.ToLower())
		{
			case "break":
				stream = block.BreakSound;
				break;
			case "breaking":
				stream = block.BreakingSound;
				break;
			case "walk":
				stream = block.WalkSound;
				break;
			case "place":
				stream = block.PlaceSound;
				break;
		}

		if (stream != null)
		{
			PlaySound3D(stream, position, SfxBus);
		}
	}

	private string GetValidBus(string bus)
	{
		if (string.IsNullOrWhiteSpace(bus) || AudioServer.GetBusIndex(bus) == -1)
		{
			const string fallback = "Master";
			if (!string.IsNullOrWhiteSpace(bus))
			{
				GD.PrintErr($"Audio bus '{bus}' not found. Falling back to '{fallback}'.");
			}
			return fallback;
		}

		return bus;
	}
}
