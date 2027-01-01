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

        /// <summary>iap.sh in the package folder: a package up to 2026.11.28.</summary>
        public bool OldSound { get; set; }

        /// <summary>Two complete versions, slot A and slot B (2026.12.14 and later).</summary>
        public bool Slots { get; set; }
        public AaSlot SlotA { get; set; } = new AaSlot { Letter = 'a' };
        public AaSlot SlotB { get; set; } = new AaSlot { Letter = 'b' };

        /// <summary>The loader applies installs and removals at the next start (valinet, 2026.12.24 and later).</summary>
        public bool BootService { get; set; }

        /// <summary>Version waiting for the next restart, "" if none.</summary>
        public string PendingVersion { get; set; } = "";

        /// <summary>A removal is waiting for the next restart.</summary>
        public bool PendingRemoval { get; set; }

        /// <summary>The slot started at this boot of the head unit; null if none.</summary>
        public char? Running { get; set; }

        /// <summary>The slot the next start uses.</summary>
        public char Selected { get; set; } = 'a';

        public bool Iphone500 { get; set; }
        public bool AudioF6 { get; set; }

        /// <summary>The iDrive controller line for older NBT software is in boot.sh of the selected slot.</summary>
        public bool KnobFix { get; set; }

        public KnobLink Knob { get; set; } = KnobLink.Unknown;

        /// <summary>The two "music over Bluetooth" lines are in boot.sh of the selected slot.</summary>
        public bool BtMusic { get; set; }

        public MusicSource Music { get; set; } = MusicSource.Unknown;

        /// <summary>F3 or F6, the source the state is about.</summary>
        public string MusicFrom { get; set; } = "";

        /// <summary>What the loader wrote in RAM at this start of the head unit (packages with two slots).</summary>
        public PluginLoad Load { get; set; } = PluginLoad.NotLoaded;

        /// <summary>Why the page is not in iDrive, with what to do; "" when it runs or nothing can be said.</summary>
        public string LoadText()
        {
            if (PendingVersion.Length > 0)
            {
                return L.T("La ", "Version ") + PendingVersion + L.T(" e' pronta e viene installata al prossimo riavvio della testata. Se dopo il riavvio la vedi ancora in attesa qui, iDrive non carica il pacchetto: manca la codifica, REMOTE_HMI = aktiv in HU_NBT (3000 HMI) con E-Sys o BimmerCode.",
                    " is ready and is installed at the next restart of the head unit. If it is still waiting here after the restart, iDrive does not load the package: the coding is missing, REMOTE_HMI = aktiv in HU_NBT (3000 HMI) with E-Sys or BimmerCode.");
            }
            if (PendingRemoval)
            {
                return L.T("Rimozione in attesa: riavvia la testata.", "Removal waiting: restart the head unit.");
            }
            if (!Slots || !PluginPresent)
            {
                return "";
            }
            return Load switch
            {
                PluginLoad.NotLoaded => L.T("Da quando la testata e' accesa iDrive non ha caricato il pacchetto. Appena installato: riavvia la testata. "
                        + "Gia' riavviata da piu' di 2 minuti: manca la codifica, REMOTE_HMI = aktiv in HU_NBT (3000 HMI) con E-Sys o BimmerCode; se non basta, opzione 6NR nel FA e ricodifica di HU_NBT.",
                    "iDrive has not loaded the package since the head unit started. Just installed: restart the head unit. "
                        + "Restarted more than 2 minutes ago: the coding is missing, REMOTE_HMI = aktiv in HU_NBT (3000 HMI) with E-Sys or BimmerCode; if that is not enough, option 6NR in the FA and code HU_NBT again."),
                PluginLoad.SwitchedOff => L.T("Il pacchetto e' spento: c'e' il file \"disabled\" o una chiavetta con disable_aacp.txt. Togli la chiavetta, se c'e', e riavvia; se resta spento installa di nuovo.",
                    "The package is switched off: the file \"disabled\" or a stick with disable_aacp.txt is there. Take the stick out, if there is one, and restart; if it stays off install again."),
                PluginLoad.NoGoodSlot => L.T("Nessuna versione e' partita: il primo avvio e' stato interrotto. Installala di nuovo e lascia il quadro acceso 2 minuti dopo il riavvio.",
                    "No version was started: the first start was cut short. Install it again and leave the ignition on for 2 minutes after the restart."),
                _ => "",
            };
        }

        public AaSlot SelectedSlot
        {
            get { return Selected == 'b' ? SlotB : SlotA; }
        }

        public AaSlot OtherSlot
        {
            get { return Selected == 'b' ? SlotA : SlotB; }
        }

        /// <summary>State of the iDrive controller in Android Auto / CarPlay, in words.</summary>
        public string KnobText()
        {
            string t = Knob switch
            {
                KnobLink.Up => L.T("collegato", "connected"),
                KnobLink.NeedsFix => KnobFix ? L.T("non collegato (riavvia la testata)", "not connected (restart the head unit)")
                    : L.T("NON collegato: software NBT vecchio, usa \"Ripara controller\"", "NOT connected: older NBT software, use \"Fix controller\""),
                KnobLink.OtherProblem => L.T("non collegato, per un altro motivo (salva i log)", "not connected, for another reason (save the logs)"),
                _ => L.T("nessun dato da quando la testata e' accesa", "no data since the head unit started"),
            };
            return t + (KnobFix ? L.T(" - riparazione presente", " - fix in place") : "");
        }

        /// <summary>Does the car take the music source, in words.</summary>
        public string MusicText()
        {
            string t = Music switch
            {
                MusicSource.Accepted => L.T("l'auto accetta la sorgente ", "the car takes source ") + MusicFrom,
                MusicSource.Refused => L.T("l'auto RIFIUTA la sorgente ", "the car REFUSES source ") + MusicFrom + " (ERROR 42)",
                _ => L.T("nessun dato da quando la testata e' accesa", "no data since the head unit started"),
            };
            return t + (BtMusic ? L.T(" - musica via Bluetooth impostata", " - music over Bluetooth set") : "");
        }

        /// <summary>State of the two slots in words, one part per slot.</summary>
        public string SlotSummary()
        {
            return DescribeSlot(SlotA) + "   |   " + DescribeSlot(SlotB);
        }

        private string DescribeSlot(AaSlot s)
        {
            string t = "Slot " + s.Name + ": ";
            if (!s.Present)
            {
                return t + L.T("vuoto", "empty");
            }
            t += s.Version.Length > 0 ? s.Version : "?";
            if (Running == s.Letter)
            {
                t += s.Unproven ? L.T(" (in uso, controllo dei 2 minuti in corso)", " (running, 2-minute check in progress)") : L.T(" (in uso)", " (running)");
            }
            else if (s.Unproven)
            {
                t += L.T(" (scartato: incompleto o primo avvio interrotto)", " (rejected: incomplete or first start cut short)");
            }
            else if (Selected == s.Letter)
            {
                t += L.T(" (dal prossimo riavvio)", " (from the next restart)");
            }
            else
            {
                t += L.T(" (di riserva)", " (fallback)");
            }
            return t;
        }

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
            string s = Version.Length > 0 ? Version : PendingVersion.Length > 0 ? L.T("in attesa del riavvio", "waiting for the restart") : "?";
            if (Slots)
            {
                s += " (slot " + SelectedSlot.Name + ")";
            }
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
    /// The video load settings of the package, as marker files in NbtAndroidAutoRT read by boot.sh (same files the
    /// iDrive "Decoder" / "Advanced" menu writes). Empty flag files; their presence toggles the behaviour. Read only.
    /// </summary>
    public sealed class AaProfile
    {
        /// <summary>decoder.30fps present: the phone is asked for 30 fps instead of 60.</summary>
        public bool Fps30 { get; set; }

        /// <summary>decoder.800 present: picture 800x480 stretched instead of the default 1280x720.</summary>
        public bool Res800 { get; set; }

        /// <summary>decoder.sw present: FFmpeg on the CPU instead of the car's hardware H.264 decoder.</summary>
        public bool SoftwareDecoder { get; set; }

        /// <summary>decoder.bgvideo present: keep decoding while the Android Auto / CarPlay page is not on screen.</summary>
        public bool BgVideo { get; set; }

        /// <summary>gate-on present: the phone is taken only when the Android Auto / CarPlay page is opened (not connected automatically).</summary>
        public bool GateOn { get; set; }

        /// <summary>The package knows gate-on. valinet's does not any more: there phones are ticked one by one in iDrive.</summary>
        public bool GateKnown { get; set; } = true;

        /// <summary>
        /// nbt_decoder is installed and decoder.off is not set: the decoder path (and these flags) are in use. CarPlay
        /// runs through the same decoder and window, so these settings apply to both Android Auto and CarPlay; with
        /// decoder.off set, CarPlay does not run at all.
        /// </summary>
        public bool DecoderActive { get; set; }

        /// <summary>
        /// Every version on the head unit (both slots, the one waiting for the restart) can take decoder.30fps. The marker is
        /// shared by all of them, so one old version is enough for a black screen.
        /// </summary>
        public bool Fps30Safe { get; set; } = true;

        /// <summary>decoder.30fps is set and a version on the head unit stops at 30: black screen.</summary>
        public bool Fps30Breaks
        {
            get { return Fps30 && !Fps30Safe; }
        }

        /// <summary>The low-power combination: 30 fps (where the package can take it), 800x480, the car's hardware decoder, no background video, no auto-connect.</summary>
        public bool LowPower
        {
            get { return Fps30 == Fps30Safe && Res800 && !SoftwareDecoder && !BgVideo && (GateOn || !GateKnown); }
        }

        public string Summary()
        {
            if (!DecoderActive)
            {
                return L.T("percorso decoder spento (decoder.off): questi valori non si applicano",
                    "decoder path off (decoder.off): these settings do not apply");
            }
            return (Fps30 ? "30 fps" : "60 fps") + ", " + (Res800 ? "800x480" : "1280x720")
                + ", " + (SoftwareDecoder ? L.T("decoder software", "software decoder") : L.T("decoder hardware", "hardware decoder"))
                + (BgVideo ? L.T(", video in sottofondo", ", background video") : "")
                + (GateOn && GateKnown ? L.T(", solo ad apertura pagina", ", open-on-page") : "")
                + (LowPower ? L.T("  (basso consumo)", "  (low power)") : "")
                + (Fps30Breaks ? L.T("  - ATTENZIONE: a 30 fps lo schermo puo' restare nero", "  - WARNING: at 30 fps the screen can stay black") : "");
        }
    }

    /// <summary>
    /// Install / update / removal / restart / diagnostic logs of the package, the same steps as nbt_aa_installer.py
    /// 2026.11.28 and 2026.12.08 (one folder); the two slots of 2026.12.14 are in AaInstaller.Slots.cs, the packages of
    /// valinet in AaInstaller.Staged.cs. Nothing outside NbtAndroidAutoRT, NbtAndroidAutoUpdate and
    /// Plugins/NbtAndroidAuto in /var/opt/hmi/data/rw is written (in RAM: only the loader's two files are removed).
    /// /sbin/shutdown is never run: on one car it left the head unit unable to start until the battery was disconnected.
    /// </summary>
    public static partial class AaInstaller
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
                OldSound = nbt.Test("test -f '" + Rt + "/iap.sh'"),
                Iphone500 = nbt.Test("test -f '" + Rt + MIphone500 + "'"),
                AudioF6 = ReadAudioF6(nbt),
                SlotA = ReadSlot(nbt, 'a'),
                SlotB = ReadSlot(nbt, 'b'),
                ResetTool = FindResetTool(nbt, out _).Length > 0,
                BootService = LoaderReadsRequests(nbt),
                NbtAadPresent = nbt.Test("test -d /opt/hmi/ID5/data/ro/Plugins/NbtAad -o -d /var/opt/hmi/data/rw/Plugins/NbtAad"),
            };
            i.Slots = i.SlotA.Present || i.SlotB.Present;
            string request = ReadRequest(nbt);
            i.PendingRemoval = request.StartsWith("uninstall", StringComparison.Ordinal);
            if (request.StartsWith("install ", StringComparison.Ordinal))
            {
                byte[]? staged = nbt.Cat(UpdateDir + "/slot/version");
                i.PendingVersion = staged != null ? Encoding.ASCII.GetString(staged).Trim() : "?";
            }
            if (i.RtPresent)
            {
                byte[]? v = i.Slots ? null : nbt.Cat(Rt + "/VERSION");
                i.Version = v != null ? Encoding.ASCII.GetString(v).Trim() : "";
                if (i.Slots)
                {
                    (i.Running, i.Selected) = ReadSlotState(nbt);
                    i.Version = i.SelectedSlot.Version;
                    i.KnobFix = HasKnobFix(ReadBootScript(nbt, i.Selected));
                    i.Knob = ReadKnob(nbt);
                    i.BtMusic = HasBtMusic(ReadBootScript(nbt, i.Selected));
                    (i.Music, i.MusicFrom) = ReadMusicSource(nbt);
                    i.Load = ReadPluginLoad(nbt);
                }
                byte[]? g = nbt.Cat(Rt + "/gateway");
                i.Gateway = g != null ? CheckedGateway(Encoding.ASCII.GetString(g), false) : "";
            }
            Log.Write("Android Auto / CarPlay: " + i.Summary()
                + (i.Installed ? "  |  plugin " + (i.PluginPresent ? "ok" : L.T("assente", "missing")) + ", nbt_reset " + (i.ResetTool ? "ok" : "-")
                    + ", gateway " + (i.Gateway.Length > 0 ? i.Gateway : "-") + (i.SoundOff ? ", iap.off" : "") + (i.DecoderOff ? ", decoder.off" : "") + (i.DecoderHw ? ", decoder.hw" : "") : ""));
            if (i.Slots)
            {
                Log.Write(i.SlotSummary());
                Log.Write(L.T("Controller iDrive in Android Auto / CarPlay: ", "iDrive controller in Android Auto / CarPlay: ") + i.KnobText());
                Log.Write(L.T("Musica di Android Auto / CarPlay: ", "Android Auto / CarPlay music: ") + i.MusicText());
            }
            if (i.LoadText().Length > 0)
            {
                Log.Write(i.LoadText());
            }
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
                throw new StepException(L.T("Questa e' una NBT EVO (c'e' hu-omap): il pacchetto e' solo per l'NBT originale. Per le NBT EVO usa NBT Companion.",
                    "This is an NBT EVO (hu-omap is there): the package is for the original NBT only. For NBT EVO use NBT Companion."));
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

        /// <summary>install() of nbt_aa_installer.py, step by step. gateway: address given by the user, or "" (not used with slots).</summary>
        public static void Install(Nbt nbt, AaPackage pkg, string gateway)
        {
            Log.Write(L.T("Pacchetto ", "Package ") + pkg.Version + ", " + pkg.Files.Count + L.T(" file", " files"));
            RequireCompatible(nbt, pkg);
            Preflight(nbt);
            UnitInfo.Read(nbt);
            if (pkg.Staged)
            {
                InstallStaged(nbt, pkg);
                return;
            }
            if (pkg.Slots)
            {
                InstallSlots(nbt, pkg);
                return;
            }
            nbt.Must("chmod 700 '" + Rt + "'", 30);
            int reconnects = nbt.Reconnects;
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
            WriteAgainAfterDrop(nbt, reconnects, files.Select(f => (f, f.Target)).ToList());
            string dpi = Rt + "/vid.dpi";
            nbt.Must("test -f '" + dpi + "' || echo 100 > '" + dpi + "'", 30);
            nbt.Must("rm -f '" + Rt + "/disabled' '" + Rt + "/boot.guard'", 30);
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

        /// <summary>uninstall() of nbt_aa_installer.py: stops the service, removes exactly the folders of the package.</summary>
        public static void Uninstall(Nbt nbt)
        {
            if (!nbt.Test("test -d '/var/opt/hmi/data/rw'"))
            {
                throw new StepException(L.T("Cartella dati dell'HMI non trovata.", "HMI data directory not found."));
            }
            nbt.Run("test -d '" + Rt + "' && touch '" + Rt + "/disabled'", 30);
            Log.Write(L.T("  fermo il servizio Android Auto / CarPlay", "  stopping the Android Auto / CarPlay service"));
            nbt.Run("slay -f -Q -s TERM native_service", 30);
            nbt.Run("slay -f -Q -s TERM nbt_cluster", 30);
            Thread.Sleep(3000);
            foreach (string name in new[] { "nbt_aa_ipod", "nbt_ipod_tap", "nbt_a2i_play" })
            {
                nbt.Run("slay -f -Q -s KILL " + name, 30);
            }
            if (QueueSrmUninstall(nbt))
            {
                return;
            }
            nbt.Run("slay -f -Q -s TERM nbt_remote", 30);
            foreach (string dir in new[] { Plugin, Rt, UpdateDir })
            {
                nbt.Run("rm -r '" + dir + "'", 120);
                bool still = nbt.Test("test -e '" + dir + "'");
                Log.Write("  " + (still ? L.T("NON rimossa ", "NOT removed ") : L.T("rimossa ", "removed ")) + dir);
                if (still)
                {
                    throw new StepException(L.T("Non riesco a rimuovere ", "Could not remove ") + dir);
                }
            }
            nbt.Run("rm -f '" + SlotLink + "' '" + SlotInfo + "'", 30, null, true);
            Log.Write(L.T("Rimosso. Dopo il prossimo riavvio della testata la voce del menu non c'e' piu'.",
                "Removed. The menu entry is gone after the next restart of the head unit."));
        }

        /// <summary>
        /// Restart with nbt_reset of the package (UDS 11 01): since 2026.12.14 it talks to the head unit's own diagnostic
        /// server, before that to the car's gateway (HSFZ 6801). First the tool's own dry run (-n), then the real reset.
        /// Without nbt_reset on the head unit the request goes from this PC through the gateway.
        /// </summary>
        public static void Restart(Nbt nbt, string gateway)
        {
            string tool = FindResetTool(nbt, out bool ownServer);
            if (tool.Length == 0)
            {
                RestartFromPc(nbt.Host, gateway);
                return;
            }
            if (ownServer)
            {
                SendReset(nbt, "LD_LIBRARY_PATH=/opt/sys/lib:/lib:/usr/lib ", tool, "", L.T("il server diagnostico della testata", "the head unit's diagnostic server"));
                return;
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
            SendReset(nbt, "LD_LIBRARY_PATH=/lib:/usr/lib:/opt/sys/lib:/boot/lib:/opt/hmi/lib ", tool, " " + gateway, "gateway " + gateway);
        }

        private static void SendReset(Nbt nbt, string env, string tool, string address, string via)
        {
            CmdResult dry = nbt.Run(env + "'" + tool + "' -n" + address, 30);
            if (!dry.Ok)
            {
                throw new StepException(L.T("Prova a vuoto di nbt_reset (-n) non riuscita: non mando il riavvio. Non risponde: ", "Dry run of nbt_reset (-n) failed: the restart is not sent. No answer from: ") + via);
            }
            Log.Write(L.T("Mando il riavvio tramite ", "Sending the restart through ") + via + " ...");
            CmdResult r;
            try
            {
                r = nbt.Run(env + "'" + tool + "'" + address, 30);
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
                throw new StepException(L.T("La testata non ha accettato il riavvio, inviato tramite ", "The head unit did not accept the restart, sent through ") + via);
            }
            Log.Write(L.T("La testata si riavvia (circa un minuto). Poi: Multimedia -> Android Auto / CarPlay.", "The head unit is restarting (about a minute). Then: Multimedia -> Android Auto / CarPlay."));
        }

        private const string MFps30 = "/decoder.30fps";
        private const string MRes800 = "/decoder.800";
        private const string MSoftware = "/decoder.sw";
        private const string MBgVideo = "/decoder.bgvideo";
        private const string MGate = "/gate-on";

        /// <summary>Reads the current video load settings (the decoder marker files) of the package.</summary>
        public static AaProfile ReadProfile(Nbt nbt)
        {
            var p = new AaProfile
            {
                Fps30 = nbt.Test("test -f '" + Rt + MFps30 + "'"),
                Res800 = nbt.Test("test -f '" + Rt + MRes800 + "'"),
                SoftwareDecoder = nbt.Test("test -f '" + Rt + MSoftware + "'"),
                BgVideo = nbt.Test("test -f '" + Rt + MBgVideo + "'"),
                GateOn = nbt.Test("test -f '" + Rt + MGate + "'"),
                DecoderActive = nbt.Test("test ! -e '" + Rt + "/decoder.off'")
                    && (nbt.Test("test -f '" + SlotDir(ReadSlotState(nbt).selected) + "/nbt_decoder'") || nbt.Test("test -f '" + Rt + "/nbt_decoder'")),
            };
            string boot = ReadBootScript(nbt, ReadSlotState(nbt).selected);
            p.GateKnown = boot.Length == 0 || boot.Contains("$P" + MGate);
            if (p.Fps30 || p.Res800)
            {
                p.Fps30Safe = Fps30Works(nbt);
            }
            Log.Write("Video Android Auto / CarPlay: " + p.Summary());
            return p;
        }

        /// <summary>No version on the head unit has the decoder that stops at 30 fps.</summary>
        private static bool Fps30Works(Nbt nbt)
        {
            foreach (string dir in new[] { SlotDir('a'), SlotDir('b'), Rt, UpdateDir + "/slot" })
            {
                byte[]? decoder = nbt.Cat(dir + "/nbt_decoder");
                if (decoder != null && AaPackage.StopsAt30Fps(decoder))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Takes decoder.30fps away, nothing else: back to 60 fps, from the next restart.</summary>
        public static void RemoveFps30(Nbt nbt)
        {
            RequireRt(nbt);
            SetMarker(nbt, MFps30, false, L.T("60 fps: a 30 il video di questa versione si ferma", "60 fps: at 30 the video of this version stops"));
        }

        /// <summary>
        /// ID3 / low-power profile: 30 fps (only when every version on the head unit can take it), 800x480, the car's hardware decoder, no background video, and the phone
        /// taken only when the Android Auto / CarPlay page is opened (gate-on, no auto-connect). Only marker files inside
        /// NbtAndroidAutoRT are touched or removed (exactly the files the iDrive menu writes); nothing else is changed.
        /// The settings serve both Android Auto and CarPlay (same decoder/window) and take effect after a restart of the
        /// head unit, like the "Decoder" button on the page.
        /// </summary>
        public static void ApplyLowPower(Nbt nbt)
        {
            RequireRt(nbt);
            bool fps30 = Fps30Works(nbt);
            SetMarker(nbt, MFps30, fps30, fps30 ? L.T("30 fps richiesti al telefono", "phone asked for 30 fps")
                : L.T("60 fps: con le versioni prima della 2026.12.28.182 a 30 lo schermo puo' restare nero", "60 fps: with versions before 2026.12.28.182 the screen can stay black at 30"));
            SetMarker(nbt, MRes800, true, L.T("immagine 800x480 (meno carico)", "picture 800x480 (less load)"));
            SetMarker(nbt, MSoftware, false, L.T("decoder hardware dell'auto (il software pesa di piu' su ID3)", "car hardware decoder (software is heavier on ID3)"));
            SetMarker(nbt, MBgVideo, false, L.T("niente video mentre la pagina non e' a schermo", "no video while the page is off screen"));
            if (ReadProfile(nbt).GateKnown)
            {
                SetMarker(nbt, MGate, true, L.T("telefono preso solo ad apertura pagina (niente sessione in sottofondo)", "phone taken only when the page is opened (no background session)"));
            }
            AaProfile after = ReadProfile(nbt);
            if (!after.LowPower)
            {
                throw new StepException(L.T("Impostazioni scritte ma rilette diverse dall'atteso: ", "Settings written but read back differently: ") + after.Summary());
            }
            string tail = after.DecoderActive ? "" : L.T("  ATTENZIONE: c'e' decoder.off, quindi questi valori non hanno effetto finche' il decoder non e' riattivato.",
                "  WARNING: decoder.off is set, so these have no effect until the decoder is on again.");
            Log.Write(L.T("Profilo basso consumo scritto. Vale dopo un riavvio della testata (\"Riavvia NBT\"), come il pulsante \"Decoder\".",
                "Low-power profile written. It applies after a restart of the head unit (\"Restart NBT\"), like the \"Decoder\" button.") + tail);
        }

        /// <summary>Back to the package defaults for load: 60 fps, 1280x720, auto-connect on, no background video. The decoder path (hardware or software) is left as it is.</summary>
        public static void RestoreDefaults(Nbt nbt)
        {
            RequireRt(nbt);
            SetMarker(nbt, MFps30, false, L.T("60 fps (predefinito)", "60 fps (default)"));
            SetMarker(nbt, MRes800, false, L.T("immagine 1280x720 (predefinito)", "picture 1280x720 (default)"));
            SetMarker(nbt, MBgVideo, false, L.T("niente video in sottofondo", "no background video"));
            SetMarker(nbt, MGate, false, L.T("telefono preso subito, connessione automatica (predefinito)", "phone taken at once, auto-connect (default)"));
            ReadProfile(nbt);
            Log.Write(L.T("Valori predefiniti scritti. Valgono dopo un riavvio della testata (\"Riavvia NBT\").",
                "Defaults written. They apply after a restart of the head unit (\"Restart NBT\")."));
        }

        private static void RequireRt(Nbt nbt)
        {
            if (!nbt.Test("test -d '" + Rt + "'"))
            {
                throw new StepException(L.T("Pacchetto non installato: installa prima Android Auto / CarPlay.",
                    "Package not installed: install Android Auto / CarPlay first."));
            }
        }

        /// <summary>Creates or removes one empty marker file in NbtAndroidAutoRT and checks the result.</summary>
        private static void SetMarker(Nbt nbt, string name, bool present, string why)
        {
            string path = Rt + name;
            if (present)
            {
                nbt.Must("touch '" + path + "'", 30, null, true);
            }
            else
            {
                nbt.Must("rm -f '" + path + "'", 30, null, true);
            }
            bool now = nbt.Test("test -f '" + path + "'");
            if (now != present)
            {
                throw new StepException(L.T("Non riesco a ", "Could not ") + (present ? L.T("creare ", "create ") : L.T("rimuovere ", "remove ")) + path);
            }
            Log.Write("  " + (present ? "+ " : "- ") + name.TrimStart('/') + "   " + why);
        }

        /// <summary>Where the watchdog leaves its reports; they survive a restart.</summary>
        private static readonly string[] DumpDirs = { "/var/dump", "/var/dump/save" };

        /// <summary>
        /// BMW's media database, SELECT only, as in save_logs() of valinet's installer: it shows whether the car has the
        /// OnlineEntertainment slot that the music sources F3 and F6 need (ERROR 42, valinet/nbt-aacp #348).
        /// </summary>
        private static readonly string MediaQueries = string.Join("; ", new[]
        {
            "SELECT * FROM slots", "SELECT * FROM outputdevices", "SELECT * FROM zoneoutputs", "SELECT * FROM _custom_info_",
            "SELECT slotid, available, active FROM mediastores WHERE slotid IN (SELECT slotid FROM slots WHERE name = 'OnlineEntertainment')",
        }.Select(q => "LD_LIBRARY_PATH=/lib:/usr/lib /bin/qdbc -dmme \"" + q + "\" 2>&1")) + "; ls -l /mnt/quota/mm/OnlineEntertainment 2>&1";

        /// <summary>
        /// save_logs() of nbt_aa_installer.py (as of 2026.12.29.204), plus switch.log and this app's log. Only reads on the head
        /// unit. Two zips with the same files: the complete one, and one without personal data for a public report.
        /// The files asked for most come first, and each is on the PC's disk as soon as it is read: a connection that drops, or a
        /// PC that switches off, leaves what was collected. Missing: what could not be read any more, 0 = all of it.
        /// </summary>
        public static (string Complete, string Public, int Missing) SaveLogs(Nbt nbt)
        {
            string name = Path.Combine(AppPaths.Diagnostics, "nbt-classic-logs-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            string folder = name + "-in-progress";
            var files = new List<(string Name, byte[] Data)>();
            var missing = new List<string>();
            int count = 0;
            bool lost = false;

            void Keep(string entry, byte[] data)
            {
                files.Add((entry, data));
                string path = Path.Combine(folder, entry.Replace(':', '_').Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, data);
            }

            CmdResult? Ask(string command, int timeoutSec)
            {
                CmdResult? r = lost ? null : nbt.TryRun(command, timeoutSec);
                if (r == null && !lost)
                {
                    lost = true;
                    Log.Write(L.T("Collegamento caduto durante il salvataggio: tengo i file raccolti finora.", "Connection dropped while saving: the files collected so far are kept."));
                }
                return r;
            }

            void Report(string entry, string command, int timeoutSec)
            {
                CmdResult? r = Ask(command, timeoutSec);
                if (r == null || r.TimedOut)
                {
                    missing.Add(entry);
                    return;
                }
                Keep(entry, r.Output);
            }

            void Files(IEnumerable<string> paths)
            {
                foreach (string path in paths)
                {
                    if (!System.Text.RegularExpressions.Regex.IsMatch(path, @"^/[A-Za-z0-9_./:-]+$"))
                    {
                        Log.Write(L.T("  saltato (nome non ammesso): ", "  skipped (name not allowed): ") + path);
                        continue;
                    }
                    CmdResult? c = Ask("cat '" + path + "'", 120);
                    if (c == null || c.TimedOut)
                    {
                        missing.Add(path.TrimStart('/'));
                    }
                    else if (c.Ok)
                    {
                        Keep(path.TrimStart('/'), c.Output);
                        count++;
                    }
                }
            }

            List<string> Names(string dir)
            {
                CmdResult? r = Ask("ls '" + dir + "'", 30);
                if (r == null || r.TimedOut)
                {
                    missing.Add(dir.TrimStart('/') + "/*");
                    return new List<string>();
                }
                return !r.Ok ? new List<string>()
                    : r.Text.Split(new[] { '\n', '\r', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Where(n => n != "." && n != ".." && !n.Contains('/')).ToList();
            }

            UnitInfo u = UnitInfo.Read(nbt);
            Keep("versions.txt", Encoding.UTF8.GetBytes("NBT version: " + u.NbtVersion + "\nHMI version: " + u.HmiVersion + "\nNBT clock:   " + u.Clock + "\n\n" + u.Raw));
            Report("media.txt", MediaQueries, 30);
            Report("slog.txt", "sloginfo 2>/dev/null | tail -3000", 60);
            Report("overview.txt", "uname -a; ls -l '" + Rt + "' '" + SlotDir('a') + "' '" + SlotDir('b') + "' '" + Plugin + "' " + string.Join(" ", DumpDirs)
                + "; pidin 2>&1 | grep -e native_service -e nbt_ -e NmeCmdLine", 60);
            // CPU time per thread and BMW's CPU budgets, as save_logs() since 2026.12.26: for units that are slow or restart (#408)
            Report("cpu.txt", "date; pidin ttimes 2>&1; aps show -v 2>&1", 60);
            CmdResult? knob = Ask("tail -4000 '" + NativeDir + "/knob.log'", 60);
            if (knob == null || knob.TimedOut)
            {
                missing.Add(NativeDir.TrimStart('/') + "/knob.log");
            }
            else if (knob.Ok && knob.Output.Length > 0)
            {
                Keep(NativeDir.TrimStart('/') + "/knob.log", knob.Output);
                count++;
            }
            Files(new[]
            {
                // why an Android phone did not switch to Android Auto (valinet asks for it, #408)
                NativeDir + "/switch.log",
                "/fs/ram3/nbt-aa-plugin.log", "/fs/ram3/nbt-aa-boot.log", "/fs/ram3/nbt-aa-state", "/fs/ram3/nbt-cluster.log",
                "/fs/ram3/nbt-aa-native/iap.log", "/fs/ram3/nbt-aa-native/btipod.log", "/fs/ram3/nbt-aa-native/sound.log", Rt + "/iap.off",
                "/fs/ram3/nbt-aa-native/decoder.notes", "/fs/ram3/nbt-reboot.log", Rt + "/gateway", Rt + "/VERSION", Rt + "/vid.dpi",
                Rt + "/sessions.log", Rt + "/sessions.log.1",
                NativeDir + "/native.log", SlotInfo, SlotFile, SlotDir('a') + "/version", SlotDir('b') + "/version",
                Rt + "/boot.guard", Rt + "/boot.guard.log", AudioSource,
                NativeDir + "/wifi.log", NativeDir + "/wifi.log.1", NativeDir + "/iapgate.log", NativeDir + "/btlink.log", "/fs/ram3/nbt-keygen.log",
                RequestFile, UpdateDir + "/slot/version", SrmConfig, "/fs/ram3/nbt-aa-srm", "/dev/shmem/nbt-aa-srm-hook.log",
            });
            // what a restart leaves on flash: the watchdog's reports (wd_err_*.log, CPU use and every thread)
            foreach (string dir in DumpDirs)
            {
                Files(Names(dir).Where(n => n.EndsWith(".log", StringComparison.Ordinal)).Select(n => dir + "/" + n));
            }
            // the newest graphics freeze: first and last snapshot
            string? freeze = Names(Rt).Where(n => n.StartsWith("freeze-", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal).LastOrDefault();
            if (freeze != null)
            {
                List<string> snaps = Names(Rt + "/" + freeze).OrderBy(n => n, StringComparer.Ordinal).ToList();
                foreach (string snap in snaps.Take(1).Concat(snaps.Skip(1).TakeLast(1)))
                {
                    string dir = Rt + "/" + freeze + "/" + snap;
                    Files(Names(dir).Select(n => dir + "/" + n));
                }
            }
            Files(SessionLogs(Names(NativeDir)).Select(n => NativeDir + "/" + n));
            foreach (string dir in new[] { Rt + "/logs", Rt + "/logs.prev", Rt + "/snapshots" })
            {
                Files(Names(dir).Select(n => dir + "/" + n));
            }

            if (missing.Count > 0)
            {
                Keep("missing.txt", Encoding.UTF8.GetBytes((lost ? "The connection to the head unit dropped while saving." : "The head unit did not answer in time for some files.")
                    + " Not in this zip:\n" + string.Join("\n", missing) + "\n"));
            }
            Keep("nbt-companion-classic.log", File.ReadAllBytes(Log.FilePath));

            string part = missing.Count > 0 ? "-partial" : "";
            string complete = name + part + "-complete.zip";
            string cleaned = name + part + "-public.zip";
            WriteZip(complete, files);
            var privacy = new Privacy();
            WriteZip(cleaned, privacy.Clean(files));
            Directory.Delete(folder, true);
            Log.Write(count + L.T(" file della testata salvati: ", " files of the head unit saved: ") + complete);
            Log.Write(L.T("Copia senza dati personali: ", "Copy without personal data: ") + cleaned + L.T(" (valori tolti: ", " (values removed: ") + privacy.Places + L.T(", elenco in privacy.txt)", ", list in privacy.txt)"));
            if (missing.Count > 0)
            {
                Log.Write(L.T("Diagnostica PARZIALE, elenco di quello che manca in missing.txt: ", "PARTIAL diagnostics, what is missing is listed in missing.txt: ") + missing.Count);
            }
            return (complete, cleaned, missing.Count);
        }

        private static void WriteZip(string path, IEnumerable<(string Name, byte[] Data)> files)
        {
            // under another name until it is complete
            string part = path + ".part";
            using (var fs = new FileStream(part, FileMode.Create))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach ((string name, byte[] data) in files)
                {
                    Add(zip, name, data);
                }
            }
            File.Move(part, path);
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
