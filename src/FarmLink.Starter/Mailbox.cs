using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace FarmLink.Starter;

/// <summary>The friend's one link, which never changes, and the notes between that page and this PC.</summary>
/// <remarks>
/// This PC's address and the phone's link change, so FarmLink leaves the current ones in a free mailbox (ntfy.sh), where the friend's page on FarmLink's website finds them.
/// Both sides lock their notes with the key in the friend's link. It's behind the '#', which browsers never send, so neither the mailbox nor the website can read them.
/// The mailbox takes notes from programs, but not from web pages. So the page brings its own two notes right to <see cref="PhoneDoor"/>: that the friend wants to play, and the number that an Xbox shows.
/// </remarks>
internal static class Mailbox
{
    private const string Server = "https://ntfy.sh", TestSwitch = "--mailbox=", FriendPage = "https://farmlinkstardew.vercel.app/play#";
    public const int LongestNote = 4000;
    private const int KeyLength = 26, SignLength = 32, BlockLength = 16;
    private static readonly TimeSpan SayAgain = TimeSpan.FromMinutes(30), Together = TimeSpan.FromSeconds(4), AfterProblem = TimeSpan.FromMinutes(1), AfterRefusal = TimeSpan.FromMinutes(15), OldNote = TimeSpan.FromMinutes(10), RingPause = TimeSpan.FromSeconds(45);
    private static readonly DateTime Epoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public const string FileName = "friend-link.txt";

    private static readonly object Working = new(), Connecting = new();
    private static readonly HashSet<string> seen = [];
    private static string key = "", said = "";
    private static DateTime sayAt, notBefore, lastRing;
    private static object? answer; // to the last number from the friend's page
    private static bool isLater, isOver;

