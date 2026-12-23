using System;
using System.IO;
using System.Threading;

namespace FarmLink.Patches;

/// <summary>SMAPI asks its console for commands all the time. When the input has ended, because the game was started by another program,
/// every question is answered with nothing at once, and that keeps a whole processor core busy. Here the question waits instead.</summary>
internal sealed class ConsoleInput : TextReader
{
    private readonly TextReader original;

    private ConsoleInput(TextReader original) => this.original = original;

    public static void Apply() => Console.SetIn(new ConsoleInput(Console.In));

    public override string? ReadLine()
    {
        if (this.original.ReadLine() is { } line)
            return line;
        Thread.Sleep(Timeout.Infinite);
        return null;
    }
}
