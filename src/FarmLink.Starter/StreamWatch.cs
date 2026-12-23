using System;
using System.IO;
using System.Threading;

namespace FarmLink.Starter;

/// <summary>Tells the mod while nobody watches the friend's game, because the connection broke off or the friend left without ending it.</summary>
/// <remarks>
/// Sunshine keeps the friend's controller plugged in for as long as the game runs, so that a short break doesn't disturb it.
/// The controller alone would look as if somebody was still playing. Sunshine's log says who comes and goes.
/// </remarks>
internal sealed class StreamWatch : IDisposable
{
    /// <summary>A signal that is set while nobody is connected. The mod uses the same name.</summary>
    private const string NobodyWatches = @"Local\FarmLink.NobodyWatches";

    private readonly EventWaitHandle nobody = new(false, EventResetMode.ManualReset, NobodyWatches);
    private readonly string log = Path.Combine(StreamSetup.Folder, "sunshine.log");
    private string unfinished = "";
    private long position;
    private int watching;

    public StreamWatch()
    {
        this.nobody.Reset(); // the stream starts this program, so somebody is there
        try { this.position = new FileInfo(this.log).Length; }
        catch (IOException) { } // no log yet
    }

    /// <summary>Read what is new in the log.</summary>
    public void Look()
    {
        string added;
        try
        {
            using FileStream file = new(this.log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length < this.position) // Sunshine started again with a new log
                (this.position, this.watching, this.unfinished) = (0, 0, "");
            if (file.Length == this.position)
                return;
            file.Position = this.position;
            using StreamReader reader = new(file);
            added = this.unfinished + reader.ReadToEnd();
            this.position = file.Position;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; } // then only the controller counts, as before

        int end = added.LastIndexOf('\n') + 1;
        this.unfinished = added.Substring(end);
        foreach (string line in added.Substring(0, end).Split('\n'))
        {
            if (line.Contains(": CLIENT CONNECTED"))
            {
                this.watching++;
                this.nobody.Reset();
            }
            else if (line.Contains(": CLIENT DISCONNECTED"))
            {
                this.watching = Math.Max(0, this.watching - 1);
                if (this.watching == 0)
                    this.nobody.Set();
            }
        }
    }

    public void Dispose() => this.nobody.Dispose();
}
