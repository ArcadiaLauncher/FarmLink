using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace FarmLink.Starter;

/// <summary>Asks the home's router to lead a port to this PC, so that nobody has to open the router's own page (UPnP).</summary>
/// <remarks>Finding it only asks questions and changes nothing. Every port is asked for a few minutes at a time, so it closes by itself after a crash.</remarks>
internal sealed class Router
{
    public const int Minutes = 10;
    private const string Name = "FarmLink", TestSwitch = "--router=";
    private const int Fine = 200, OnlyForever = 725;
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(2.5);

    private readonly string control, kind;

    /// <summary>This PC's address in the house, and the address that the internet sees.</summary>
    public readonly string Home, Outside;

    private Router(string control, string kind, string home)
    {
        (this.control, this.kind, this.Home) = (control, kind, home);
        this.Outside = this.Ask("GetExternalIPAddress").Answer?.SelectSingleNode("//NewExternalIPAddress")?.InnerText.Trim() ?? "";
    }

    // ----- finding it

    /// <summary>The router, if programs may open ports in it and the home has an address of its own. Null otherwise.</summary>
    public static Router? Find()
    {
        (string home, string gateway) = Network();
        if (home == "")
            return null;
        IEnumerable<string> places = StreamSetup.IsTest // a test never talks to the real one
            ? Environment.GetCommandLineArgs().Where(arg => arg.StartsWith(TestSwitch)).Select(arg => arg.Substring(TestSwitch.Length))
            : Places(home, gateway);
        foreach (string place in places)
        {
            try
            {
                foreach (XmlNode service in Read(Get(place)).SelectNodes("//service")!)
                {
                    string kind = service.SelectSingleNode("serviceType")?.InnerText.Trim() ?? "", control = service.SelectSingleNode("controlURL")?.InnerText.Trim() ?? "";
                    if (!Regex.IsMatch(kind, "^urn:schemas-upnp-org:service:WAN(IP|PPP)Connection:[12]$") || new Uri(new Uri(place), control) is not { } where || where.Host != new Uri(place).Host)
                        continue;
                    Router router = new(where.AbsoluteUri, kind, home);
                    if (IsPublic(router.Outside))
                        return router;
                }
            }
            catch (Exception ex) when (ex is WebException or XmlException or IOException or UriFormatException) { } // it doesn't speak this language
        }
        return null;
    }