    private static string Place => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName);
    private static string? Box => !StreamSetup.IsTest ? Server : Environment.GetCommandLineArgs().FirstOrDefault(arg => arg.StartsWith(TestSwitch))?.Substring(TestSwitch.Length); // a test never writes to the real one
    private static long Now => (long)(DateTime.UtcNow - Epoch).TotalSeconds;

    /// <summary>The friend asks to play. Comes from another thread.</summary>
    public static event Action? Rang;

    /// <summary>Whether FarmLink only waits for the friend. The way into this PC is closed then.</summary>
    public static bool IsAsleep { get; set; }

    /// <summary>Whether the mailbox didn't take the last note, so the friend's page can't know where this PC is.</summary>
    public static bool HasProblem { get; private set; }

    /// <summary>Whether a link was made. Before that, nothing is ever sent.</summary>
    public static bool HasLink => File.Exists(Place);

    /// <summary>The link for the friend. Making it for the first time also starts the notes.</summary>
    public static string Link => FriendPage + Key;

    private static string Key
    {
        get
        {
            if (key == "" && File.Exists(Place))
                key = File.ReadAllText(Place).Trim();
            if (key.Length != KeyLength)
                Renew();
            return key;
        }
    }

    /// <summary>Make a new link. The old one finds nothing any more.</summary>
    public static void Renew()
    {
        if (HasLink && said != "")
            lock (Working)
                Tell(isOpen: false, isUrgent: true); // so that the old page doesn't keep an address
        string fresh = PhoneDoor.Random(KeyLength);
        File.WriteAllText(Place, fresh);
        (key, said, sayAt, notBefore) = (fresh, "", default, default);
    }

    /// <summary>"Not now" on this PC. The friend's page says so.</summary>
    public static void SayLater() => (isLater, sayAt) = (true, default);

    /// <summary>FarmLink's window was opened, by hand or for the friend.</summary>
    public static void WakeUp() => (IsAsleep, isLater, sayAt) = (false, false, default);

    /// <summary>Called every few seconds: leave a new note when something changed, and listen for the friend.</summary>
    public static void Keep(bool isOn)
    {
        if (Box == null || !HasLink || isOver || !Monitor.TryEnter(Working)) // the last note may still be on its way
            return;
        try
        {
            if (!isOn)
            {
                if (said != "")
                    Tell(isOpen: false, isUrgent: true);
                said = "";
                return;
            }
            Tell(isOpen: true);
        }
        finally { Monitor.Exit(Working); }
    }

    /// <summary>FarmLink ends, so the friend's page shouldn't wait for it.</summary>
    public static void Stop()
    {
        lock (Working)
        {
            isOver = true;
            if (said != "")
                Tell(isOpen: false, isUrgent: true);
        }
    }

    private static void Tell(bool isOpen, bool isUrgent = false)
    {
        Dictionary<string, object?> note = new()
        {
            ["open"] = isOpen && !IsAsleep, ["waits"] = isOpen && IsAsleep, ["later"] = isLater,
            ["hasPhone"] = PhonePlay.IsAdded && Tunnel.IsAdded, ["phone"] = isOpen && !IsAsleep && PhonePlay.IsRunning && Tunnel.Address != "" ? Tunnel.Address + PhoneDoor.LinkEnd : "",
            ["door"] = isOpen && Tunnel.Address != "" ? Tunnel.Address + PhoneDoor.FriendPath : "",
            ["xbox"] = isOpen && Outside.IsOpenForXbox ? Outside.Address : "", ["canXbox"] = Outside.RouterHelps, ["takesPin"] = StreamLogin.IsOurs, ["pin"] = answer,
        };
        string now = new JavaScriptSerializer().Serialize(note);
        if (now == said ? DateTime.UtcNow < sayAt : !isUrgent && DateTime.UtcNow < notBefore)
            return;
        try
        {
            note["at"] = Now;
            Send("pc", note);
            (said, sayAt, notBefore, HasProblem) = (now, DateTime.UtcNow + SayAgain, DateTime.UtcNow + Together, false); // the tunnel and the ports come one after the other
        }
        catch (Exception ex) when (ex is WebException or IOException)
        {
            sayAt = notBefore = DateTime.UtcNow + (((ex as WebException)?.Response as HttpWebResponse)?.StatusCode == (HttpStatusCode)429 ? AfterRefusal : AfterProblem);
            (said, HasProblem) = (now, true); // it was tried
        }
    }

    // ----- what the friend's page says

    /// <summary>A note that came through the door. False if it isn't from the friend's page.</summary>
    public static bool Take(string text)
    {
        if (!HasLink || !Outside.IsOn || Unlock(text) is not { } note || !note.TryGetValue("at", out object at) || at is not (int or long) || Math.Abs(Now - Convert.ToInt64(at)) > OldNote.TotalSeconds)
            return false;
        System.Threading.Tasks.Task.Run(() => Hear(note, Convert.ToInt64(at))); // the page gets the answer through the mailbox
        return true;
    }

    private static void Hear(Dictionary<string, object> note, long at)
    {
        string? what = note.TryGetValue("is", out object kind) ? kind as string : null;
        if (what == "ring" && DateTime.UtcNow - lastRing > RingPause)
        {
            (lastRing, isLater) = (DateTime.UtcNow, false);
            Rang?.Invoke();
        }
        if (what == "pin" && note.TryGetValue("pin", out object number) && number is string pin && pin.Length == 4 && pin.All(digit => digit is >= '0' and <= '9') && !IsAsleep && Monitor.TryEnter(Connecting))
        {
            bool isRight = false;
            try { isRight = StreamLogin.IsOurs && StreamLogin.ConnectXbox(pin); }
            catch (Exception ex) when (ex is WebException or IOException or InvalidOperationException) { }
            finally { Monitor.Exit(Connecting); }
            answer = new Dictionary<string, object> { ["at"] = at, ["isRight"] = isRight };
            lock (Working)
                Tell(isOpen: true, isUrgent: true);
        }
    }

    // ----- the mailbox

    private static byte[] Secret(string use)
    {
        using HMACSHA256 hash = new(Encoding.UTF8.GetBytes(Key));
        return hash.ComputeHash(Encoding.UTF8.GetBytes(use));
    }

    /// <summary>Where the notes of one side are. Nobody can guess it without the link.</summary>
    private static string Name(string side) => $"{Box}/fl{string.Concat(Secret("box " + side).Take(20).Select(part => part.ToString("x2")))}";

    private static void Send(string side, object note)
    {
        byte[] body = Encoding.ASCII.GetBytes(Lock(new JavaScriptSerializer().Serialize(note)));
        HttpWebRequest request = Request(Name(side));
        request.Method = "POST";
        request.Headers["Firebase"] = "no"; // it doesn't have to reach any app
        request.ContentLength = body.Length;
        using (Stream to = request.GetRequestStream())
            to.Write(body, 0, body.Length);
        request.GetResponse().Dispose();
    }

    private static HttpWebRequest Request(string address)
    {
        HttpWebRequest request = WebRequest.CreateHttp(address);
        request.UserAgent = "FarmLink";
        request.Timeout = request.ReadWriteTimeout = 15_000;
        request.ServicePoint.ConnectionLimit = 6;
        request.ServicePoint.Expect100Continue = false;
        return request;
    }

    /// <summary>Lock a note so that only the other side can read it, and nobody can change it.</summary>
    private static string Lock(string text)
    {
        using Aes aes = Aes.Create();
        aes.Key = Secret("lock");
        aes.GenerateIV();
        using ICryptoTransform work = aes.CreateEncryptor();
        byte[] plain = Encoding.UTF8.GetBytes(text), locked = [.. aes.IV, .. work.TransformFinalBlock(plain, 0, plain.Length)];
        return Convert.ToBase64String([.. locked, .. Sign(locked)]);
    }

    private static Dictionary<string, object>? Unlock(string text)
    {
        try
        {
            byte[] all = Convert.FromBase64String(text);
            if (all.Length < 2 * BlockLength + SignLength || all.Length > LongestNote)
                return null;
            byte[] locked = all.Take(all.Length - SignLength).ToArray();
            if (Sign(locked).Zip(all.Skip(locked.Length), (right, offered) => right ^ offered).Aggregate(0, (sum, part) => sum | part) != 0)
                return null;
            lock (seen)
                if (!seen.Add(Convert.ToBase64String(locked, 0, BlockLength))) // the same note twice
                    return null;
            using Aes aes = Aes.Create();
            (aes.Key, aes.IV) = (Secret("lock"), locked.Take(BlockLength).ToArray());
            using ICryptoTransform work = aes.CreateDecryptor();
            return new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(work.TransformFinalBlock(locked, BlockLength, locked.Length - BlockLength))) as Dictionary<string, object>;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException or InvalidOperationException) { return null; }
    }

    private static byte[] Sign(byte[] locked)
    {
        using HMACSHA256 hash = new(Secret("sign"));
        return hash.ComputeHash(locked);
    }
}
