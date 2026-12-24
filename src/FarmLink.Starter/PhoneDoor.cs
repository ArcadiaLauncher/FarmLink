using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace FarmLink.Starter;

/// <summary>Stands in front of Moonlight Web and only lets phones in that opened the invite link.</summary>
/// <remarks>
/// Moonlight Web itself only answers this PC. The link contains a secret key. The phone keeps it in a cookie, so nobody has to make up a password,
/// and whoever finds the page without the link sees nothing but a short note. Everybody with the link counts as "friend", who can play but not change settings.
/// </remarks>
internal static class PhoneDoor
{
    private const string Letters = "abcdefghijkmnpqrstuvwxyz23456789", Cookie = "farmlink", Friend = "friend", Line = "\r\n";
    private const string OnlyHost = "{\"address\":\"127.0.0.1\",\"http_port\":null}"; // what FarmLink's page sends
    private const string LiveLine = "/api/host/stream/web_socket", LiveAnswer = "HTTP/1.1 101";
    private const int KeyLength = 20, LongestHead = 16384, MostPhones = 64, Days = 90; // 20 letters are 100 bits
    private static readonly HashSet<string> Allowed =
    [
        "GET /api/authenticate", "GET /api/hosts", "GET /api/host", "POST /api/host", "POST /api/pair", "GET /api/apps", "GET /api/app/image", "POST /api/host/cancel",
        "GET /api/user", "GET /api/role", "GET /api/settings/default", "GET /api/settings/permissions", "GET " + LiveLine,
    ];
    private static readonly SemaphoreSlim Room = new(MostPhones);
    private static TcpListener? listener;
    private static bool isLocal;

    /// <summary>Where the friend's page on the website brings its notes. Every other way needs the invite, and is closed while FarmLink only waits.</summary>
    public const string FriendPath = "/friend";
    private static string key = "";

    /// <summary>The name of the line that tells Moonlight Web who is there. It's different every time, so no other program on this PC can pretend to be the door.</summary>
    public static readonly string SecretLine = "X-FarmLink-" + Random(24);

    private static string KeyFile => Path.Combine(PhonePlay.Folder, "server", "invite-key.txt");

    /// <summary>The part of the invite link after the address.</summary>
    public static string LinkEnd => "/j/" + Key;

    private static string Key
    {
        get
        {
            if (key == "" && File.Exists(KeyFile))
                key = File.ReadAllText(KeyFile).Trim();
            if (key.Length != KeyLength)
                Renew();
            return key;
        }
    }

    /// <summary>Make a new key. Old links and phones that used them don't work any more.</summary>
    public static void Renew()
    {
        string fresh = Random(KeyLength);
        Directory.CreateDirectory(Path.GetDirectoryName(KeyFile)!);
        File.WriteAllText(KeyFile, fresh);
        key = fresh;
    }

    public static string Random(int length)
    {
        byte[] bytes = new byte[length];
        using (RandomNumberGenerator random = RandomNumberGenerator.Create())
            random.GetBytes(bytes);
        return string.Concat(bytes.Select(one => Letters[one % Letters.Length])); // 32 letters, so all are equally likely
    }

    [DllImport("kernel32.dll")] private static extern bool SetHandleInformation(IntPtr handle, int which, int value);

    /// <summary>Windows gives connections to every program that this one starts. The game or a new version of FarmLink would then keep the port busy.</summary>
    private static void KeepToMyself(Socket socket) => SetHandleInformation(socket.Handle, 1, 0); // HANDLE_FLAG_INHERIT

