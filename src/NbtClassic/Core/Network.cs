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

        /// <summary>SSH to use: port 22 first (permanent), then 31 (USB stick in). Null if neither answers.</summary>
        public static SshEndpoint? FindSsh(string configured, int timeoutMs)
        {
            string? h = FindPort(configured, SshPort, timeoutMs);
            if (h != null)
            {
                return new SshEndpoint { Host = h, Port = SshPort };
            }
            h = FindPort(configured, UsbSshPort, timeoutMs);
            return h != null ? new SshEndpoint { Host = h, Port = UsbSshPort } : null;
        }
    }
}
