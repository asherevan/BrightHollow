using Godot;
using System;

public partial class VoxelUnblur : MeshInstance3D
{
	public override void _Ready()
	{
		// 1. Find out how many block materials this Luanti object has
		int surfaceCount = GetSurfaceOverrideMaterialCount();

		for (int i = 0; i < surfaceCount; i++)
		{
			// 2. Grab the material for this specific block surface
			Material activeMat = GetActiveMaterial(i);

			// 3. Check if it's a standard 3D material
			if (activeMat is StandardMaterial3D standardMat)
			{
				// 4. Force Godot to render it with crisp Nearest-Neighbor filtering
				standardMat.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
				
				// 5. Apply the fixed material back onto the block surface
				SetSurfaceOverrideMaterial(i, standardMat);
			}
		}
	}
}