    /// <summary>Start listening. Devices in the house need the rule in Windows' firewall for it.</summary>
    public static void Open(int port, int inner, bool onlyThisPc)
    {
        if (listener != null && (onlyThisPc || !isLocal))
            return;
        listener?.Stop(); // the phone part was added, so now the house may come in too
        _ = Key;
        TcpListener opened = new(onlyThisPc ? IPAddress.Loopback : IPAddress.Any, port) { ExclusiveAddressUse = true };
        KeepToMyself(opened.Server);
        opened.Start();
        (listener, isLocal) = (opened, onlyThisPc);
        Task.Run(async () =>
        {
            while (true)
            {
                TcpClient phone;
                try { phone = await opened.AcceptTcpClientAsync(); }
                catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { return; }
                KeepToMyself(phone.Client);
                if (!Room.Wait(0))
                {
                    phone.Close();
                    continue;
                }
                _ = Task.Run(async () =>
                {
                    try { await Serve(phone, inner); }
                    catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or UnauthorizedAccessException) { } // it hung up
                    finally
                    {
                        phone.Close();
                        Room.Release();
                    }
                });
            }
        });
    }

    /// <summary>Answer one question. Every further one comes with a new connection, so each of them is checked.</summary>
    private static async Task Serve(TcpClient phone, int inner)
    {
        phone.NoDelay = true;
        NetworkStream outside = phone.GetStream();
        byte[] start = new byte[LongestHead];
        int have = 0, end = -1;
        using (Timer tooSlow = new(_ => phone.Close(), null, 10_000, Timeout.Infinite))
        {
            while (end < 0)
            {
                int count = have < start.Length ? await outside.ReadAsync(start, have, start.Length - have) : 0;
                if (count == 0)
                    return;
                have += count;
                end = Encoding.GetEncoding(28591).GetString(start, 0, have).IndexOf(Line + Line, StringComparison.Ordinal);
            }
        }
        string[] lines = Encoding.GetEncoding(28591).GetString(start, 0, end).Split([Line], StringSplitOptions.None);
        end += 4;
        string[] first = lines[0].Split(' ');
        if (first.Length != 3 || !first[1].StartsWith("/") || lines.Skip(1).Any(line => !Regex.IsMatch(line, @"^[!#$%&'*+.^_`|~0-9A-Za-z-]+:[^\r\n]*$")))
        {
            await Say(outside, "400 Bad Request", "This isn't a page.");
            return;
        }
        string path = first[1].Split('?')[0];
        string Value(string name) => lines.Skip(1).Where(line => line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase)).Select(line => line.Substring(name.Length + 1).Trim()).FirstOrDefault() ?? "";

        if (path == FriendPath)
        {
            if (first[0] != "POST" || !int.TryParse(Value("Content-Length"), out int size) || size is < 1 or > Mailbox.LongestNote || Value("Transfer-Encoding") != "")
            {
                await Say(outside, "404 Not Found", "This page doesn't exist.");
                return;
            }
            using (Timer tooSlow = new(_ => phone.Close(), null, 10_000, Timeout.Infinite))
            {
                while (have < end + size && have < start.Length)
                {
                    int count = await outside.ReadAsync(start, have, start.Length - have);
                    if (count == 0)
                        return;
                    have += count;
                }
            }
            bool isFriend = have == end + size && Mailbox.Take(Encoding.ASCII.GetString(start, end, size));
            await Send(outside, isFriend ? "200 OK" : "403 Forbidden", [], "Access-Control-Allow-Origin: *" + Line); // the page is on another website
            return;
        }
        if (Mailbox.IsAsleep)
        {
            await Say(outside, "403 Forbidden", "FarmLink isn't open. Ask your friend.");
            return;
        }
        if (path.StartsWith("/j/"))
        {
            if (first[0] != "GET" || !IsKey(path.Substring(3)))
            {
                await Say(outside, "404 Not Found", "This invite is no longer valid. Ask your friend for a new one.");
                return;
            }
            bool isSafe = Value("X-Forwarded-Proto") == "https";
            await Send(outside, "200 OK", File.ReadAllBytes(Path.Combine(PhonePlay.Pages, "index.html")), $"Set-Cookie: {Cookie}={Key}; Path=/; Max-Age={Days * 86400}; HttpOnly; SameSite=Strict{(isSafe ? "; Secure" : "")}{Line}");
            return;
        }
        if (!Value("Cookie").Split(';').Select(part => part.Trim()).Any(part => part.StartsWith(Cookie + "=") && IsKey(part.Substring(Cookie.Length + 1))))
        {
            await Say(outside, "403 Forbidden", "You need an invite. Ask your friend for the link, or point the camera at the code in FarmLink.");
            return;
        }
        if (path == TouchLine.Path)
        {
            if (first[0] == "GET" && Value("Upgrade").Equals("websocket", StringComparison.OrdinalIgnoreCase) && Value("Sec-WebSocket-Key") is { Length: 24 } proof && have == end)
                await TouchLine.Serve(outside, proof);
            else
                await Say(outside, "404 Not Found", "This page doesn't exist.");
            return;
        }
        bool isApi = path.StartsWith("/api", StringComparison.OrdinalIgnoreCase);
        if (path.Contains("%") || path.Contains("//") || path.Contains("..") || path.Contains("\\") || path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase)
            || (isApi && !Allowed.Contains($"{first[0]} {path}") && !Regex.IsMatch(path, "^/api/host/stream/webrtc(/[0-9A-Za-z-]+)?$")))
        {
            await Say(outside, "404 Not Found", "This page doesn't exist.");
            return;
        }
        if (isApi && first[0] == "POST" && path == "/api/host") // a friend may add this PC, and no other device in the house
        {
            if (Value("Content-Length") != $"{OnlyHost.Length}" || Value("Transfer-Encoding") != "")
            {
                await Say(outside, "403 Forbidden", "Only this PC can be added.");
                return;
            }
            while (have < end + OnlyHost.Length && have < start.Length)
            {
                int count = await outside.ReadAsync(start, have, start.Length - have);
                if (count == 0)
                    return;
                have += count;
            }
            if (have != end + OnlyHost.Length || Encoding.ASCII.GetString(start, end, OnlyHost.Length) != OnlyHost)
            {
                await Say(outside, "403 Forbidden", "Only this PC can be added.");
                return;
            }
        }

        // Only this one question goes on. A second one right behind it would get past the checks above.
        bool isUpgrade = path == LiveLine;
        string[] lengths = [.. lines.Skip(1).Where(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)).Select(line => line.Substring(15).Trim())];
        int length = 0;
        if (Value("Transfer-Encoding") != "" || lengths.Length > 1 || (lengths.Length == 1 && !(Regex.IsMatch(lengths[0], "^[0-9]{1,7}$") && int.TryParse(lengths[0], out length)))
            || have - end > length || (isUpgrade && length > 0))
        {
            await Say(outside, "400 Bad Request", "This isn't a page.");
            return;
        }
        StringBuilder head = new(lines[0] + Line);
        foreach (string line in lines.Skip(1))
            if (!Regex.IsMatch(line, "^(X-FarmLink-.*|Cookie|Authorization|Keep-Alive|Proxy-.*" + (isUpgrade ? "" : "|Connection|Upgrade") + "):", RegexOptions.IgnoreCase))
                head.Append(line + Line);
        head.Append($"{SecretLine}: {Friend}{Line}{(isUpgrade ? "" : "Connection: close" + Line)}{Line}");

        if (path == "/api/pair")
        {
            while (have < end + length && have < start.Length)
            {
                int count = await outside.ReadAsync(start, have, start.Length - have);
                if (count == 0)
                    return;
                have += count;
            }
            if (have == end + length)
                await Pairing.Follow(outside, [.. Encoding.GetEncoding(28591).GetBytes(head.ToString()), .. start.Skip(end).Take(length)], inner);
            return;
        }

        using TcpClient server = new() { NoDelay = true };
        await server.ConnectAsync(IPAddress.Loopback, inner);
        NetworkStream inside = server.GetStream();
        byte[] all = Encoding.GetEncoding(28591).GetBytes(head.ToString());
        await inside.WriteAsync(all, 0, all.Length);
        await inside.WriteAsync(start, end, have - end);
        if (!isUpgrade)
        {
            for (int left = length - (have - end); left > 0;)
            {
                int count = await outside.ReadAsync(start, 0, Math.Min(left, start.Length));
                if (count == 0)
                    return;
                await inside.WriteAsync(start, 0, count);
                left -= count;
            }
            await Copy(inside, outside); // ends when the server has said everything
            return;
        }
        byte[] answer = new byte[LiveAnswer.Length];
        int got = 0;
        for (int count = 1; got < answer.Length && count > 0; got += count)
            count = await inside.ReadAsync(answer, got, answer.Length - got);
        if (got < answer.Length || Encoding.ASCII.GetString(answer) != LiveAnswer)
        {
            await Say(outside, "400 Bad Request", "This isn't a page.");
            return;
        }
        await outside.WriteAsync(answer, 0, got);
        await Task.WhenAny(Copy(outside, inside), Copy(inside, outside));
    }

    private static async Task Copy(NetworkStream from, NetworkStream to)
    {
        try { await from.CopyToAsync(to, 65536); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { } // one of them hung up
    }

    /// <summary>Compare all letters every time, so that the time it takes doesn't give away how many are right.</summary>
    private static bool IsKey(string offered)
    {
        string right = Key;
        int different = offered.Length ^ right.Length;
        for (int i = 0; i < right.Length; i++)
            different |= right[i] ^ (i < offered.Length ? offered[i] : 0);
        return different == 0;
    }

    private static Task Say(Stream to, string status, string words) => Send(to, status, Encoding.UTF8.GetBytes(
        $"<!doctype html><html lang=en><meta charset=utf-8><meta name=viewport content=\"width=device-width\"><title>FarmLink</title><body style=\"font:20px/1.5 sans-serif;max-width:26em;margin:15vh auto;padding:0 1em;background:#fdbc6e;color:#3b1a2c\"><h1>FarmLink</h1><p>{words}</p>"));

    private static async Task Send(Stream to, string status, byte[] page, string more = "")
    {
        byte[] head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}{Line}Content-Type: text/html; charset=utf-8{Line}Content-Length: {page.Length}{Line}Cache-Control: no-store{Line}Referrer-Policy: no-referrer{Line}X-Robots-Tag: noindex{Line}X-Content-Type-Options: nosniff{Line}{more}Connection: close{Line}{Line}");
        await to.WriteAsync(head, 0, head.Length);
        await to.WriteAsync(page, 0, page.Length);
    }
}
