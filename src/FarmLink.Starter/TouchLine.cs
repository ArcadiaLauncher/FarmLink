using System;
using System.IO;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace FarmLink.Starter;

/// <summary>Carries fingers from the phone's page to the friend's copy of the game, and back what is on its screen.</summary>
/// <remarks>The phone speaks WebSocket (RFC 6455), and the game listens on a pipe. Only short lines of a known shape get through.</remarks>
internal static class TouchLine
{
    public const string Path = "/touch";
    private const string Magic = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"; // the same for every WebSocket in the world
    private const int Text = 1, Close = 8, Ping = 9, Pong = 10, MostLetters = 40;
    private const int AskEvery = 15_000, GoneAfter = 40_000; // milliseconds
    private static readonly Regex Known = new(@"^[mtdurcw] -?[0-9]{1,2}(\.[0-9]{1,6})? -?[0-9]{1,2}(\.[0-9]{1,6})?$");

    private static string PipeName => "FarmLink.Touch" + (StreamSetup.IsTest ? ".test" : "");

    public static async Task Serve(NetworkStream phone, string key)
    {
        string proof;
        using (SHA1 sha = SHA1.Create())
            proof = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + Magic)));
        byte[] hello = Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {proof}\r\n\r\n");
        await phone.WriteAsync(hello, 0, hello.Length);

        using CancellationTokenSource gone = new();
        using SemaphoreSlim turn = new(1);
        NamedPipeClientStream? game = null;

        async Task Say(int kind, byte[] words)
        {
            byte[] frame = new byte[words.Length + 2];
            (frame[0], frame[1]) = ((byte)(0x80 | kind), (byte)words.Length);
            words.CopyTo(frame, 2);
            await turn.WaitAsync();
            try { await phone.WriteAsync(frame, 0, frame.Length); }
            finally { turn.Release(); }
        }

        // The game may open later than the page, or a second time.
        async Task FollowGame()
        {
            while (!gone.IsCancellationRequested)
            {
                try
                {
                    using NamedPipeClientStream pipe = new(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                    await pipe.ConnectAsync(200, gone.Token);
                    game = pipe;
                    using (gone.Token.Register(pipe.Dispose))
                    using (StreamReader lines = new(pipe, Encoding.ASCII))
                        while (await lines.ReadLineAsync() is { } line)
                            if (line is "0" or "1" or "2")
                                await Say(Text, Encoding.ASCII.GetBytes(line));
                }
                catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException or ObjectDisposedException or OperationCanceledException or InvalidOperationException) { }
                bool wasThere = game != null;
                game = null;
                if (gone.IsCancellationRequested)
                    return;
                if (wasThere)
                    await Say(Text, Encoding.ASCII.GetBytes("0"));
                await Task.Delay(1000);
            }
        }

        // A phone that loses its network doesn't say so, and would keep its place for good.
        int heard = Environment.TickCount;
        async Task AskForLife()
        {
            try
            {
                while (true)
                {
                    await Task.Delay(AskEvery, gone.Token);
                    if (Environment.TickCount - heard > GoneAfter)
                        phone.Close();
                    await Say(Ping, []);
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException) { }
        }

        Task following = FollowGame(), asking = AskForLife();
        try
        {
            byte[] head = new byte[6], words = new byte[125];
            while (await Fill(phone, head, 6))
            {
                heard = Environment.TickCount;
                int kind = head[0] & 15, length = head[1] & 127;
                if ((head[0] & 0x80) == 0 || (head[1] & 0x80) == 0 || length > 125 || !await Fill(phone, words, length))
                    break; // longer than anything that the page sends
                for (int i = 0; i < length; i++)
                    words[i] ^= head[2 + i % 4];
                if (kind == Ping)
                {
                    byte[] same = new byte[length];
                    Array.Copy(words, same, length);
                    await Say(Pong, same);
                }
                else if (kind == Close)
                    break;
                else if (kind == Text && length <= MostLetters && Encoding.ASCII.GetString(words, 0, length) is var line && Known.IsMatch(line) && game is { } open)
                {
                    byte[] bytes = Encoding.ASCII.GetBytes(line + "\n");
                    try { await open.WriteAsync(bytes, 0, bytes.Length); }
                    catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { } // the game has just closed
                }
            }
        }
        finally
        {
            gone.Cancel();
            phone.Close();
            await asking;
            try { await following; }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException) { } // the phone is gone too
        }
    }

    private static async Task<bool> Fill(NetworkStream from, byte[] space, int length)
    {
        for (int have = 0, count; have < length; have += count)
            if ((count = await from.ReadAsync(space, have, length - have)) == 0)
                return false;
        return true;
    }
}
