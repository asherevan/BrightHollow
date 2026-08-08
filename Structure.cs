using Godot;
using Godot.Collections; // Uses optimized Godot collections

[GlobalClass] // Makes this resource visible in the "New Resource" popup inside the editor
public partial class Structure : Resource
{
    // 1. Export the 3D dimensions of this template (e.g., X=3, Y=5, Z=3 for a house)
    [Export] public Vector3I GridSize { get; set; } = new Vector3I(3, 5, 3);

    // 2. Export a flat list of Block IDs. Godot can natively serialize this list!
    [Export] public Array<int> BlockIds { get; set; } = new Array<int>();

    // Call this helper to quickly inspect what block type is at a 3D coordinate
    public int GetBlockIdAt(int x, int y, int z)
    {
        // Standard Math Formula to convert 3D coordinates into a 1D index
        int index = x + GridSize.X * (y + GridSize.Y * z);
    
        if (index >= 0 && index < BlockIds.Count)
        {
            return BlockIds[index];
        }
        return 0; // Return 0 (Air) if the index accidentally falls out of bounds
    }
    
    // Call this if you want to write an editor helper script to fill out your list
    public void SetBlockIdAt(int x, int y, int z, int blockId)
    {
        int index = x + GridSize.X * (y + GridSize.Y * z);
        
        // Ensure the flat array is large enough to hold all the blocks
        int totalNeeded = GridSize.X * GridSize.Y * GridSize.Z;
        while (BlockIds.Count < totalNeeded)
        {
            BlockIds.Add(0); // Pad with Air
        }
    
        BlockIds[index] = blockId;
    }

}
