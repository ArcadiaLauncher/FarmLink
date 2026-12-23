using System;

namespace FarmLink;

/// <summary>The settings in config.json. Both copies read the same file.</summary>
public sealed class ModConfig
{
    /// <summary>Only accept players from this PC. Turn off to also let people on your home network join by IP address.</summary>
    public bool OnlyThisPc { get; set; } = true;

    /// <summary>USB ids (vendor:product) of the controller the streaming program creates. These belong to the friend.</summary>
    public string[] StreamControllerIds { get; set; } = { "045E:028E" };

    /// <summary>Part of the name of the sound output for the friend's copy. Empty uses the Windows default.</summary>
    public string FriendSoundOutput { get; set; } = "";

    /// <summary>Which screen the friend's copy opens on, counted from 0. -1 picks the first one that isn't your main screen.</summary>
    public int FriendDisplay { get; set; } = -1;

    /// <summary>Menu size for the friend's first launch, in percent. A TV is further away than a monitor.</summary>
    public int FriendMenuSize { get; set; } = 125;

    /// <summary>Numbers of processors that both copies stay off, counted from 0 like in Task Manager. For a PC with a faulty processor core.</summary>
    public int[] SkipProcessors { get; set; } = { };
}
