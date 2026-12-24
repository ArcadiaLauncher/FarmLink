using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace FarmLink.Starter;

/// <summary>FarmLink's own login for Sunshine, so that nobody has to make one up, and PINs can be typed right here.</summary>
/// <remarks>Windows encrypts the password for this user. It only ever goes to Sunshine on this PC.</remarks>
internal static class StreamLogin
{
    public const string User = "farmlink-app", FileName = "stream-login.txt", PasswordSwitch = "--login=";
    private const string PortSwitch = "--stream-page=";
    private const int NoPort = 9; // nothing answers there, so a test can never ask the real Sunshine
    private static readonly TimeSpan DeviceLimit = TimeSpan.FromSeconds(8), SettleTime = TimeSpan.FromMinutes(3);
    private static readonly UTF8Encoding NoMark = new(false);

    /// <summary>A device that waits for its PIN to be typed.</summary>
    private sealed class Waiting(string id, string name)
    {
        public readonly string Id = id, Name = name;
    }

    private static string Place => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName);

    /// <summary>The port of Sunshine's page. The tests have a Sunshine of their own.</summary>
    public static int Port => !StreamSetup.IsTest ? 47990 : Environment.GetCommandLineArgs().FirstOrDefault(arg => arg.StartsWith(PortSwitch)) is { } port ? int.Parse(port.Substring(PortSwitch.Length)) : NoPort;

    /// <summary>Whether FarmLink can type PINs itself. Somebody who set up Sunshine before has a login that only they know.</summary>
    public static bool IsOurs => Password != null && StreamSetup.LoginName == User;

    public static string? Password
    {
        get
        {
            try { return File.Exists(Place) ? Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(File.ReadAllText(Place)), null, DataProtectionScope.CurrentUser)) : null; }
            catch (Exception ex) when (ex is CryptographicException or FormatException or IOException or UnauthorizedAccessException) { return null; } // from another PC or user
        }
    }

    /// <summary>Make up a password and remember it. Sunshine gets it from <see cref="StreamSetup.Run"/>.</summary>
    public static string Renew()
    {
        byte[] random = new byte[24];
        using (RandomNumberGenerator source = RandomNumberGenerator.Create())
            source.GetBytes(random);
        string password = string.Concat(random.Select(part => part.ToString("x2")));
        File.WriteAllText(Place, Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.CurrentUser)));
        return password;
    }

    /// <summary>Without it, FarmLink offers to make a new login.</summary>
    public static void Forget() => File.Delete(Place);

    /// <summary>Whether an Xbox shows a PIN right now.</summary>
    public static bool IsXboxWaiting => Ask().Any(IsXbox);

    private static bool IsXbox(Waiting device) => !device.Name.Equals(StreamSetup.PhoneName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Type the PIN of the phone's page. It only fits the page that showed it.</summary>
    public static bool ConnectPhone(string pin) => Connect(pin, StreamSetup.PhoneName, device => !IsXbox(device));

    public static bool ConnectXbox(string pin)
    {
        string[] known = StreamSetup.Devices;
        return Connect(pin, Enumerable.Range(1, 99).Select(number => number == 1 ? "Xbox" : $"Xbox {number}").First(name => !known.Contains(name)), IsXbox);
    }

    /// <summary>Give Sunshine the PIN. It says yes after about 2 seconds, and no after 12.</summary>
    private static bool Connect(string pin, string name, Func<Waiting, bool> isMeant)
    {
        for (Stopwatch waiting = Stopwatch.StartNew(); waiting.Elapsed < DeviceLimit; Thread.Sleep(250))
            if (Ask().LastOrDefault(isMeant) is { } device)
                return Send(new Dictionary<string, object> { ["pairing_id"] = device.Id, ["pin"] = pin, ["name"] = name }) is Dictionary<string, object> answer
                    && answer.TryGetValue("status", out object status) && string.Equals(Convert.ToString(status), "true", StringComparison.OrdinalIgnoreCase);
        return false;
    }

    private static Waiting[] Ask()
    {
        try
        {
            return Send(null) is Dictionary<string, object> answer && answer.TryGetValue("pairings", out object list) && list is object[] all
                ? all.OfType<Dictionary<string, object>>().Select(one => new Waiting(Convert.ToString(one["id"]), one.TryGetValue("name", out object name) ? Convert.ToString(name) : "")).ToArray() : [];
        }
        catch (Exception ex) when (ex is WebException or IOException or ArgumentException or InvalidOperationException or KeyNotFoundException) { return []; } // it's restarting
    }

    private static object? Send(Dictionary<string, object>? what)
    {
        if (!IsOurs)
            return null;
        JavaScriptSerializer json = new();
        HttpWebRequest request = WebRequest.CreateHttp($"https://127.0.0.1:{Port}/api/pin");
        request.Proxy = null;
        request.AllowAutoRedirect = false;
        request.Timeout = request.ReadWriteTimeout = what == null ? 5_000 : 30_000;
        request.ServerCertificateValidationCallback = (_, _, _, _) => true; // it's on this PC, with a certificate that it made itself
        request.Headers["Authorization"] = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{User}:{Password}"));
        request.Headers["Origin"] = $"https://localhost:{Port}"; // Sunshine only listens to its own page
        if (what != null)
        {
            byte[] body = NoMark.GetBytes(json.Serialize(what));
            request.Method = "POST";
            request.ContentType = "application/json";
            request.ContentLength = body.Length;
            using Stream to = request.GetRequestStream();
            to.Write(body, 0, body.Length);
        }
        using WebResponse answer = Answer(request);
        using StreamReader reader = new(answer.GetResponseStream());
        return json.DeserializeObject(reader.ReadToEnd());
    }

    private static WebResponse Answer(HttpWebRequest request)
    {
        try { return request.GetResponse(); }
        catch (WebException ex) when (ex.Response is HttpWebResponse { StatusCode: HttpStatusCode.Unauthorized })
        {
            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(Place) > SettleTime) // before that, Sunshine may still run with the old login
                Forget(); // somebody changed the login on Sunshine's page
            throw;
        }
    }
}
