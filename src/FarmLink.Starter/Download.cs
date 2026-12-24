using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace FarmLink.Starter;

/// <summary>Gets the free programs that FarmLink needs from their own pages, always in the version that it was tested with.</summary>
internal static class Download
{
    private const string TestSwitch = "--downloads=";

    /// <summary>The tests have a server of their own, so they download nothing from the internet.</summary>
    private static string? TestServer => StreamSetup.IsTest ? Environment.GetCommandLineArgs().FirstOrDefault(arg => arg.StartsWith(TestSwitch))?.Substring(TestSwitch.Length) : null;

    /// <summary>Download a file and refuse it if it isn't exactly the expected one.</summary>
    public static async Task Get(string address, string fingerprint, string file, Action<int> tellPercent)
    {
        string part = file + ".part";
        HttpWebRequest request = WebRequest.CreateHttp(TestServer is { } server ? server + address.Substring(address.LastIndexOf('/')) : address);
        request.UserAgent = "FarmLink";
        using (WebResponse answer = await request.GetResponseAsync())
        using (Stream from = answer.GetResponseStream())
        using (FileStream to = File.Create(part))
        {
            byte[] piece = new byte[1 << 17];
            long done = 0;
            for (int count; (count = await from.ReadAsync(piece, 0, piece.Length)) > 0;)
            {
                await to.WriteAsync(piece, 0, count);
                done += count;
                tellPercent((int)(100 * done / Math.Max(done, answer.ContentLength)));
            }
        }
        await Task.Run(() =>
        {
            using (FileStream complete = File.OpenRead(part))
                if (!IsRight(complete, fingerprint))
                    throw new InvalidOperationException("The download isn't complete or was changed on the way. Please try again.");
            File.Delete(file);
            File.Move(part, file);
        });
    }

    public static bool IsRight(Stream file, string fingerprint)
    {
        using SHA256 sha = SHA256.Create();
        return string.Concat(sha.ComputeHash(file).Select(part => part.ToString("x2"))) == fingerprint;
    }
}
