using Godot;
using System;
using System.IO;

public class PlayerProfile
{
    public string PlayerName { get; set; } = "Thandalf";
    public int BlocksPlaced { get; set; } = 0;
    public int BlocksBroken { get; set; } = 0;
    public DateTime AccountCreated { get; set; } = DateTime.Now;

    private const string BaseSavePath = "user://player/";

    // Convert Godot's user:// path to a native Linux OS system path safely
    private static string GetRealOsPath(string worldName)
    {
        string godotPath = $"{BaseSavePath}{worldName}/chunks/";
        string globalPath = ProjectSettings.GlobalizePath(godotPath);
        
        // Ensure the directories physically exist on disk
        if (!Directory.Exists(globalPath))
        {
            Directory.CreateDirectory(globalPath);
        }
        return globalPath;
    }
}
