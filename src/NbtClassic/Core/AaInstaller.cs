using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;

namespace NbtClassic.Core
{
    /// <summary>What of the package is on the head unit. Read only.</summary>
    public sealed class InstalledAa
    {
        public bool RtPresent { get; set; }
        public bool PluginPresent { get; set; }
        public string Version { get; set; } = "";
        public bool Disabled { get; set; }
        public bool SoundOff { get; set; }
        public bool DecoderHw { get; set; }
        public bool DecoderOff { get; set; }
        public bool ResetTool { get; set; }
        public string Gateway { get; set; } = "";
        public bool NbtAadPresent { get; set; }

        public bool Installed
        {
            get { return RtPresent || PluginPresent; }
        }

        public string Summary()
        {
            if (!Installed)
            {
                return L.T("non installato", "not installed");
            }
            string s = Version.Length > 0 ? Version : "?";
            if (!PluginPresent || !RtPresent)
            {
                s += L.T(" (incompleto)", " (incomplete)");
            }
            if (Disabled)
            {
                s += L.T(" (disattivato)", " (disabled)");
            }
            return s;
        }
    }

    /// <summary>
    /// Install / update / removal / restart / diagnostic logs of the package of JayJay3071, the same steps as
    /// nbt_aa_installer.py 2026.11.28 (preflight, versions, install, uninstall, restart, save_logs). Nothing outside
    /// /var/opt/hmi/data/rw/NbtAndroidAutoRT and /var/opt/hmi/data/rw/Plugins/NbtAndroidAuto is written.
    /// /sbin/shutdown is never run: on one car it left the head unit unable to start until the battery was disconnected.
    /// </summary>
    public static class AaInstaller
    {
        private const string Rt = AaPackage.RtDir;
        private const string Plugin = AaPackage.PluginDir;

        public static InstalledAa ReadInstalled(Nbt nbt)
        {
            var i = new InstalledAa
            {
                RtPresent = nbt.Test("test -d '" + Rt + "'"),
                PluginPresent = nbt.Test("test -f '" + Plugin + "/NbtAndroidAuto.manifest'"),
                Disabled = nbt.Test("test -f '" + Rt + "/disabled'"),
                SoundOff = nbt.Test("test -f '" + Rt + "/iap.off'"),
                DecoderHw = nbt.Test("test -f '" + Rt + "/decoder.hw'"),
                DecoderOff = nbt.Test("test -f '" + Rt + "/decoder.off'"),
                ResetTool = nbt.Test("test -x '" + Rt + "/nbt_reset'"),
                NbtAadPresent = nbt.Test("test -d /opt/hmi/ID5/data/ro/Plugins/NbtAad -o -d /var/opt/hmi/data/rw/Plugins/NbtAad"),
            };
            if (i.RtPresent)
            {
                byte[]? v = nbt.Cat(Rt + "/VERSION");
                i.Version = v != null ? Encoding.ASCII.GetString(v).Trim() : "";
                byte[]? g = nbt.Cat(Rt + "/gateway");
                i.Gateway = g != null ? CheckedGateway(Encoding.ASCII.GetString(g), false) : "";
            }
            Log.Write("Android Auto / CarPlay (JayJay3071): " + i.Summary()
                + (i.Installed ? "  |  plugin " + (i.PluginPresent ? "ok" : L.T("assente", "missing")) + ", nbt_reset " + (i.ResetTool ? "ok" : "-")
                    + ", gateway " + (i.Gateway.Length > 0 ? i.Gateway : "-") + (i.SoundOff ? ", iap.off" : "") + (i.DecoderOff ? ", decoder.off" : "") + (i.DecoderHw ? ", decoder.hw" : "") : ""));
            if (i.NbtAadPresent)
            {
                Log.Write(L.T("ATTENZIONE: c'e' anche NbtAad (NBT-AAD di Sq00ky): non farli girare insieme.", "WARNING: NbtAad (Sq00ky's NBT-AAD) is also there: do not run both at once."));
            }
            return i;
        }

