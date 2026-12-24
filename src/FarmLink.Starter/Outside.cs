using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace FarmLink.Starter;

/// <summary>Lets a friend play from another house: opens the way while FarmLink's window is open, and closes it again.</summary>
/// <remarks>Off until somebody turns it on. Looks at the network every few seconds on its own thread, also while the window is minimized.</remarks>
internal static class Outside
{
    public const int FirstPhonePort = 48110, LastPhonePort = 48112;
    private static readonly (string Protocol, int Port)[] ForMoonlight = [("TCP", 47984), ("TCP", 47989), ("TCP", 48010), ("UDP", 47998), ("UDP", 47999), ("UDP", 48000)];
    private static readonly TimeSpan LookAgain = TimeSpan.FromMinutes(10), Longer = TimeSpan.FromMinutes(Router.Minutes * 0.4), TryAgain = TimeSpan.FromMinutes(1);

    private static readonly object Working = new();
    private static readonly HashSet<(string Protocol, int Port)> mine = [];
    private static Router? router;
    private static Timer? timer;
    private static string home = "";
    private static DateTime lookedAt, openAt;
    private static bool isOver;

    /// <summary>Whether the first look at the router is done.</summary>
    public static bool IsKnown { get; private set; }

    /// <summary>Whether the router opens ports by itself. Then nobody has to hear about it.</summary>
    public static bool RouterHelps { get; private set; }

    /// <summary>Whether an Xbox can reach this PC from outside right now, and with which address.</summary>
    public static bool IsOpenForXbox { get; private set; }

    /// <summary>The address that the internet sees. Only for the clipboard: never show it on the screen or write it into a log.</summary>
    public static string Address { get; private set; } = "";

    /// <summary>Whether phones can reach the picture's ports directly.</summary>
    public static bool IsOpenForPhones { get; private set; }

    private static string Switch => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "friends-from-outside.txt");

    public static bool IsOn
    {
        get => File.Exists(Switch);
        set
        {
            if (value)
                File.WriteAllText(Switch, "While this file is here, friends in another house can reach the game as long as FarmLink is open.");
            else
                File.Delete(Switch);
            LookNow();
        }
    }

    public static void Start() => timer = new Timer(_ =>
    {
        Work();
        Mailbox.Keep(IsOn);
    }, null, 0, 5000);

    /// <summary>Something changed, so don't wait for the next look.</summary>
    public static void LookNow()
    {
        openAt = default;
        timer?.Change(0, 5000);
    }

    private static void Work()
    {
        if (!Monitor.TryEnter(Working)) // the last look isn't done yet
            return;
        try
        {
            if (isOver)
                return;
            bool needsDoor = IsOn && Tunnel.IsAdded && (PhonePlay.IsAdded || Mailbox.HasLink);
            if (needsDoor)
                PhoneDoor.Open(PhonePlay.Port, PhonePlay.Port + 1, onlyThisPc: StreamSetup.IsTest || !PhonePlay.IsAdded || !PhonePlay.IsAllowed);
            Tunnel.Keep(needsDoor); // also while FarmLink only waits: then the door takes nothing but the friend's question
            if (StreamSetup.IsTest && Tunnel.Address != "" && Environment.GetEnvironmentVariable("FARMLINK_TEST_LINK") is { } file && !File.Exists(file))
                File.WriteAllText(file, Tunnel.Address + PhoneDoor.LinkEnd);
            string now = Router.Network().Home;
            if (now != home || DateTime.UtcNow - lookedAt > LookAgain)
            {
                Router? found = Router.Find();
                (home, lookedAt) = (now, DateTime.UtcNow);
                if (found?.Outside != router?.Outside || found?.Home != router?.Home)
                    openAt = default;
                if (found != null || IsOn) // one lost answer doesn't mean that the ports are gone, but the address may be
                    router = found;
                (RouterHelps, IsKnown) = (found != null, true);
            }
            if (!IsOn || Mailbox.IsAsleep || router == null)
            {
                CloseAll();
                return;
            }
            if (DateTime.UtcNow < openAt)
                return;
            IsOpenForXbox = OpenAll(ForMoonlight);
            IsOpenForPhones = PhonePlay.IsAdded && OpenAll(Enumerable.Range(FirstPhonePort, LastPhonePort - FirstPhonePort + 1).Select(port => ("UDP", port)));
            RouterHelps = IsOpenForXbox;
            Address = router.Outside;
            openAt = DateTime.UtcNow + (IsOpenForXbox ? Longer : TryAgain);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Net.NetworkInformation.NetworkInformationException or System.Net.Sockets.SocketException) { } // again in a few seconds
        finally { Monitor.Exit(Working); }
    }

    /// <summary>After the phone play was added, its ports are needed too.</summary>
    public static void PhoneWasAdded() => openAt = default;

    private static bool OpenAll(IEnumerable<(string Protocol, int Port)> ports)
    {
        bool isFine = true;
        foreach ((string Protocol, int Port) port in ports)
        {
            bool isMine = mine.Contains(port);
            isFine &= router!.Open(port.Protocol, port.Port, ref isMine);
            if (isMine)
                mine.Add(port);
            else
                mine.Remove(port);
        }
        return isFine;
    }

    private static void CloseAll()
    {
        (IsOpenForXbox, IsOpenForPhones, Address) = (false, false, "");
        if (router != null)
            foreach ((string protocol, int port) in mine)
                router.Close(protocol, port);
        mine.Clear();
    }

    /// <summary>Close everything, because FarmLink ends. What the router doesn't confirm in time closes by itself a few minutes later.</summary>
    public static void Stop()
    {
        timer?.Dispose();
        Thread closing = new(() =>
        {
            lock (Working)
            {
                isOver = true;
                CloseAll();
            }
        }) { IsBackground = true };
        Thread telling = new(Mailbox.Stop) { IsBackground = true };
        closing.Start();
        telling.Start();
        DateTime end = DateTime.UtcNow.AddSeconds(6);
        closing.Join(TimeSpan.FromSeconds(6));
        if (end - DateTime.UtcNow is { Ticks: > 0 } left)
            telling.Join(left);
    }
}
