using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace NbtClassic.Core
{
    public sealed class DiscoveryResult
    {
        public string Gateway { get; set; } = "";
        public string Vin { get; set; } = "";
        public string LocalAddress { get; set; } = "";
        public string RawIdent { get; set; } = "";
        public bool HasDiagAddress { get; set; }
    }

    /// <summary>Where SSH answers: address and port (22 = permanent, 31 = opened by the USB stick while it is in).</summary>
    public sealed class SshEndpoint
    {
        public string Host { get; set; } = "";
        public int Port { get; set; }

        public override string ToString()
        {
            return Host + ":" + Port;
        }
    }

    /// <summary>Diagnostic network: link-local adapters, HSFZ vehicle identification (UDP 6811), TCP port probe.</summary>
    public static class DiagNet
    {
        public const int AnnouncePort = 6811;
        /// <summary>Usual address of the original NBT on the ENET cable (README of JayJay3071/nbt-android-auto).</summary>
        public const string DefaultHost = "169.254.199.99";
        public const int SshPort = 22;
        /// <summary>Port opened by the USB "UPDxxxxx.bin" method while the stick is in (Bimmerfest guide).</summary>
        public const int UsbSshPort = 31;
        /// <summary>
        /// SSH of the package itself (valinet/nbt-aacp since 2026.12.24.150, docs/REMOTE.md): switched on in the car, on the web
        /// interface's port and with its login. BMW's own SSH can stay locked.
        /// </summary>
        public const int PackageSshPort = 8000;
        /// <summary>After an answer without SSH (only the web interface is on) the automatic search leaves the port alone for a while.</summary>
        private const int NoSshPauseSeconds = 60;
        private static DateTime _noPackageSshUntil = DateTime.MinValue;

        private static bool _adapterErrorLogged;

        public static List<IPAddress> LinkLocalAddresses()
        {
            var list = new List<IPAddress>();
            NetworkInterface[] all;
            try
            {
                all = NetworkInterface.GetAllNetworkInterfaces();
            }
            catch (NetworkInformationException ex)
            {
                if (!_adapterErrorLogged)
                {
                    _adapterErrorLogged = true;
                    Log.Write(L.T("Elenco delle schede di rete non leggibile: ", "Network adapter list not readable: ") + ex.Message);
                }
                return list;
            }
            foreach (NetworkInterface ni in all)
            {
                if (ni.OperationalStatus != OperationalStatus.Up)
                {
                    continue;
                }
                foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork)
                    {
                        continue;
                    }
                    byte[] b = ua.Address.GetAddressBytes();
                    if (b[0] == 169 && b[1] == 254)
                    {
                        list.Add(ua.Address);
                    }
                }
            }
            return list;
        }

        /// <summary>
        /// HSFZ vehicle identification: 6 bytes (length 0, control word 0x0011) broadcast to 169.254.255.255:6811 from
        /// every link-local address, the same request the installer of JayJay3071 sends. All answers that come within the
        /// time are collected; the gateway is the first one that carries "DIAGADR" and is not the head unit itself
        /// (excludeHost), as in find_gateway of nbt_aa_installer.py. Null if nobody answers.
        /// </summary>
        public static DiscoveryResult? Discover(int timeoutMs, string excludeHost = "")
        {
            byte[] request = { 0x00, 0x00, 0x00, 0x00, 0x00, 0x11 };
            DiscoveryResult? fallback = null;
            foreach (IPAddress local in LinkLocalAddresses())
            {
                try
                {
                    using var udp = new UdpClient(new IPEndPoint(local, 0));
                    udp.EnableBroadcast = true;
                    udp.Send(request, request.Length, new IPEndPoint(IPAddress.Parse("169.254.255.255"), AnnouncePort));
                    DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
                    while (DateTime.UtcNow < end)
                    {
                        int left = (int)Math.Max(50, (end - DateTime.UtcNow).TotalMilliseconds);
                        udp.Client.ReceiveTimeout = left;
                        var remote = new IPEndPoint(IPAddress.Any, 0);
                        byte[] answer;
                        try
                        {
                            answer = udp.Receive(ref remote);
                        }
                        catch (SocketException)
                        {
                            break;
                        }
                        DiscoveryResult r = ParseIdent(answer);
                        r.Gateway = remote.Address.ToString();
                        r.LocalAddress = local.ToString();
                        if (r.Gateway == excludeHost)
                        {
                            continue;
                        }
                        if (r.HasDiagAddress)
                        {
                            return r;
                        }
                        fallback ??= r;
                    }
                }
                catch (SocketException)
                {
                    // no answer on this adapter
                }
            }
            return fallback;
        }

        public static DiscoveryResult ParseIdent(byte[] answer)
        {
            var r = new DiscoveryResult();
            if (answer.Length > 6)
            {
                string ident = Encoding.Latin1.GetString(answer, 6, answer.Length - 6);
                r.RawIdent = ident;
                r.HasDiagAddress = ident.Contains("DIAGADR", StringComparison.Ordinal);
                int i = ident.IndexOf("BMWVIN", StringComparison.Ordinal);
                if (i >= 0 && ident.Length >= i + 6 + 17)
                {
                    r.Vin = ident.Substring(i + 6, 17);
                }
            }
            return r;
        }

        /// <summary>
        /// UDS 11 01 (hardReset) to the head unit (0x63) through HSFZ port 6801 of the car's gateway: the same request as
        /// reset_from_laptop() of nbt_aa_installer.py 2026.12.14. StepException unless the head unit accepts it.
        /// </summary>
        public static void ResetHeadUnit(string gateway)
        {
            const int waitMs = 5000;
            byte[] request = { 0, 0, 0, 4, 0, 1, 0xF4, 0x63, 0x11, 0x01 };
            byte[] alive = { 0, 0, 0, 1, 0, 0x13, 0xF4 };
            try
            {
                using var c = new TcpClient(AddressFamily.InterNetwork);
                if (!c.ConnectAsync(IPAddress.Parse(gateway), 6801).Wait(waitMs))
                {
                    throw new StepException(L.T("Il gateway non risponde: ", "The gateway does not answer: ") + gateway);
                }
                NetworkStream s = c.GetStream();
                s.Write(request, 0, request.Length);
                int busy = 0;
                DateTime end = DateTime.UtcNow.AddMilliseconds(waitMs);
                while (DateTime.UtcNow < end)
                {
                    byte[] head = ReadExact(s, 6, end);
                    int length = (head[0] << 24) | (head[1] << 16) | (head[2] << 8) | head[3];
                    int control = (head[4] << 8) | head[5];
                    if (length < 0 || length > 4096)
                    {
                        throw new StepException(L.T("Risposta non valida dal gateway.", "Invalid answer from the gateway."));
                    }
                    byte[] body = ReadExact(s, length, end);
                    if (control == 0x12)
                    {
                        s.Write(alive, 0, alive.Length);
                        continue;
                    }
                    if (control != 1 || body.Length < 4)
                    {
                        continue;
                    }
                    if (body[2] == 0x51 && body[3] == 0x01)
                    {
                        return;
                    }
                    if (body.Length >= 5 && body[2] == 0x7F && body[3] == 0x11 && (body[4] == 0x78 || (body[4] == 0x21 && busy < 3)))
                    {
                        if (body[4] == 0x21)
                        {
                            busy++;
                            System.Threading.Thread.Sleep(250);
                            s.Write(request, 0, request.Length);
                        }
                        end = DateTime.UtcNow.AddMilliseconds(waitMs);
                        continue;
                    }
                    throw new StepException(L.T("La testata ha rifiutato il riavvio: ", "The head unit refused the restart: ") + BitConverter.ToString(body, 2));
                }
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is SocketException || ex is AggregateException)
            {
                throw new StepException(L.T("Riavvio non confermato dal gateway ", "Restart not confirmed by the gateway ") + gateway + ": " + ex.GetBaseException().Message);
            }
            throw new StepException(L.T("Nessuna risposta dal gateway ", "No answer from the gateway ") + gateway);
        }

        private static byte[] ReadExact(NetworkStream s, int count, DateTime end)
        {
            var data = new byte[count];
            int got = 0;
            while (got < count)
            {
                s.ReadTimeout = (int)Math.Max(1, (end - DateTime.UtcNow).TotalMilliseconds);
                int n = s.Read(data, got, count - got);
                if (n <= 0)
                {
                    throw new System.IO.IOException(L.T("collegamento chiuso", "connection closed"));
                }
                got += n;
            }
            return data;
        }

        public static bool PortOpen(string host, int port, int timeoutMs)
        {
            try
            {
                using var c = new TcpClient();
                Task t = c.ConnectAsync(host, port);
                return t.Wait(timeoutMs) && c.Connected;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static List<string> Candidates(string configured)
        {
            var hosts = new List<string>();
            if (!string.IsNullOrWhiteSpace(configured))
            {
                hosts.Add(configured.Trim());
            }
            hosts.Add(DefaultHost);
            return hosts.Distinct().ToList();
        }

        /// <summary>First address where the port answers, or null.</summary>
        public static string? FindPort(string configured, int port, int timeoutMs)
        {
            foreach (string h in Candidates(configured))
            {
                if (PortOpen(h, port, timeoutMs))
                {
                    return h;
                }
            }
            return null;
        }

        /// <summary>First address where port 8000 answers as SSH, or null. The port is open for a browser too, so the answer counts.</summary>
        public static string? FindPackageSsh(string configured, int timeoutMs, out bool webOnly)
        {
            webOnly = false;
            foreach (string h in Candidates(configured))
            {
                if (!PortOpen(h, PackageSshPort, timeoutMs))
                {
                    continue;
                }
                if (SpeaksSsh(h, PackageSshPort))
                {
                    return h;
                }
                webOnly = true;
            }
            return null;
        }

        /// <summary>
        /// Says what an SSH client says first and looks for the server's "SSH-". nbt_remote decides by the client's first bytes
        /// and starts its SSH server only then, so waiting for the server's line would take longer.
        /// </summary>
        private static bool SpeaksSsh(string host, int port)
        {
            try
            {
                using var c = new TcpClient();
                if (!c.ConnectAsync(host, port).Wait(3000))
                {
                    return false;
                }
                NetworkStream s = c.GetStream();
                s.Write(System.Text.Encoding.ASCII.GetBytes("SSH-2.0-NBTCompanionClassic\r\n"));
                return System.Text.Encoding.ASCII.GetString(ReadExact(s, 4, DateTime.UtcNow.AddSeconds(6))) == "SSH-";
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is SocketException || ex is AggregateException)
            {
                return false;
            }
        }

        /// <summary>SSH to use: port 22 first (permanent), then 31 (USB stick in), then 8000 (the package's own). Null if none answers.</summary>
        public static SshEndpoint? FindSsh(string configured, int timeoutMs)
        {
            string? h = FindPort(configured, SshPort, timeoutMs);
            if (h != null)
            {
                return new SshEndpoint { Host = h, Port = SshPort };
            }
            h = FindPort(configured, UsbSshPort, timeoutMs);
            if (h != null)
            {
                return new SshEndpoint { Host = h, Port = UsbSshPort };
            }
            if (DateTime.UtcNow < _noPackageSshUntil)
            {
                return null;
            }
            h = FindPackageSsh(configured, timeoutMs, out bool webOnly);
            if (webOnly)
            {
                _noPackageSshUntil = DateTime.UtcNow.AddSeconds(NoSshPauseSeconds);
            }
            return h != null ? new SshEndpoint { Host = h, Port = PackageSshPort } : null;
        }
    }
}
