using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NbtClassic.Core
{
    /// <summary>One of the two complete versions the package keeps since 2026.12.14 (NbtAndroidAutoRT/slot-a, slot-b).</summary>
    public sealed class AaSlot
    {
        public char Letter { get; set; }

        /// <summary>The real plugin (libNbtAndroidAutoMain.so) is there.</summary>
        public bool Present { get; set; }

        /// <summary>"unproven": half written, cut short at its first start, or running its first 2 minutes right now.</summary>
        public bool Unproven { get; set; }

        /// <summary>"proven": the slot has run for 2 minutes once.</summary>
        public bool Proven { get; set; }

        public string Version { get; set; } = "";

        public string Name
        {
            get { return char.ToUpperInvariant(Letter).ToString(); }
        }

        /// <summary>The loader of the package starts it: plugin there and no mark (valid() of aa_loader.c).</summary>
        public bool Startable
        {
            get { return Present && !Unproven; }
        }
    }

    /// <summary>What the loader of the package did at this start of the head unit (aa_loader.c, /fs/ram3/nbt-aa-slot-info).</summary>
    public enum PluginLoad
    {
        /// <summary>No file: iDrive has not loaded the plugin since the start.</summary>
        NotLoaded,
        Running,

        /// <summary>Switched off by the stick with disable_aacp.txt or by the file "disabled".</summary>
        SwitchedOff,

        /// <summary>Both slots empty or rejected.</summary>
        NoGoodSlot,
    }

    /// <summary>
    /// The two-slot layout of the package (2026.12.14 and later): the same steps, in the same order, as install(),
    /// write_files(), install_plugin_folder() and ssh_reset() of nbt_aa_installer.py 2026.12.14.
    /// </summary>
    public static partial class AaInstaller
    {
        private const string SlotFile = Rt + "/slot";
        private const string SlotInfo = "/fs/ram3/nbt-aa-slot-info";
        private const string SlotLink = "/fs/ram3/nbt-aa-slot";
        private const string NativeDir = "/fs/ram3/nbt-aa-native";
        private const string SlotMain = "libNbtAndroidAutoMain.so";
        private const string SlotMark = "unproven";
        private const string SlotProven = "proven";
        private const string FirstNewGeneration = "2026.12.08";

        private static readonly Regex SafeName = new Regex(@"^[A-Za-z0-9_][A-Za-z0-9_.+-]*$");
        private static readonly uint[] CksumTable = BuildCksumTable();

        private static string SlotDir(char slot)
        {
            return Rt + "/slot-" + slot;
        }

        private static char OtherSlot(char slot)
        {
            return slot == 'a' ? 'b' : 'a';
        }

        private static AaSlot ReadSlot(Nbt nbt, char letter)
        {
            string dir = SlotDir(letter);
            var s = new AaSlot
            {
                Letter = letter,
                Present = nbt.Test("test -f '" + dir + "/" + SlotMain + "'"),
                Unproven = nbt.Test("test -e '" + dir + "/" + SlotMark + "'"),
                Proven = nbt.Test("test -e '" + dir + "/" + SlotProven + "'"),
            };
            byte[]? v = s.Present ? nbt.Cat(dir + "/version") : null;
            s.Version = v != null ? Encoding.ASCII.GetString(v).Split('\n')[0].Trim() : "";
            return s;
        }

        private static PluginLoad ReadPluginLoad(Nbt nbt)
        {
            byte[]? info = nbt.Cat(SlotInfo);
            if (info == null)
            {
                return PluginLoad.NotLoaded;
            }
            Match m = Regex.Match(Encoding.ASCII.GetString(info), @"^running=(\S+)", RegexOptions.Multiline);
            return !m.Success ? PluginLoad.NotLoaded
                : m.Groups[1].Value == "disabled" ? PluginLoad.SwitchedOff
                : m.Groups[1].Value == "none" ? PluginLoad.NoGoodSlot : PluginLoad.Running;
        }

        /// <summary>slot_state(): the slot started at this boot (null: none) and the one the slot file names ('a' when missing).</summary>
        private static (char? running, char selected) ReadSlotState(Nbt nbt)
        {
            char? running = null;
            byte[]? info = nbt.Cat(SlotInfo);
            if (info != null)
            {
                Match m = Regex.Match(Encoding.ASCII.GetString(info), @"^running=([ab])", RegexOptions.Multiline);
                if (m.Success)
                {
                    running = m.Groups[1].Value[0];
                }
            }
            byte[]? file = nbt.Cat(SlotFile);
            string text = file != null ? Encoding.ASCII.GetString(file).Trim().ToLowerInvariant() : "";
            return (running, text.StartsWith("b", StringComparison.Ordinal) ? 'b' : 'a');
        }

        // ------------------------------------------------------------------ what may go on top of what

        /// <summary>0 nothing, 1 up to 2026.11.28, 2 = 2026.12.08 (one folder), 3 two slots, 4 two slots with the boot service (valinet 2026.12.24 and later).</summary>
        private static int Generation(InstalledAa i)
        {
            if (i.BootService)
            {
                return 4;
            }
            if (i.Slots)
            {
                return 3;
            }
            if (!i.PluginPresent && i.Version.Length == 0)
            {
                return 0;
            }
            return i.OldSound || AaPackage.CompareVersions(i.Version, FirstNewGeneration) < 0 ? 1 : 2;
        }

        private static int Generation(AaPackage p)
        {
            if (p.Slots)
            {
                return p.Staged ? 4 : 3;
            }
            return p.Has("iap.sh") || AaPackage.CompareVersions(p.Version, FirstNewGeneration) < 0 ? 1 : 2;
        }

        /// <summary>
        /// True when what is on the head unit has to be removed first (and the head unit restarted): the packages up to
        /// 2026.11.28 have other files and another menu place, and an older kind of package never goes on top of a newer one.
        /// </summary>
        public static bool NeedsUninstallFirst(InstalledAa installed, AaPackage pkg)
        {
            int have = Generation(installed);
            int want = Generation(pkg);
            return have != 0 && have != want && !(have >= 2 && want > have && want >= 3);
        }

        private static void RequireCompatible(Nbt nbt, AaPackage pkg)
        {
            if (AaPackage.TooOld(pkg.Version))
            {
                throw new StepException(L.T("La ", "Version ") + pkg.Version + L.T(" non viene installata: le versioni fino alla 2026.11.28 non hanno protezioni contro i riavvii continui. Niente e' stato scritto.",
                    " is not installed: versions up to 2026.11.28 have no protection against a restart loop. Nothing was written."));
            }
            InstalledAa now = ReadInstalled(nbt);
            if (NeedsUninstallFirst(now, pkg))
            {
                throw new StepException(L.T("Sulla testata c'e' ", "The head unit has ") + now.Summary()
                    + L.T(": va rimosso e la testata riavviata prima di installare ", ": it has to be removed and the head unit restarted before installing ")
                    + pkg.Version + L.T(". Niente e' stato scritto.", ". Nothing was written."));
            }
        }

        // ------------------------------------------------------------------ install

        private static void InstallSlots(Nbt nbt, AaPackage pkg)
        {
            nbt.Must("chmod 700 '" + Rt + "'", 30);
            (char? running, char selected) = ReadSlotState(nbt);
            // the slot not running: the running version stays as the fallback
            char target = running.HasValue ? OtherSlot(running.Value) : selected;
            string dir = SlotDir(target);
            Log.Write(L.T("Installo nello slot ", "Installing into slot ") + char.ToUpperInvariant(target) + L.T(" (in uso ora: ", " (running now: ")
                + (running.HasValue ? char.ToUpperInvariant(running.Value).ToString() : L.T("nessuno", "none")) + ")");
            List<PayloadFile> plugin = pkg.Files.Where(f => f.Target.StartsWith(Plugin + "/", StringComparison.Ordinal)).ToList();
            List<PayloadFile> rest = pkg.Files.Where(f => !f.Target.StartsWith(Plugin + "/", StringComparison.Ordinal)).ToList();

            if (AnyKnobFix(nbt))
            {
                rest = rest.Select(f => KeepKnobFix(f, pkg)).ToList();
            }
            if (AnyBtMusic(nbt))
            {
                rest = rest.Select(f => KeepBtMusic(f, pkg)).ToList();
            }

            // 1. the mark first: until the slot is complete the loader does not start it; a new version proves itself again
            nbt.Must("mkdir -p '" + dir + "' && touch '" + dir + "/" + SlotMark + "' && rm -f '" + dir + "/" + SlotProven + "'", 30);
            int reconnects = nbt.Reconnects;
            List<(PayloadFile file, string path)> entries = rest.Select(f => (f, f.PathIn(target))).ToList();
            WriteFiles(nbt, entries);
            WriteAgainAfterDrop(nbt, reconnects, entries);
            // files of an older version this package does not have (boot.sh would still start a program it finds)
            var slotNames = new HashSet<string>(rest.Where(f => f.InSlot).Select(f => f.Name));
            foreach (string name in Listing(nbt, dir))
            {
                if (slotNames.Contains(name) || name == SlotMark || name == "version")
                {
                    continue;
                }
                Log.Write("  remove " + name + L.T(" (non e' in questo pacchetto)", " (not in this package)"));
                nbt.Run("rm -rf '" + dir + "/" + name + "'", 60, null, true);
            }
            nbt.Put(Encoding.ASCII.GetBytes(pkg.Version + "\n"), dir + "/version", "644");

            // 2. complete: the mark goes, then the slot file names the slot
            nbt.Must("rm -f '" + dir + "/" + SlotMark + "'", 30);
            nbt.Put(Encoding.ASCII.GetBytes(target + "\n"), SlotFile, "644");

            // 3. the loader and its manifest
            InstallPluginFolder(nbt, plugin);

            // 4. before the slots the programs were in the package folder itself; settings and logs stay
            string moved = string.Join(" ", slotNames.Append("VERSION").OrderBy(n => n, StringComparer.Ordinal).Select(n => "'" + n + "'"));
            nbt.Run("cd '" + Rt + "' && rm -f " + moved, 60, null, true);
            // the running slot: this install and the restart after it are no crash
            nbt.Run("rm -f '" + SlotLink + "/" + SlotMark + "'", 30, null, true);
            nbt.Must("test -f '" + Rt + "/vid.dpi' || echo 100 > '" + Rt + "/vid.dpi'", 30);
            nbt.Must("rm -f '" + Rt + "/disabled'", 30);
            nbt.Run("rm -f '" + Rt + "/gateway'", 30, null, true);
            nbt.Run("ls -l '" + Rt + "' '" + dir + "' '" + Plugin + "'", 30);

            AaSlot done = ReadSlot(nbt, target);
            (char? _, char now) = ReadSlotState(nbt);
            if (now != target || !done.Startable || done.Version != pkg.Version)
            {
                throw new StepException(L.T("Installazione scritta ma riletta diversa dall'atteso (slot ", "Install written but read back differently (slot ") + done.Name + ").");
            }
            Log.Write(L.T("Slot ", "Slot ") + done.Name + L.T(" completo: parte dal prossimo riavvio della testata.", " complete: used from the next restart of the head unit."));
        }

        /// <summary>write_files(): a file the head unit already has (same CRC and size in cksum) is not written again.</summary>
        private static void WriteFiles(Nbt nbt, List<(PayloadFile file, string path)> entries)
        {
            Dictionary<string, (uint crc, long size)> sums = InstalledSums(nbt, entries.Select(e => e.path));
            int same = 0;
            int n = 0;
            foreach ((PayloadFile file, string path) in entries)
            {
                n++;
                bool equal = IsSame(sums, path, file.Data);
                Log.Write((equal ? "  same  " : "  write ") + file.Name.PadRight(46) + " " + file.Data.Length.ToString().PadLeft(8) + " bytes  (" + n + "/" + entries.Count + ")");
                if (equal)
                {
                    nbt.Must("chmod " + file.Mode + " '" + Nbt.CheckedPath(path) + "'", 30, null, true);
                    same++;
                }
                else
                {
                    nbt.Put(file.Data, path, file.Mode);
                }
            }
            Log.Write("  " + same + L.T(" file su ", " of ") + entries.Count + L.T(" gia' uguali, non riscritti", " files unchanged, not written again"));
        }

        /// <summary>
        /// The connection dropped while the files were written and came back: the head unit may have restarted in between, so
        /// all of them are checked again (cksum) before the package is declared complete; what is missing is written.
        /// </summary>
        private static void WriteAgainAfterDrop(Nbt nbt, int reconnects, List<(PayloadFile file, string path)> entries)
        {
            while (nbt.Reconnects != reconnects)
            {
                reconnects = nbt.Reconnects;
                Log.Write(L.T("Il collegamento era caduto: ricontrollo tutti i file sulla testata.", "The connection had dropped: checking all the files on the head unit again."));
                WriteFiles(nbt, entries);
            }
        }

        /// <summary>
        /// install_plugin_folder(): the loader and the manifest are written into plugin.new and swapped in with two
        /// renames, so iDrive finds the old pair, no folder or the new pair, never one of each.
        /// </summary>
        private static void InstallPluginFolder(Nbt nbt, List<PayloadFile> files)
        {
            Dictionary<string, (uint crc, long size)> sums = InstalledSums(nbt, files.Select(f => f.Target));
            bool sameNames = Listing(nbt, Plugin).OrderBy(x => x, StringComparer.Ordinal)
                .SequenceEqual(files.Select(f => f.Name).OrderBy(x => x, StringComparer.Ordinal));
            if (sameNames && files.All(f => IsSame(sums, f.Target, f.Data)))
            {
                Log.Write(L.T("  loader e manifest gia' uguali", "  loader and manifest unchanged"));
                return;
            }
            string fresh = Rt + "/plugin.new";
            string old = Rt + "/plugin.old";
            nbt.Must("rm -rf '" + fresh + "' '" + old + "' && mkdir -p '" + fresh + "'", 60);
            foreach (PayloadFile f in files)
            {
                Log.Write("  write " + f.Name.PadRight(46) + " " + f.Data.Length.ToString().PadLeft(8) + " bytes");
                nbt.Put(f.Data, fresh + "/" + f.Name, f.Mode);
            }
            // one command: the head unit finishes it even if the connection drops right after
            nbt.Must("(test ! -d '" + Plugin + "' || mv '" + Plugin + "' '" + old + "') && mv '" + fresh + "' '" + Plugin + "' && rm -rf '" + old + "'", 60);
        }

        /// <summary>Names in a folder of the head unit without "." and ".." (its ls lists them for root) and without unusual names.</summary>
        private static List<string> Listing(Nbt nbt, string folder)
        {
            CmdResult r = nbt.Run("ls '" + folder + "'", 30, null, true);
            return r.Text.Split(new[] { '\n', '\r', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Where(n => SafeName.IsMatch(n)).ToList();
        }

        private static Dictionary<string, (uint crc, long size)> InstalledSums(Nbt nbt, IEnumerable<string> paths)
        {
            var sums = new Dictionary<string, (uint, long)>();
            string list = string.Join(" ", paths.Select(p => "'" + Nbt.CheckedPath(p) + "'"));
            CmdResult r = nbt.Run("cksum " + list + " 2>/dev/null", 120, null, true);
            foreach (string line in r.Text.Split('\n'))
            {
                string[] p = line.Trim().Split(new[] { ' ', '\t' }, 3, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 3 && uint.TryParse(p[0], out uint crc) && long.TryParse(p[1], out long size))
                {
                    sums[p[2]] = (crc, size);
                }
            }
            return sums;
        }

        private static bool IsSame(Dictionary<string, (uint crc, long size)> sums, string path, byte[] data)
        {
            return sums.TryGetValue(path, out (uint crc, long size) s) && s.size == data.Length && s.crc == Cksum(data);
        }

        private static uint[] BuildCksumTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i << 24;
                for (int k = 0; k < 8; k++)
                {
                    c = (c & 0x80000000) != 0 ? (c << 1) ^ 0x04C11DB7 : c << 1;
                }
                table[i] = c;
            }
            return table;
        }

        /// <summary>The POSIX cksum CRC: over the data and then its length.</summary>
        private static uint Cksum(byte[] data)
        {
            uint crc = 0;
            foreach (byte b in data)
            {
                crc = (crc << 8) ^ CksumTable[(crc >> 24) ^ b];
            }
            for (long n = data.Length; n > 0; n >>= 8)
            {
                crc = (crc << 8) ^ CksumTable[(crc >> 24) ^ (byte)n];
            }
            return ~crc;
        }

        // ------------------------------------------------------------------ back to the other slot

        /// <summary>
        /// The slot file names the other slot, as About on the page does. A slot with the "unproven" mark is refused: it is
        /// half written or its first start was cut short. The slot running now is always allowed (it cancels an install).
        /// </summary>
        public static void SwitchSlot(Nbt nbt)
        {
            RequireNoPending(nbt);
            InstalledAa i = ReadInstalled(nbt);
            AaSlot? to = i.OtherSlot;
            if (!i.Slots || to == null || !to.Present)
            {
                throw new StepException(L.T("Nell'altro slot non c'e' nessuna versione.", "There is no version in the other slot."));
            }
            if (to.Unproven && i.Running != to.Letter)
            {
                throw new StepException(L.T("La versione nello slot ", "The version in slot ") + to.Name
                    + L.T(" e' incompleta o il suo primo avvio e' stato interrotto: non la seleziono. Per usarla va installata di nuovo.",
                        " is incomplete or its first start was cut short: it is not selected. To use it, install it again."));
            }
            nbt.Put(Encoding.ASCII.GetBytes(to.Letter + "\n"), SlotFile, "644");
            if (ReadSlotState(nbt).selected != to.Letter)
            {
                throw new StepException(L.T("File dello slot riletto diverso dall'atteso.", "Slot file read back differently."));
            }
            Log.Write(L.T("Dal prossimo riavvio parte lo slot ", "From the next restart slot ") + to.Name + L.T(" (", " is used (") + to.Version + ").");
        }

        // ------------------------------------------------------------------ options of 2026.12.14

        private const string MIphone500 = "/carplay.500ma";
        private const string AudioSource = Rt + "/audio-source";

        /// <summary>CarPlay offers the iPhone 500 mA instead of 1 A (Advanced on the page; read at each connection).</summary>
        public static void SetIphone500(Nbt nbt, bool on)
        {
            if (on)
            {
                RequireSupport(nbt, "nbt_carplay", "carplay.500ma");
            }
            RequireRt(nbt);
            SetMarker(nbt, MIphone500, on, on ? L.T("iPhone a 500 mA: vale dal prossimo collegamento dell'iPhone", "iPhone at 500 mA: from the next connection of the iPhone")
                : L.T("iPhone a 1 A (predefinito): vale dal prossimo collegamento dell'iPhone", "iPhone at 1 A (default): from the next connection of the iPhone"));
        }

        /// <summary>Audio source F6 instead of F3 (Advanced on the page; read at the start, so after a restart).</summary>
        public static void SetAudioF6(Nbt nbt, bool on)
        {
            if (on)
            {
                RequireSupport(nbt, "native_service", "audio-source");
            }
            RequireRt(nbt);
            if (on)
            {
                nbt.Put(Encoding.ASCII.GetBytes("f6\n"), AudioSource, "644");
            }
            else
            {
                nbt.Must("rm -f '" + AudioSource + "'", 30, null, true);
            }
            if (ReadAudioF6(nbt) != on)
            {
                throw new StepException(L.T("Sorgente audio riletta diversa dall'atteso.", "Audio source read back differently."));
            }
            Log.Write("  audio-source " + (on ? "F6" : L.T("F3 (predefinita)", "F3 (default)")) + L.T(": vale dopo un riavvio della testata", ": applies after a restart of the head unit"));
        }

        private static bool ReadAudioF6(Nbt nbt)
        {
            byte[]? b = nbt.Cat(AudioSource);
            return b != null && Encoding.ASCII.GetString(b).StartsWith("f6", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The installed program must know the option (its file name is in the program), else the file would do nothing.</summary>
        private static void RequireSupport(Nbt nbt, string program, string option)
        {
            string dir = ReadInstalled(nbt).Slots ? SlotDir(ReadSlotState(nbt).selected) : Rt;
            byte[]? data = nbt.Cat(dir + "/" + program);
            if (data == null || data.AsSpan().IndexOf(Encoding.ASCII.GetBytes(option)) < 0)
            {
                throw new StepException(L.T("Il pacchetto installato non ha questa opzione: serve la 2026.12.14 o successiva. Niente e' stato scritto.",
                    "The installed package does not have this option: 2026.12.14 or later is needed. Nothing was written."));
            }
        }

        // ------------------------------------------------------------------ restart

        /// <summary>
        /// nbt_reset to run, as ssh_reset(): of the running slot, of the selected slot, of the package waiting for the restart
        /// (first install of valinet's package), of the old single folder. "" if none.
        /// </summary>
        private static string FindResetTool(Nbt nbt, out bool ownServer)
        {
            ownServer = true;
            foreach (string dir in new[] { SlotLink, SlotDir(ReadSlotState(nbt).selected), UpdateDir + "/slot" })
            {
                if (nbt.Test("test -x '" + dir + "/nbt_reset'"))
                {
                    return dir + "/nbt_reset";
                }
            }
            ownServer = false;
            return nbt.Test("test -x '" + Rt + "/nbt_reset'") ? Rt + "/nbt_reset" : "";
        }

        /// <summary>Restart sent from this PC through the car's gateway: nothing of the package is needed on the head unit.</summary>
        public static void RestartFromPc(string nbtHost, string gateway)
        {
            if (gateway.Length == 0)
            {
                gateway = FindGateway(nbtHost);
            }
            if (gateway.Length == 0)
            {
                throw new StepException(L.T("Nessun gateway trovato: riavvio non inviato. Cavo inserito e quadro acceso? L'indirizzo si puo' anche scrivere nel campo \"Gateway\".",
                    "No gateway found: restart not sent. Is the cable in the car and the ignition on? The address can also be written in the \"Gateway\" field."));
            }
            Log.Write(L.T("Mando il riavvio da questo PC tramite il gateway ", "Sending the restart from this PC through the gateway ") + gateway + " ...");
            DiagNet.ResetHeadUnit(gateway);
            Log.Write(L.T("La testata ha accettato il riavvio (51 01).", "The head unit accepted the restart (51 01)."));
        }

        // ------------------------------------------------------------------ logs

        /// <summary>The two newest session logs of each program (kind-number.log) still in RAM.</summary>
        private static IEnumerable<string> NewestSessionLogs(Nbt nbt)
        {
            List<string> names = Listing(nbt, NativeDir);
            foreach (string kind in new[] { "carplay", "nbt_decoder", "capture" })
            {
                foreach (string n in names.Select(x => (name: x, m: Regex.Match(x, "^" + kind + @"-(\d{1,9})\.log$")))
                    .Where(x => x.m.Success).OrderByDescending(x => int.Parse(x.m.Groups[1].Value)).Take(2).Select(x => x.name))
                {
                    yield return NativeDir + "/" + n;
                }
            }
        }
    }
}
