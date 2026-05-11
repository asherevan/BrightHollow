using Godot;
using System;
using System.Collections.Generic;

public partial class Hotbar : MarginContainer
{
	[Export]
	public int SlotCount = 9;

	private List<TextureRect> slotTextures = new List<TextureRect>();
	private int currentSlot = 0;
	private Control selector;

	// Called when the node enters the scene tree for the first time.
	public override void _Ready()
	{
		// Find the HBoxContainer
		HBoxContainer hboxContainer = GetNode<HBoxContainer>("HBoxContainer");

		// Load all TextureRects from inventory slots
		for (int i = 1; i <= SlotCount; i++)
		{
			string slotPath = $"HBoxContainer/InventorySlot{i}/TextureRect";
			TextureRect textureRect = GetNode<TextureRect>(slotPath);
			slotTextures.Add(textureRect);
		}

		// Find the selector (visual indicator for current slot)
		selector = GetNode<Control>("Selector");

		// Select the first slot by default
		SelectSlot(0);
	}

	// Called every frame. 'delta' is the elapsed time since the previous frame.
	public override void _Process(double delta)
	{
	}

	public override void _Input(InputEvent @event)
	{
		if (@event is InputEventKey keyEvent && keyEvent.Pressed)
		{
			// Check for number keys 1-9
			switch (keyEvent.Keycode)
			{
				case Key.Key1:
					SelectSlot(0);
					GetTree().Root.SetInputAsHandled();
					break;
				case Key.Key2:
					SelectSlot(1);
					GetTree().Root.SetInputAsHandled();
					break;
				case Key.Key3:
					SelectSlot(2);
					GetTree().Root.SetInputAsHandled();
					break;
				case Key.Key4:
					SelectSlot(3);
					GetTree().Root.SetInputAsHandled();
					break;
				case Key.Key5:
					SelectSlot(4);
					GetTree().Root.SetInputAsHandled();
					break;
				case Key.Key6:
					SelectSlot(5);
					GetTree().Root.SetInputAsHandled();
					break;
				case Key.Key7:
					SelectSlot(6);
					GetTree().Root.SetInputAsHandled();
					break;
				case Key.Key8:
					SelectSlot(7);
					GetTree().Root.SetInputAsHandled();
					break;
				case Key.Key9:
					SelectSlot(8);
					GetTree().Root.SetInputAsHandled();
					break;
			}
		}
	}

	/// <summary>
	/// Select a specific hotbar slot (0-8 for slots 1-9)
	/// </summary>
	public void SelectSlot(int slotIndex)
	{	
		if (slotIndex < 0 || slotIndex >= SlotCount)
		{
			GD.PrintErr($"Invalid slot index: {slotIndex}");
			return;
		}

		currentSlot = slotIndex;

		// Move the selector to the selected slot
		if (selector != null)
		{
			HBoxContainer hboxContainer = GetNode<HBoxContainer>("HBoxContainer");
			Control selectedSlot = GetNode<Control>($"HBoxContainer/InventorySlot{slotIndex + 1}");
			
			// Get the slot's position relative to the HBoxContainer
			Vector2 slotPosInHBox = selectedSlot.Position;
			
			// Get the HBoxContainer's position relative to the Hotbar (parent of selector)
			Vector2 hboxPosInHotbar = hboxContainer.Position;
			
			// Combine them - selector is a child of Hotbar, so use Hotbar's coordinate space
			selector.Position = hboxPosInHotbar + slotPosInHBox;
		}
	}

	/// <summary>
	/// Set the texture for a specific slot
	/// </summary>
	public void SetSlotTexture(int slotIndex, Texture2D texture)
	{
		if (slotIndex < 0 || slotIndex >= slotTextures.Count)
		{
			GD.PrintErr($"Invalid slot index: {slotIndex}");
			return;
		}

		slotTextures[slotIndex].Texture = texture;
	}

	/// <summary>
	/// Get the texture from a specific slot
	/// </summary>
	public Texture2D GetSlotTexture(int slotIndex)
	{
		if (slotIndex < 0 || slotIndex >= slotTextures.Count)
		{
			GD.PrintErr($"Invalid slot index: {slotIndex}");
			return null;
		}

		return slotTextures[slotIndex].Texture;
	}

	/// <summary>
	/// Get the currently selected slot index (0-8)
	/// </summary>
	public int GetCurrentSlot()
	{
		return currentSlot;
	}

	/// <summary>
	/// Clear the texture from a specific slot
	/// </summary>
	public void ClearSlot(int slotIndex)
	{
		SetSlotTexture(slotIndex, null);
	}
}
