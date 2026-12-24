using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace FarmLink.Starter;

/// <summary>Connecting a new phone. The number stays the same if the page is opened a second time.</summary>
/// <remarks>
/// Sunshine waits up to 5 minutes for a number and refuses every other try in that time. A camera app that shows the page before the browser does,
/// or a reload, would therefore end in an error. So the question goes on when its phone hangs up, and everybody who asks meanwhile gets the same answer.
/// </remarks>
internal sealed class Pairing
{
    private static readonly object Choosing = new();
    private static Pairing? current;

    private readonly MemoryStream said = new();
    private TaskCompletionSource<bool> news = new();
    private bool isOver;

    /// <summary>Send this phone what the running try has said so far, and everything that follows. Starts one if there is none.</summary>
    public static async Task Follow(NetworkStream phone, byte[] question, int port)
    {
        Pairing pairing;
        lock (Choosing)
        {
            if (current == null || current.IsOver)
            {
                current = new Pairing();
                _ = current.Ask(question, port);
            }
            pairing = current;
        }
        Task gone = phone.ReadAsync(new byte[1], 0, 1); // ends when the phone hangs up
        for (int sent = 0; ;)
        {
            byte[] more;
            bool isLast;
            Task next;
            lock (pairing.said)
            {
                more = pairing.said.ToArray();
                (isLast, next) = (pairing.isOver, pairing.news.Task);
            }
            await phone.WriteAsync(more, sent, more.Length - sent);
            sent = more.Length;
            if (isLast || await Task.WhenAny(next, gone) == gone)
                return;
        }
    }

    private bool IsOver { get { lock (this.said) return this.isOver; } }

    private async Task Ask(byte[] question, int port)
    {
        try
        {
            using TcpClient server = new() { NoDelay = true };
            await server.ConnectAsync(IPAddress.Loopback, port);
            NetworkStream inside = server.GetStream();
            await inside.WriteAsync(question, 0, question.Length);
            byte[] piece = new byte[4096];
            bool isTyped = false;
            for (int count; (count = await inside.ReadAsync(piece, 0, piece.Length)) > 0;)
            {
                this.Tell(() => this.said.Write(piece, 0, count));
                if (!isTyped && Regex.Match(Encoding.UTF8.GetString(this.said.ToArray()), "\"Pin\"\\s*:\\s*\"(\\d{4})\"") is { Success: true } pin)
                {
                    isTyped = true;
                    _ = Task.Run(() =>
                    {
                        try { StreamLogin.ConnectPhone(pin.Groups[1].Value); } // the invite already let this phone in, so nobody has to type its number
                        catch (Exception ex) when (ex is WebException or IOException or InvalidOperationException) { } // then the phone shows it
                    });
                }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException) { } // the phone's page tries again
        finally { this.Tell(() => this.isOver = true); }
    }

    private void Tell(Action change)
    {
        TaskCompletionSource<bool> old;
        lock (this.said)
        {
            change();
            (old, this.news) = (this.news, new());
        }
        old.SetResult(true);
    }
}
