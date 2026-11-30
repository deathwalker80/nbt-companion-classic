using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Renci.SshNet;

namespace NbtClassic.Core
{
    /// <summary>
    /// SSH on the original NBT. The stock unit does not accept SSH logins. The documented way without opening the unit
    /// (Bimmerfest "Enable SSH", tested by its author on NBT ID4, I-level F025-17-03-510): a USB stick (FAT32) with only
    /// a file UPDxxxxx.bin made by HU Tool (Patching -> NBT-SSH -> Generate), iDrive -> Software update; the update ends
    /// with an error, and SSH answers on port 31 while the stick is in (root / ts&amp;SK412). Then in sysetshell:
    /// connect / login Diagnose / setk SYS_DEBUG=0x01 / store / exit makes SSH permanent on port 22 after the unit sleeps.
    /// The same sysetshell lines are in the serial (UART) guides for the NBT. This app does NOT make or hold the .bin
    /// (HU Tool is a closed third-party program): it copies a .bin the user already has onto the stick, and runs the
    /// sysetshell step. Closing SSH again on the NBT has no documented procedure: not offered.
    /// </summary>
    public static class SshUnlock
    {
        public static readonly string[] SysetLines = { "connect", "login Diagnose", "setk SYS_DEBUG=0x01", "store" };

