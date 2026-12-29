using System;
using System.Text.RegularExpressions;

namespace NbtClassic.Core
{
    /// <summary>What the connected head unit is. Read only.</summary>
    public sealed class UnitInfo
    {
        public string System { get; set; } = "";
        public string Machine { get; set; } = "";
        public bool IsQnx { get; set; }
        /// <summary>hu-omap in /net: an NBT EVO (two systems), not an original NBT.</summary>
        public bool IsEvo { get; set; }
        public string NbtVersion { get; set; } = "";
        public string HmiVersion { get; set; } = "";
        public string Clock { get; set; } = "";
        public bool ClockWrong { get; set; }
        /// <summary>Full text of the read, for the diagnostic zip (versions.txt).</summary>
        public string Raw { get; set; } = "";

        /// <summary>
        /// Year of the software: the two digits after the letter (NBT_A12201I 2012, NBT_B13185A 2013, NBT_K15072A 2015).
        /// 0 = version not read.
        /// </summary>
        public int SoftwareYear
        {
            get
            {
                Match m = Regex.Match(NbtVersion, "^NBT_[A-Z]([0-9]{2})[0-9]{3}");
                return m.Success ? 2000 + int.Parse(m.Groups[1].Value) : 0;
            }
        }

        /// <summary>
        /// Software of 2012-2013: several owners report a dead iDrive controller and silent music
        /// (JayJay3071/nbt-android-auto #203, #205, #265, #269; valinet/nbt-aacp discussion 252).
        /// </summary>
        public bool EarlySoftware => SoftwareYear == 2012 || SoftwareYear == 2013;

        /// <summary>Software of 2012 has no source F3 at all: no version of the package can play music there (valinet/nbt-aacp #348).</summary>
        public bool WithoutF3 => SoftwareYear == 2012;

        public string Family
        {
            get
            {
                if (!IsQnx)
                {
                    return L.T("non QNX (", "not QNX (") + System + ")";
                }
                return IsEvo ? "NBT EVO" : L.T("NBT originale", "original NBT");
            }
        }

        public string Summary()
        {
            return Family + (NbtVersion.Length > 0 ? " " + NbtVersion : "");
        }

        /// <summary>
        /// Same reads as versions() of nbt_aa_installer.py 2026.11.28 (NBT version from the system log, HMI version,
        /// clock: a year before 2020 makes Android Auto's TLS fail), plus uname and the hu-omap test.
        /// </summary>
        public static UnitInfo Read(Nbt nbt)
        {
            var u = new UnitInfo();
            CmdResult un = nbt.Run("uname -s; uname -m", 30);
            string[] w = un.Text.Split(new[] { '\n', '\r', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            u.System = w.Length > 0 ? w[0] : "?";
            u.Machine = w.Length > 1 ? w[1] : "?";
            u.IsQnx = u.System == "QNX";
            u.IsEvo = nbt.Test("test -d /net/hu-omap");
            CmdResult v = nbt.Run("echo \"@date `date`\"; echo \"@year `date +%Y`\"; echo '--- sloginfo: Application Version'; "
                + "sloginfo 2>/dev/null | grep 'Application Version' | sed 3q; "
                + "echo '--- /opt/hmi/data/ro/version.txt'; cat '/opt/hmi/data/ro/version.txt' 2>&1; "
                + "echo '--- ls /opt/hmi'; ls '/opt/hmi' 2>&1; echo '--- uname -a'; uname -a", 60);
            string text = v.Text.Replace("\r\n", "\n");
            u.Raw = text;
            Match found = Regex.Match(text, @"Application Version:\s*(\S+)");
            Match hmi = Regex.Match(text, @"version\.txt\n(.*?)\n--- ls", RegexOptions.Singleline);
            Match date = Regex.Match(text, @"^@date (.*)$", RegexOptions.Multiline);
            Match year = Regex.Match(text, @"^@year (\d{4})", RegexOptions.Multiline);
            u.NbtVersion = found.Success ? found.Groups[1].Value : "";
            if (hmi.Success)
            {
                string h = string.Join(" ", hmi.Groups[1].Value.Split(new[] { ' ', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
                u.HmiVersion = h.Length > 160 ? h.Substring(0, 160) : h;
            }
            u.Clock = date.Success ? date.Groups[1].Value.Trim() : "";
            u.ClockWrong = year.Success && int.Parse(year.Groups[1].Value) < 2020;
            Log.Write("NBT version: " + (u.NbtVersion.Length > 0 ? u.NbtVersion
                : L.T("sconosciuta (non e' piu' nel log di sistema; dopo un riavvio della testata c'e' di nuovo)",
                    "unknown (no longer in the system log; it is there again after a restart of the head unit)")));
            Log.Write("HMI version: " + (u.HmiVersion.Length > 0 ? u.HmiVersion : "?"));
            Log.Write("NBT clock:   " + (u.Clock.Length > 0 ? u.Clock : "?"));
            if (u.ClockWrong)
            {
                Log.Write(L.T("ATTENZIONE: l'orologio della testata e' a ", "WARNING: the clock of the head unit is at ") + u.Clock
                    + L.T(". Con la data sbagliata Android Auto interrompe il collegamento col telefono. Imposta data e ora in iDrive.",
                        ". With a wrong date Android Auto drops the connection to the phone. Set the date and time in iDrive."));
            }
            return u;
        }
    }
}
