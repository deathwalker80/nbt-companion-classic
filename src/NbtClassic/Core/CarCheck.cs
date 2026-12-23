using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace NbtClassic.Core
{
    /// <summary>A wired network adapter of this PC, as the check needs it.</summary>
    public sealed class AdapterInfo
    {
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public bool Up { get; set; }
        /// <summary>Adapter made by a program (VPN, virtual machine): never the car's cable.</summary>
        public bool Virtual { get; set; }
        public List<string> Addresses { get; } = new List<string>();

        public bool LinkLocal
        {
            get { return Addresses.Any(a => a.StartsWith("169.254.", StringComparison.Ordinal)); }
        }
    }

    public enum LinkProblem
    {
        None,
        NoAdapter,
        CableOff,
        OtherAddress,
        CarSilent,
        SshClosed,
    }

    /// <summary>
    /// Why the head unit is not reached, in plain words with what to do: PC adapter, cable, address, car, SSH. It only looks
    /// at what the search already found and at the adapters of this PC; nothing is sent to the car.
    /// </summary>
    public sealed class CarCheck
    {
        private static readonly string[] VirtualWords =
        {
            "virtual", "vmware", "virtualbox", "hyper-v", "vethernet", "vpn", "tap-", "tap adapter", "wintun", "wireguard", "tailscale", "zerotier",
            "hamachi", "loopback", "npcap", "bluetooth", "wi-fi direct", "fortinet", "anyconnect", "openvpn",
        };

        public LinkProblem Problem { get; private set; }
        public string Title { get; private set; } = "";
        public List<string> Steps { get; } = new List<string>();

        public static bool IsVirtual(string name, string description)
        {
            string s = (name + " " + description).ToLowerInvariant();
            return VirtualWords.Any(w => s.Contains(w));
        }

        /// <summary>Wired adapters of the PC (Ethernet type), with their IPv4 addresses.</summary>
        public static List<AdapterInfo> ReadAdapters()
        {
            var list = new List<AdapterInfo>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.NetworkInterfaceType != NetworkInterfaceType.Ethernet && ni.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet
                        && ni.NetworkInterfaceType != NetworkInterfaceType.FastEthernetT)
                    {
                        continue;
                    }
                    var a = new AdapterInfo
                    {
                        Name = ni.Name,
                        Description = ni.Description,
                        Up = ni.OperationalStatus == OperationalStatus.Up,
                        Virtual = IsVirtual(ni.Name, ni.Description),
                    };
                    if (a.Up)
                    {
                        foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                        {
                            if (ua.Address.AddressFamily == AddressFamily.InterNetwork)
                            {
                                a.Addresses.Add(ua.Address.ToString());
                            }
                        }
                    }
                    list.Add(a);
                }
            }
            catch (NetworkInformationException ex)
            {
                Log.Write(L.T("Elenco delle schede di rete non leggibile: ", "Network adapter list not readable: ") + ex.Message);
            }
            return list;
        }

        /// <param name="adapters">Wired adapters of the PC.</param>
        /// <param name="announced">The car answered the identification request (UDP 6811).</param>
        /// <param name="sshOpen">A SSH port answered.</param>
        public static CarCheck Of(List<AdapterInfo> adapters, bool announced, bool sshOpen)
        {
            var c = new CarCheck();
            if (sshOpen)
            {
                return c;
            }
            if (announced)
            {
                c.Problem = LinkProblem.SshClosed;
                c.Title = L.T("Cavo e auto a posto: la testata risponde, ma l'SSH e' chiuso.", "Cable and car are fine: the car answers, but SSH is closed.");
                c.Steps.Add(L.T("Apri l'SSH dalla pagina 2, poi premi \"Collega\".", "Open SSH from page 2, then press \"Connect\"."));
                c.Steps.Add(L.T("L'hai gia' aperto: la testata sta ancora partendo. Aspetta due minuti col quadro acceso e premi \"Cerca la testata\".",
                    "You already opened it: the head unit is still starting. Wait two minutes with the ignition on and press \"Find the head unit\"."));
                return c;
            }
            List<AdapterInfo> real = adapters.Where(a => !a.Virtual).ToList();
            if (real.Any(a => a.Up && a.LinkLocal))
            {
                c.Problem = LinkProblem.CarSilent;
                c.Title = L.T("Il cavo e' collegato, ma l'auto non risponde.", "The cable is connected, but the car does not answer.");
                c.Steps.Add(L.T("Accendi il quadro (non basta la radio), aspetta 30 secondi e riprova.", "Switch the ignition on (radio only is not enough), wait 30 seconds and try again."));
                c.Steps.Add(L.T("Stacca e rimetti la spina OBD fino in fondo.", "Unplug the OBD plug and push it fully in again."));
                c.Steps.Add(L.T("Chiudi E-Sys, ISTA e gli altri programmi collegati all'auto.", "Close E-Sys, ISTA and any other program connected to the car."));
                c.Steps.Add(L.T("Consenti questa app nel firewall di Windows, anche sulle reti pubbliche.", "Allow this app in the Windows firewall, on public networks too."));
                return c;
            }
            List<AdapterInfo> up = real.Where(a => a.Up).ToList();
            if (up.Count > 0)
            {
                c.Problem = LinkProblem.OtherAddress;
                c.Title = L.T("Una presa di rete e' attiva, ma non ha l'indirizzo dell'auto (169.254.x.x): ", "A network port is active, but it has no address for the car (169.254.x.x): ")
                    + string.Join("; ", up.Select(a => a.Name + " " + (a.Addresses.Count > 0 ? string.Join(", ", a.Addresses) : L.T("senza indirizzo", "no address"))));
                c.Steps.Add(L.T("Controlla che quel cavo vada all'auto e non al router.", "Check that this cable goes to the car and not to the router."));
                c.Steps.Add(L.T("Appena collegato, Windows impiega fino a un minuto: aspetta e riprova.", "Just plugged in, Windows takes up to a minute: wait and try again."));
                c.Steps.Add(L.T("Resta cosi': nelle proprieta' IPv4 della scheda scegli \"Ottieni automaticamente un indirizzo IP\".",
                    "Still the same: in the IPv4 properties of the adapter choose \"Obtain an IP address automatically\"."));
                return c;
            }
            if (real.Count > 0)
            {
                c.Problem = LinkProblem.CableOff;
                c.Title = L.T("Nessun segnale dal cavo: la presa di rete del PC risulta scollegata.", "No signal from the cable: the network port of the PC is disconnected.");
                c.Steps.Add(L.T("Collega il cavo ENET alla presa OBD dell'auto e al PC.", "Plug the ENET cable into the car's OBD socket and into the PC."));
                c.Steps.Add(L.T("Accendi il quadro: a quadro spento la rete dell'auto si spegne.", "Switch the ignition on: with the ignition off the car's network turns off."));
                c.Steps.Add(L.T("Prova un altro cavo ENET o un altro adattatore di rete.", "Try another ENET cable or another network adapter."));
                return c;
            }
            c.Problem = LinkProblem.NoAdapter;
            c.Title = L.T("Su questo PC non c'e' una presa di rete.", "This PC has no wired network port.");
            c.Steps.Add(L.T("Collega un adattatore da USB a rete (LAN) e il cavo ENET.", "Plug in a USB to Ethernet (LAN) adapter and the ENET cable."));
            c.Steps.Add(L.T("L'adattatore c'e' gia': controlla in Gestione dispositivi che non sia disattivato o senza driver.",
                "The adapter is there already: check in Device Manager that it is not disabled or without a driver."));
            return c;
        }

        /// <summary>Title and numbered steps, one per line; "" when there is no problem.</summary>
        public string Text()
        {
            return Problem == LinkProblem.None ? "" : Title + "\r\n" + string.Concat(Steps.Select((s, i) => "  " + (i + 1) + ". " + s + "\r\n"));
        }
    }
}