        /// <summary>preflight() of nbt_aa_installer.py: QNX, the required parts of an original NBT, writable data folder.</summary>
        public static void Preflight(Nbt nbt)
        {
            CmdResult u = nbt.Run("uname -s; uname -m; uname -r", 30, null, true);
            string[] info = u.Text.Split(new[] { '\n', '\r', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            Log.Write("System: " + string.Join(" ", info));
            if (info.Length == 0 || info[0] != "QNX")
            {
                throw new StepException(L.T("Non e' una testata QNX (uname: ", "This is not a QNX head unit (uname: ") + string.Join(" ", info) + ").");
            }
            if (nbt.Test("test -d /net/hu-omap"))
            {
                throw new StepException(L.T("Questa e' una NBT EVO (c'e' hu-omap): il pacchetto di JayJay3071 e' solo per l'NBT originale. Per le NBT EVO usa NBT Companion.",
                    "This is an NBT EVO (hu-omap is there): the package of JayJay3071 is for the original NBT only. For NBT EVO use NBT Companion."));
            }
            var checks = new (string cmd, string what, bool required)[]
            {
                ("test -d '/var/opt/hmi/data/rw'", "HMI data directory /var/opt/hmi/data/rw", true),
                ("test -x '/opt/mm/bin/NmeCmdLine'", "Cinemo NmeCmdLine (video decoder)", true),
                ("test -f '/opt/mm/lib/cinemo/cinemo_classes.xml'", "Cinemo configuration", true),
                ("test -f '/opt/sys/lib/libsys_dsi_colibry.so.3'", "DSI library (iDrive controller)", false),
                ("test -e '/dev/DisplayManager:0'", "DisplayManager", false),
            };
            foreach ((string cmd, string what, bool required) in checks)
            {
                bool ok = nbt.Test(cmd);
                Log.Write((ok ? "  ok      " : required ? "  MISSING " : "  warning ") + what);
                if (required && !ok)
                {
                    throw new StepException(L.T("Testata non supportata: manca ", "Unsupported head unit: missing ") + what
                        + L.T(". Il pacchetto e' solo per l'NBT originale.", ". The package is for the original NBT only."));
                }
            }
            if (nbt.Test("test -d /opt/hmi/ID5/data/ro/Plugins/NbtAad -o -d /var/opt/hmi/data/rw/Plugins/NbtAad"))
            {
                Log.Write(L.T("  warning c'e' un'altra soluzione Android Auto (NbtAad): non farle girare insieme",
                    "  warning another Android Auto solution (NbtAad) is installed - do not run both at once"));
            }
            nbt.Must("mkdir -p '" + Rt + "' '" + Plugin + "'", 30);
            string probe = Rt + "/.write-test";
            if (!nbt.Test("touch '" + probe + "' && rm -f '" + probe + "'"))
            {
                throw new StepException(L.T("La cartella dati dell'HMI e' in sola lettura.", "The HMI data directory is read-only."));
            }
        }

        /// <summary>install() of nbt_aa_installer.py 2026.11.28, step by step. gateway: address given by the user, or "".</summary>
        public static void Install(Nbt nbt, AaPackage pkg, string gateway)
        {
            Log.Write(L.T("Pacchetto ", "Package ") + pkg.Version + ", " + pkg.Files.Count + L.T(" file", " files"));
            Preflight(nbt);
            UnitInfo.Read(nbt);
            nbt.Must("chmod 700 '" + Rt + "'", 30);
            bool hadDecoder = nbt.Test("test -f '" + Rt + "/nbt_decoder'");
            // the manifest of the plugin goes last: the HMI must never see a half package
            List<PayloadFile> files = pkg.Files.OrderBy(f => f.Target.EndsWith(".manifest", StringComparison.Ordinal) ? 1 : 0).ToList();
            int n = 0;
            foreach (PayloadFile f in files)
            {
                n++;
                Log.Write("  write " + f.Name.PadRight(46) + " " + f.Data.Length.ToString().PadLeft(8) + " bytes  (" + n + "/" + files.Count + ")");
                nbt.Put(f.Data, f.Target, f.Mode);
            }
            string dpi = Rt + "/vid.dpi";
            nbt.Must("test -f '" + dpi + "' || echo 100 > '" + dpi + "'", 30);
            nbt.Must("rm -f '" + Rt + "/disabled'", 30);
            if (pkg.Has("iap.sh"))
            {
                // Android Auto sound as "iPod over Bluetooth": on with every install / update (off: iap.off on the head unit)
                nbt.Must("rm -f '" + Rt + "/iap.off'", 30);
                Log.Write(L.T("Audio: Android Auto compare in Multimedia come dispositivo Apple \"Android Auto\" (titolo, copertina, brano successivo). Collega il telefono via USB e poi anche via Bluetooth.",
                    "Sound: Android Auto shows up under Multimedia as Apple device \"Android Auto\" (title, cover, skip). Plug the phone in by USB, then connect it by Bluetooth too."));
            }
            if (pkg.Has("nbt_decoder"))
            {
                if (!hadDecoder)
                {
                    // first install of the 1280-wide picture: the car's own H.264 decoder (the button "Decoder" on the page changes it)
                    nbt.Must("touch '" + Rt + "/decoder.hw'", 30);
                }
                Log.Write(L.T("Immagine: 1280 pixel col decoder hardware dell'auto. Il pulsante \"Decoder\" nella pagina lo cambia (vale dopo un riavvio della testata).",
                    "Picture: 1280 pixels with the car's hardware decoder. The \"Decoder\" button on the page changes it (applies after a restart of the head unit)."));
            }
            if (pkg.Has("nbt_carplay"))
            {
                Log.Write(L.T("CarPlay: iPhone via USB (conferma \"Autorizza\"). Per l'audio abbina anche l'iPhone via Bluetooth attivando in auto solo \"Audio\" (Telefono 1 / Telefono 2 spenti).",
                    "CarPlay: plug the iPhone in by USB (confirm \"Trust\"). For sound also pair it by Bluetooth with only \"Audio\" enabled in the car (Telephone 1 / Telephone 2 off)."));
            }
            if (pkg.Has("nbt_reset"))
            {
                // an address given by the user wins (it also replaces a stored one); else a stored one stays; else the search
                string gatewayFile = Rt + "/gateway";
                if (gateway.Length > 0)
                {
                    nbt.Put(Encoding.ASCII.GetBytes(gateway + "\n"), gatewayFile, "644");
                    Log.Write(L.T("Gateway salvato (per \"Riavvia NBT\"): ", "Gateway stored (for \"Restart NBT\"): ") + gateway);
                }
                else if (!nbt.Test("test -s '" + gatewayFile + "'"))
                {
                    string found = FindGateway(nbt.Host);
                    if (found.Length > 0)
                    {
                        nbt.Put(Encoding.ASCII.GetBytes(found + "\n"), gatewayFile, "644");
                        Log.Write(L.T("Gateway dell'auto trovato e salvato (per \"Riavvia NBT\"): ", "Gateway of the car found and stored (for \"Restart NBT\"): ") + found);
                    }
                    else
                    {
                        Log.Write(L.T("Gateway dell'auto non trovato: \"Riavvia NBT\" nella pagina funziona solo con il suo indirizzo. Scrivilo nel campo \"Gateway\" e installa di nuovo.",
                            "Gateway of the car not found: \"Restart NBT\" on the page only works with its address. Write it in the \"Gateway\" field and install again."));
                    }
                }
            }
            nbt.Put(Encoding.ASCII.GetBytes(pkg.Version + "\n"), Rt + "/VERSION", "644");
            nbt.Run("ls -l '" + Rt + "' '" + Plugin + "'", 30);
            Log.Write(L.T("Installato. Ora riavvia la testata (\"Riavvia NBT\"); poi Multimedia -> Android Auto / CarPlay.",
                "Installed. Now restart the head unit (\"Restart NBT\"); then Multimedia -> Android Auto / CarPlay."));
        }

        /// <summary>uninstall() of nbt_aa_installer.py: stops the service, removes exactly the two folders.</summary>
        public static void Uninstall(Nbt nbt)
        {
            if (!nbt.Test("test -d '/var/opt/hmi/data/rw'"))
            {
                throw new StepException(L.T("Cartella dati dell'HMI non trovata.", "HMI data directory not found."));
            }
            nbt.Run("test -d '" + Rt + "' && touch '" + Rt + "/disabled'", 30);
            Log.Write(L.T("  fermo il servizio Android Auto", "  stopping the Android Auto service"));
            nbt.Run("slay -f -Q -s TERM native_service", 30);
            nbt.Run("slay -f -Q -s TERM nbt_cluster", 30);
            Thread.Sleep(3000);
            foreach (string name in new[] { "nbt_aa_ipod", "nbt_ipod_tap", "nbt_a2i_play" })
            {
                nbt.Run("slay -f -Q -s KILL " + name, 30);
            }
            foreach (string dir in new[] { Plugin, Rt })
            {
                nbt.Run("rm -r '" + dir + "'", 120);
                bool still = nbt.Test("test -e '" + dir + "'");
                Log.Write("  " + (still ? L.T("NON rimossa ", "NOT removed ") : L.T("rimossa ", "removed ")) + dir);
                if (still)
                {
                    throw new StepException(L.T("Non riesco a rimuovere ", "Could not remove ") + dir);
                }
            }
            Log.Write(L.T("Rimosso. Dopo il prossimo riavvio della testata la voce del menu non c'e' piu'.",
                "Removed. The menu entry is gone after the next restart of the head unit."));
        }

        /// <summary>
        /// restart() of nbt_aa_installer.py: nbt_reset of the package sends UDS 11 01 to the head unit through the
        /// car's gateway (HSFZ 6801). First the tool's own dry run (-n), then the real reset.
        /// </summary>
        public static void Restart(Nbt nbt, string gateway)
        {
            string tool = Rt + "/nbt_reset";
            if (!nbt.Test("test -x '" + tool + "'"))
            {
                throw new StepException(L.T("Riavvio non possibile: sulla testata non c'e' nbt_reset. Prima installa il pacchetto.",
                    "Cannot restart: nbt_reset is not on the head unit. Install the package first."));
            }
            if (gateway.Length == 0)
            {
                byte[]? stored = nbt.Cat(Rt + "/gateway");
                gateway = stored != null ? CheckedGateway(Encoding.ASCII.GetString(stored), false) : "";
            }
            if (gateway.Length == 0)
            {
                gateway = FindGateway(nbt.Host);
            }
            if (gateway.Length == 0)
            {
                throw new StepException(L.T("Nessun gateway trovato. Cavo inserito e quadro acceso? L'indirizzo si puo' anche scrivere a mano nel campo \"Gateway\".",
                    "No gateway found. Is the cable in the car and the ignition on? The address can also be written by hand in the \"Gateway\" field."));
            }
            const string env = "LD_LIBRARY_PATH=/lib:/usr/lib:/opt/sys/lib:/boot/lib:/opt/hmi/lib ";
            CmdResult dry = nbt.Run(env + "'" + tool + "' -n " + gateway, 30);
            if (!dry.Ok)
            {
                throw new StepException(L.T("Prova a vuoto di nbt_reset (-n) non riuscita: non mando il riavvio. Il gateway ", "Dry run of nbt_reset (-n) failed: the restart is not sent. Is the gateway ")
                    + gateway + L.T(" e' giusto?", " right?"));
            }
            Log.Write(L.T("Mando il riavvio tramite il gateway ", "Sending the restart through the gateway ") + gateway + " ...");
            CmdResult r;
            try
            {
                r = nbt.Run(env + "'" + tool + "' " + gateway, 30);
            }
            catch (Exception ex) when (ex is not StepException)
            {
                Log.Write(L.T("Il collegamento si e' interrotto durante l'invio: la testata probabilmente si sta riavviando. (", "The connection dropped while sending: the head unit is probably restarting. (") + ex.Message + ")");
                return;
            }
            if (r.TimedOut || r.Exit == null)
            {
                Log.Write(L.T("Il collegamento si e' interrotto durante l'invio: la testata probabilmente si sta riavviando.", "The connection dropped while sending: the head unit is probably restarting."));
                return;
            }
            if (r.Exit != 0)
            {
                throw new StepException(L.T("La testata non ha accettato il riavvio. L'indirizzo del gateway e' giusto?", "The head unit did not accept the restart. Is the gateway address right?"));
            }
            Log.Write(L.T("La testata si riavvia (circa un minuto). Poi: Multimedia -> Android Auto / CarPlay.", "The head unit is restarting (about a minute). Then: Multimedia -> Android Auto / CarPlay."));
        }

        /// <summary>save_logs() of nbt_aa_installer.py, plus this app's log. Only reads on the head unit.</summary>
        public static string SaveLogs(Nbt nbt)
        {
            var sources = new List<string>();
            foreach (string dir in new[] { Rt + "/logs", Rt + "/logs.prev", Rt + "/snapshots" })
            {
                CmdResult ls = nbt.Run("ls '" + dir + "'", 30, null, true);
                if (ls.Ok)
                {
                    sources.AddRange(ls.Text.Split(new[] { '\n', '\r', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(x => dir + "/" + x));
                }
            }
            sources.AddRange(new[]
            {
                "/fs/ram3/nbt-aa-plugin.log", "/fs/ram3/nbt-aa-boot.log", "/fs/ram3/nbt-aa-state", "/fs/ram3/nbt-cluster.log",
                "/fs/ram3/nbt-aa-native/iap.log", "/fs/ram3/nbt-aa-native/btipod.log", "/fs/ram3/nbt-aa-native/sound.log", Rt + "/iap.off",
                "/fs/ram3/nbt-aa-native/decoder.notes", "/fs/ram3/nbt-reboot.log", Rt + "/gateway", Rt + "/VERSION", Rt + "/vid.dpi",
                Rt + "/sessions.log", Rt + "/sessions.log.1",
            });
            string target = Path.Combine(AppPaths.Diagnostics, "nbt-classic-logs-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
            int count = 0;
            using (var fs = new FileStream(target, FileMode.CreateNew))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                UnitInfo u = UnitInfo.Read(nbt);
                Add(zip, "versions.txt", Encoding.UTF8.GetBytes("NBT version: " + u.NbtVersion + "\nHMI version: " + u.HmiVersion + "\nNBT clock:   " + u.Clock + "\n\n" + u.Raw));
                foreach (string path in sources)
                {
                    if (!System.Text.RegularExpressions.Regex.IsMatch(path, @"^/[A-Za-z0-9_./:-]+$"))
                    {
                        Log.Write(L.T("  saltato (nome non ammesso): ", "  skipped (name not allowed): ") + path);
                        continue;
                    }
                    CmdResult c = nbt.Run("cat '" + path + "'", 120, null, true);
                    if (c.Ok)
                    {
                        Add(zip, path.TrimStart('/'), c.Output);
                        count++;
                    }
                }
                CmdResult ov = nbt.Run("uname -a; ls -l '" + Rt + "' '" + Plugin + "'; pidin 2>&1 | grep -e native_service -e nbt_ -e NmeCmdLine", 60, null, true);
                Add(zip, "overview.txt", ov.Output);
                Add(zip, "nbt-companion-classic.log", File.ReadAllBytes(Log.FilePath));
            }
            Log.Write(count + L.T(" file della testata salvati: ", " files of the head unit saved: ") + target);
            return target;
        }

        private static void Add(ZipArchive zip, string name, byte[] data)
        {
            ZipArchiveEntry e = zip.CreateEntry(name, CompressionLevel.Optimal);
            using Stream s = e.Open();
            s.Write(data, 0, data.Length);
        }

        /// <summary>Gateway of the car (HSFZ identification from the PC), not the head unit itself. "" if nobody answers.</summary>
        public static string FindGateway(string nbtHost)
        {
            Log.Write(L.T("Cerco il gateway dell'auto (HSFZ, UDP 6811) ...", "Searching for the gateway of the car (HSFZ, UDP 6811) ..."));
            DiscoveryResult? d = DiagNet.Discover(3000, nbtHost);
            if (d == null || !d.HasDiagAddress)
            {
                return "";
            }
            return d.Gateway;
        }

        /// <summary>The gateway field as an IPv4 address, "" if empty; throws (or returns "" when strict is false) for anything else.</summary>
        public static string CheckedGateway(string text, bool strict = true)
        {
            text = text.Trim();
            if (text.Length == 0)
            {
                return "";
            }
            if (IPAddress.TryParse(text, out IPAddress? ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && ip.ToString() == text)
            {
                return text;
            }
            if (strict)
            {
                throw new StepException(L.T("L'indirizzo del gateway non e' un indirizzo IPv4: ", "The gateway address is not an IPv4 address: ") + text);
            }
            return "";
        }
    }
}