        private static readonly Regex Prompt = new Regex(@"syset:>\s*$", RegexOptions.Compiled);
        private static readonly Regex Trouble = new Regex(@"error|fail|denied|unknown|invalid|not allowed|not permitted|refused|password",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Runs the sysetshell lines in an interactive shell. Every line is sent only after the prompt "syset:>" came back;
        /// if a prompt does not come, or an answer has words of an error, it stops BEFORE "store" (and leaves sysetshell
        /// with "exit", nothing stored). Everything the head unit prints goes to the log.
        /// </summary>
        public static void MakePermanent(Nbt nbt)
        {
            if (nbt.Port != DiagNet.UsbSshPort)
            {
                throw new StepException(L.T("Questo passo si fa collegati alla porta 31 (chiavetta inserita). Ora il collegamento e' sulla porta ",
                    "This step is done connected on port 31 (stick in). The connection is now on port ") + nbt.Port + ".");
            }
            if (DiagNet.PortOpen(nbt.Host, DiagNet.SshPort, 1500))
            {
                throw new StepException(L.T("La porta 22 risponde gia': l'SSH e' gia' permanente, non c'e' niente da fare.",
                    "Port 22 already answers: SSH is already permanent, nothing to do."));
            }
            // no pre-check with type/which (not sure they exist in the head unit's shell): if sysetshell is missing,
            // its prompt never comes and the step stops below with nothing written
            using ShellStream sh = nbt.OpenShell();
            string start = Drain(sh, 2500);
            Log.Write("shell> " + Clean(start));
            sh.WriteLine("sysetshell");
            string? got = ReadUntilPrompt(sh, 30);
            if (got == null)
            {
                Leave(sh, false);
                throw new StepException(L.T("sysetshell non ha mostrato il prompt \"syset:>\" entro 30 s (manca o risponde diverso): mi fermo, non scrivo nulla.",
                    "sysetshell did not show the prompt \"syset:>\" within 30 s (missing or answering differently): stopping, nothing written."));
            }
            Log.Write("syset> " + Clean(got));
            for (int i = 0; i < SysetLines.Length; i++)
            {
                string line = SysetLines[i];
                bool isStore = line == "store";
                Log.Write("syset:> " + line);
                sh.WriteLine(line);
                string? answer = ReadUntilPrompt(sh, isStore ? 60 : 30);
                string shown = answer == null ? "" : Clean(answer);
                if (shown.Length > 0)
                {
                    Log.Write(shown);
                }
                if (answer == null)
                {
                    Leave(sh, true);
                    throw new StepException(L.T("Nessun prompt dopo \"", "No prompt after \"") + line + L.T("\" entro il tempo: mi fermo", "\" in time: stopping")
                        + (isStore ? L.T(" (store inviato: controlla la porta 22 dopo il riposo dell'auto).", " (store was sent: check port 22 after the car has slept).")
                            : L.T(" prima di \"store\", nulla salvato.", " before \"store\", nothing stored.")));
                }
                string body = AnswerBody(answer, line);
                if (Trouble.IsMatch(body))
                {
                    Leave(sh, true);
                    throw new StepException(L.T("La testata ha risposto a \"", "The head unit answered \"") + line + "\": " + body.Trim()
                        + (isStore ? L.T("  (dopo store: controlla la porta 22 dopo il riposo dell'auto)", "  (after store: check port 22 after the car has slept)")
                            : L.T("  -> mi fermo prima di \"store\", nulla salvato.", "  -> stopping before \"store\", nothing stored.")));
                }
            }
            Leave(sh, true);
            Log.Write(L.T("SYS_DEBUG=0x01 salvato. Ora: togli la chiavetta, scollega i cavi, chiudi l'auto e lasciala andare a riposo (testata spenta). Al prossimo avvio l'SSH risponde sulla porta 22 con le stesse credenziali.",
                "SYS_DEBUG=0x01 stored. Now: remove the stick, unplug the cables, lock the car and let it go to sleep (head unit off). At the next start SSH answers on port 22 with the same credentials."));
        }

        /// <summary>Leaves sysetshell ("exit") and then the shell. Nothing is stored by "exit".</summary>
        private static void Leave(ShellStream sh, bool inSyset)
        {
            try
            {
                if (inSyset)
                {
                    sh.WriteLine("exit");
                    string a = Drain(sh, 3000);
                    Log.Write("syset:> exit" + (Clean(a).Length > 0 ? "\n" + Clean(a) : ""));
                }
                sh.WriteLine("exit");
                Drain(sh, 1500);
            }
            catch (Exception ex)
            {
                Log.Write("exit: " + ex.Message);
            }
        }

        /// <summary>What the head unit printed for a line, without the echo of the line and without the prompt.</summary>
        private static string AnswerBody(string answer, string line)
        {
            string a = answer.Replace("\r", "");
            int i = a.IndexOf(line, StringComparison.Ordinal);
            if (i >= 0)
            {
                a = a.Substring(i + line.Length);
            }
            return Prompt.Replace(a, "").Trim();
        }

        private static string? ReadUntilPrompt(ShellStream sh, int seconds)
        {
            var sb = new StringBuilder();
            DateTime end = DateTime.Now.AddSeconds(seconds);
            var buf = new byte[4096];
            while (DateTime.Now < end)
            {
                if (sh.DataAvailable)
                {
                    int n = sh.Read(buf, 0, buf.Length);
                    if (n > 0)
                    {
                        sb.Append(Encoding.UTF8.GetString(buf, 0, n));
                        if (Prompt.IsMatch(sb.ToString().Replace("\r", "")))
                        {
                            return sb.ToString();
                        }
                        continue;
                    }
                }
                Thread.Sleep(100);
            }
            if (sb.Length > 0)
            {
                Log.Write(L.T("(ricevuto senza prompt) ", "(received without a prompt) ") + Clean(sb.ToString()));
            }
            return null;
        }

        private static string Drain(ShellStream sh, int ms)
        {
            var sb = new StringBuilder();
            DateTime end = DateTime.Now.AddMilliseconds(ms);
            var buf = new byte[4096];
            while (DateTime.Now < end)
            {
                if (sh.DataAvailable)
                {
                    int n = sh.Read(buf, 0, buf.Length);
                    if (n > 0)
                    {
                        sb.Append(Encoding.UTF8.GetString(buf, 0, n));
                        continue;
                    }
                }
                Thread.Sleep(100);
            }
            return sb.ToString();
        }

        /// <summary>Terminal output without escape sequences and control characters, for the log.</summary>
        public static string Clean(string s)
        {
            s = Regex.Replace(s, @"\x1B\[[0-9;?]*[A-Za-z]", "");
            s = Regex.Replace(s, @"[\x00-\x08\x0B\x0C\x0E-\x1F\x7F]", "");
            return s.Replace("\r", "").Trim();
        }

        // ------------------------------------------------------------------ USB stick

        public sealed class StickDrive
        {
            public string Root { get; set; } = "";
            public string Label { get; set; } = "";
            public string Format { get; set; } = "";
            public long SizeMb { get; set; }

            public override string ToString()
            {
                return Root.TrimEnd('\\') + "  " + (Label.Length > 0 ? Label + "  " : "") + Format + "  " + SizeMb + " MB";
            }
        }

        public static List<StickDrive> RemovableDrives()
        {
            var list = new List<StickDrive>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Removable || !d.IsReady)
                    {
                        continue;
                    }
                    list.Add(new StickDrive { Root = d.RootDirectory.FullName, Label = d.VolumeLabel, Format = d.DriveFormat, SizeMb = d.TotalSize / (1024 * 1024) });
                }
                catch (IOException)
                {
                    // drive gone while reading
                }
            }
            return list;
        }

        /// <summary>The five digits of the file name: the last five characters of the VIN when they are digits, else "".</summary>
        public static string NumberFromVin(string vin)
        {
            if (vin.Length != 17)
            {
                return "";
            }
            string tail = vin.Substring(12);
            return tail.All(char.IsDigit) ? tail : "";
        }

        /// <summary>
        /// Copies the user's .bin to the root of the stick as UPD&lt;5 digits&gt;.bin and reads it back. The stick must be
        /// FAT32 and empty (the guide wants only the .bin on it): the app never formats or deletes anything on it.
        /// </summary>
        public static string PrepareStick(StickDrive drive, string binPath, string number)
        {
            if (!Regex.IsMatch(number, @"^[0-9]{5}$"))
            {
                throw new StepException(L.T("Il numero del file deve essere di 5 cifre.", "The file number must be 5 digits."));
            }
            var fi = new FileInfo(binPath);
            if (!fi.Exists || fi.Length == 0 || fi.Length > 64L * 1024 * 1024)
            {
                throw new StepException(L.T("File .bin mancante, vuoto o piu' grande di 64 MB: ", "The .bin file is missing, empty or larger than 64 MB: ") + binPath);
            }
            var d = new DriveInfo(drive.Root);
            if (!d.IsReady || d.DriveType != DriveType.Removable)
            {
                throw new StepException(L.T("La chiavetta non e' pronta o non e' un'unita' rimovibile: ", "The stick is not ready or not a removable drive: ") + drive.Root);
            }
            if (!string.Equals(d.DriveFormat, "FAT32", StringComparison.OrdinalIgnoreCase))
            {
                throw new StepException(L.T("La chiavetta e' formattata ", "The stick is formatted ") + d.DriveFormat
                    + L.T(": serve FAT32. Formattala tu in FAT32 (l'app non formatta).", ": FAT32 is needed. Format it as FAT32 yourself (the app does not format)."));
            }
            string[] content = Directory.GetFileSystemEntries(d.RootDirectory.FullName)
                .Where(p => !string.Equals(Path.GetFileName(p), "System Volume Information", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (content.Length > 0)
            {
                throw new StepException(L.T("Sulla chiavetta c'e' gia' altro (", "The stick is not empty (") + string.Join(", ", content.Take(5).Select(Path.GetFileName))
                    + L.T("): la guida vuole solo il file .bin. Svuotala tu (l'app non cancella nulla).", "): the guide wants only the .bin file on it. Empty it yourself (the app deletes nothing)."));
            }
            byte[] data = File.ReadAllBytes(binPath);
            string target = Path.Combine(d.RootDirectory.FullName, "UPD" + number + ".bin");
            using (var fs = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough))
            {
                fs.Write(data, 0, data.Length);
                fs.Flush(true);
            }
            byte[] back = File.ReadAllBytes(target);
            if (!back.SequenceEqual(data))
            {
                throw new StepException(L.T("Il file copiato sulla chiavetta non e' identico all'originale: ", "The file copied to the stick differs from the original: ") + target);
            }
            Log.Write(L.T("Chiavetta pronta: ", "Stick ready: ") + target + " (" + data.Length + " byte, sha256 " + Hash.Sha256(data) + L.T(", riletto identico)", ", read back identical)"));
            return target;
        }
    }
}
