using System;

public class PlayerProfile
{
    public string PlayerName { get; set; } = "Thandalf";
    public int BlocksPlaced { get; set; } = 0;
    public int BlocksBroken { get; set; } = 0;
    public DateTime AccountCreated { get; set; } = DateTime.Now;
}