    /// <summary>This PC's address in the house and the router's.</summary>
    public static (string Home, string Gateway) Network()
    {
        foreach (IPInterfaceProperties network in NetworkInterface.GetAllNetworkInterfaces().Where(network => network.OperationalStatus == OperationalStatus.Up).Select(network => network.GetIPProperties()))
        {
            IPAddress? gateway = network.GatewayAddresses.Select(found => found.Address).FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork);
            IPAddress? home = network.UnicastAddresses.Select(found => found.Address).FirstOrDefault(address => address.AddressFamily == AddressFamily.InterNetwork);
            if (gateway != null && home != null)
                return (home.ToString(), gateway.ToString());
        }
        return ("", "");
    }

    /// <summary>Where the router describes itself. Only answers from the router itself count, not from other devices in the house.</summary>
    private static List<string> Places(string home, string gateway)
    {
        List<string> places = [];
        try
        {
            using UdpClient line = new(new IPEndPoint(IPAddress.Parse(home), 0));
            foreach (string version in new[] { "2", "1" })
                foreach (string to in new[] { "239.255.255.250", gateway })
                {
                    byte[] question = Encoding.ASCII.GetBytes($"M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 1\r\nST: urn:schemas-upnp-org:device:InternetGatewayDevice:{version}\r\n\r\n");
                    line.Send(question, question.Length, to, 1900);
                }
            for (DateTime end = DateTime.UtcNow + AnswerLimit; DateTime.UtcNow < end;)
            {
                line.Client.ReceiveTimeout = Math.Max(1, (int)(end - DateTime.UtcNow).TotalMilliseconds);
                IPEndPoint from = new(IPAddress.Any, 0);
                Match place = Regex.Match(Encoding.ASCII.GetString(line.Receive(ref from)), @"^location:\s*(http://\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                if (from.Address.ToString() != gateway || !place.Success || !Uri.TryCreate(place.Groups[1].Value, UriKind.Absolute, out Uri found) || found.Host != gateway)
                    continue;
                if (!places.Contains(found.AbsoluteUri))
                    places.Add(found.AbsoluteUri);
                end = end < DateTime.UtcNow.AddMilliseconds(300) ? end : DateTime.UtcNow.AddMilliseconds(300); // its other answers come right after the first
            }
        }
        catch (SocketException) { } // nobody answered in time
        return places;
    }

    /// <summary>Whether the internet can reach this address. If not, there is a second router or the provider shares one address between homes.</summary>
    private static bool IsPublic(string address)
    {
        if (!IPAddress.TryParse(address, out IPAddress parsed) || parsed.AddressFamily != AddressFamily.InterNetwork)
            return false;
        byte[] part = parsed.GetAddressBytes();
        return !(part[0] is 0 or 10 or 127 or >= 224 || (part[0] == 172 && part[1] is >= 16 and < 32) || (part[0] == 192 && part[1] == 168) || (part[0] == 169 && part[1] == 254) || (part[0] == 100 && part[1] is >= 64 and < 128));
    }

    // ----- opening and closing ports

    /// <summary>Lead a port to this PC for some minutes, or for some more. False if the router refuses or another device has it.</summary>
    /// <param name="isMine">Whether FarmLink opened it. A port that somebody opened by hand stays as it is.</param>
    public bool Open(string protocol, int port, ref bool isMine)
    {
        (int code, XmlNode? entry) = this.Ask("GetSpecificPortMappingEntry", Which(protocol, port));
        if (code == Fine && entry != null)
        {
            bool isHere = entry.SelectSingleNode("//NewInternalClient")?.InnerText.Trim() == this.Home;
            isMine |= entry.SelectSingleNode("//NewPortMappingDescription")?.InnerText.Trim() == Name;
            if (!isMine)
                return isHere;
            if (!isHere)
                this.Close(protocol, port); // this PC had another address before
        }
        int answer = this.Add(protocol, port, Minutes * 60);
        if (answer == OnlyForever)
            answer = this.Add(protocol, port, 0);
        if (answer != Fine && code == Fine) // some routers can't make it longer
        {
            this.Close(protocol, port);
            answer = this.Add(protocol, port, Minutes * 60);
        }
        return isMine = answer == Fine;
    }

    /// <summary>Close a port that <see cref="Open"/> opened. Some routers refuse the usual way, so there are three.</summary>
    public bool Close(string protocol, int port)
    {
        Func<int>[] ways =
        [
            () => this.Ask("DeletePortMapping", Which(protocol, port)).Code,
            () => this.Ask("DeletePortMappingRange", ("NewStartPort", $"{port}"), ("NewEndPort", $"{port}"), ("NewProtocol", protocol), ("NewManage", "0")).Code,
            () => this.Add(protocol, port, 1),
        ];
        foreach (Func<int> way in ways)
            if (way() == Fine)
                return true;
        return false;
    }

    private int Add(string protocol, int port, int seconds) => this.Ask("AddPortMapping",
        [.. Which(protocol, port), ("NewInternalPort", $"{port}"), ("NewInternalClient", this.Home), ("NewEnabled", "1"), ("NewPortMappingDescription", Name), ("NewLeaseDuration", $"{seconds}")]).Code;

    private static (string, string)[] Which(string protocol, int port) => [("NewRemoteHost", ""), ("NewExternalPort", $"{port}"), ("NewProtocol", protocol)];

    // ----- talking to it

    private (int Code, XmlNode? Answer) Ask(string what, params (string Name, string Value)[] values)
    {
        string question = $"<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:{what} xmlns:u=\"{this.kind}\">"
            + string.Concat(values.Select(value => $"<{value.Name}>{SecurityElement.Escape(value.Value)}</{value.Name}>")) + $"</u:{what}></s:Body></s:Envelope>";
        try
        {
            HttpWebRequest request = Request(this.control);
            request.Method = "POST";
            request.ContentType = "text/xml; charset=\"utf-8\"";
            request.Headers["SOAPAction"] = $"\"{this.kind}#{what}\"";
            byte[] body = Encoding.UTF8.GetBytes(question);
            using (Stream to = request.GetRequestStream())
                to.Write(body, 0, body.Length);
            return (Fine, Read(Text(request.GetResponse())));
        }
        catch (WebException ex) when (ex.Response != null) { return (int.TryParse(Regex.Match(Text(ex.Response), @"<errorCode>\s*(\d+)").Groups[1].Value, out int code) ? code : 0, null); }
        catch (Exception ex) when (ex is WebException or IOException or XmlException) { return (0, null); }
    }

    private static HttpWebRequest Request(string place)
    {
        HttpWebRequest request = WebRequest.CreateHttp(place);
        request.Proxy = null;
        request.KeepAlive = false;
        request.AllowAutoRedirect = false;
        request.Timeout = request.ReadWriteTimeout = 3000;
        request.ServicePoint.Expect100Continue = false;
        return request;
    }

    private static string Get(string place) => Text(Request(place).GetResponse());

    private static string Text(WebResponse response)
    {
        using (response)
        using (StreamReader reader = new(response.GetResponseStream()))
            return reader.ReadToEnd();
    }

    /// <summary>Read it without the names' prefixes, which every router chooses differently.</summary>
    private static XmlDocument Read(string text)
    {
        XmlDocument document = new() { XmlResolver = null };
        using XmlReader reader = XmlReader.Create(new StringReader(Regex.Replace(text.Trim(), @"\sxmlns(:\w+)?\s*=\s*(""[^""]*""|'[^']*')|(?<=</?)\w+:|\s\w+:(?=\w+\s*=)", match => match.Value.EndsWith(":") && char.IsWhiteSpace(match.Value[0]) ? " " : "")),
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1_000_000 });
        document.Load(reader);
        return document;
    }
}
