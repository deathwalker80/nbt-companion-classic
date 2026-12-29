using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NbtClassic.Core
{
    /// <summary>What the car answered when the package asked for its music source (F3 or F6), from knob.log of this start.</summary>
    public enum MusicSource
    {
        /// <summary>Never asked since the head unit started.</summary>
        Unknown,
        Accepted,

        /// <summary>ERROR 42: the car does not build the source, music stays silent while prompts are heard.</summary>
        Refused,
    }

    /// <summary>
    /// No music on cars that refuse both F3 and F6 with ERROR 42 (JayJay3071/nbt-android-auto #203). Workaround found there by
    /// Djanlu90 on an F31 2013: the music plays over the phone's Bluetooth while CarPlay runs over USB. Two variables of
    /// nbt_knob in boot.sh of the slots: NBT_BT_AUDIO=0 (the phone's Bluetooth audio is not switched off) and NBT_PLAY_AUX=0
    /// (no change to the refused source when the phone starts playing).
    /// </summary>
    public static partial class AaInstaller
    {
        private const string MaintainBluetooth = Rt + "/maintain-bt-on";
        private static readonly string[] MusicVariables = { "NBT_BT_AUDIO", "NBT_PLAY_AUX" };

        private static bool IsMusicLine(string line, string variable)
        {
            return Regex.IsMatch(line, "^export " + variable + @"=0[ \t]*(#.*)?$");
        }

        private static bool HasBtMusic(string script)
        {
            string[] lines = script.Split('\n');
            return MusicVariables.All(v => lines.Any(l => IsMusicLine(l, v)));
        }

        private static string RemoveBtMusic(string script)
        {
            return string.Join("\n", script.Split('\n').Where(l => !MusicVariables.Any(v => IsMusicLine(l, v))));
        }

        /// <summary>The script with the two lines right after "#!/bin/sh".</summary>
        private static string AddBtMusic(string script)
        {
            script = RemoveBtMusic(script);
            int first = script.IndexOf('\n');
            if (!script.StartsWith("#!", StringComparison.Ordinal) || first < 0)
            {
                throw new StepException(BootScript + L.T(" non ha la forma attesa: non lo tocco.", " does not have the expected form: not touched."));
            }
            return script.Substring(0, first + 1) + string.Concat(MusicVariables.Select(v => "export " + v + "=0 # music over Bluetooth\n")) + script.Substring(first + 1);
        }

        /// <summary>
        /// The last answers to the package's own source requests. The handle ties an answer to its request: prompts and
        /// iDrive use the same log lines with other handles. One accepted request is enough: that car plays the source.
        /// </summary>
        public static (MusicSource State, string Source) ParseMusicLog(string log)
        {
            var asked = new Dictionary<string, string>();
            MusicSource state = MusicSource.Unknown;
            string source = "";
            foreach (string line in log.Split('\n'))
            {
                Match q = Regex.Match(line, @"\[Source\] switch to (F3|F6) requested \(handle ([0-9A-F]{4})\): sent", RegexOptions.IgnoreCase);
                if (q.Success)
                {
                    asked[q.Groups[2].Value.ToUpperInvariant()] = q.Groups[1].Value.ToUpperInvariant();
                    continue;
                }
                Match a = Regex.Match(line, @"\[Source\] build handle ([0-9A-F]{4}): (done|ERROR 42)\b", RegexOptions.IgnoreCase);
                if (!a.Success || !asked.TryGetValue(a.Groups[1].Value.ToUpperInvariant(), out string? src))
                {
                    continue;
                }
                if (a.Groups[2].Value.Equals("done", StringComparison.OrdinalIgnoreCase))
                {
                    state = MusicSource.Accepted;
                    source = src;
                }
                else if (state != MusicSource.Accepted)
                {
                    state = MusicSource.Refused;
                    source = src;
                }
            }
            return (state, source);
        }

        private static (MusicSource State, string Source) ReadMusicSource(Nbt nbt)
        {
            CmdResult r = nbt.Run("grep 'Source. [sb][wu]i' '" + NativeDir + "/knob.log' 2>/dev/null | tail -400", 60, null, true);
            return ParseMusicLog(r.Text);
        }

        /// <summary>
        /// Adds the two lines to boot.sh of both slots, or takes them out. Added only when knob.log of this start shows F6
        /// refused (F3 is the default: F6 comes first; withoutF3, software of 2012: a refused F3 is enough) and the telephone
        /// stays on Bluetooth. true = something was written.
        /// </summary>
        public static bool SetBtMusic(Nbt nbt, bool on, bool withoutF3 = false)
        {
            RequireNoPending(nbt);
            var scripts = new Dictionary<char, string>();
            foreach (char slot in new[] { 'a', 'b' })
            {
                string text = ReadBootScript(nbt, slot);
                if (text.StartsWith("#!", StringComparison.Ordinal))
                {
                    scripts[slot] = text;
                }
            }
            if (scripts.Count == 0)
            {
                throw new StepException(L.T("Serve il pacchetto 2026.12.14 o successivo (due slot). Niente e' stato scritto.", "The package 2026.12.14 or later (two slots) is needed. Nothing was written."));
            }
            List<char> todo = scripts.Where(s => on ? !HasBtMusic(s.Value) : RemoveBtMusic(s.Value) != s.Value).Select(s => s.Key).ToList();
            if (todo.Count == 0)
            {
                Log.Write(on ? L.T("La musica via Bluetooth e' gia' impostata.", "Music over Bluetooth is already set.") : L.T("La musica via Bluetooth non e' impostata: niente da togliere.", "Music over Bluetooth is not set: nothing to remove."));
                return false;
            }
            if (on && !scripts.Values.Any(HasBtMusic))
            {
                (MusicSource state, string source) = ReadMusicSource(nbt);
                if (state == MusicSource.Unknown)
                {
                    throw new StepException(L.T("Il log non dice ancora se l'auto accetta la sorgente della musica: collega il telefono, fai partire la musica in CarPlay / Android Auto e riprova. Niente e' stato scritto.",
                        "The log does not say yet whether the car takes the music source: plug the phone in, start music in CarPlay / Android Auto and try again. Nothing was written."));
                }
                if (state == MusicSource.Accepted)
                {
                    throw new StepException(L.T("Quest'auto accetta la sorgente " + source + ": questo rimedio non serve. Niente e' stato scritto.", "This car takes source " + source + ": this workaround is not needed. Nothing was written."));
                }
                if (source != "F6" && !withoutF3)
                {
                    throw new StepException(L.T("L'auto rifiuta F3: prova prima \"Audio F6 / F3\", riavvia e fai partire la musica. Se rifiuta anche F6, torna qui. Niente e' stato scritto.",
                        "The car refuses F3: first try \"Audio F6 / F3\", restart and start music. If it refuses F6 as well, come back here. Nothing was written."));
                }
                if (!nbt.Test("test -e '" + MaintainBluetooth + "'"))
                {
                    throw new StepException(L.T("Prima, in iDrive: OPTION, Settings, Advanced, spunta \"Always keep telephone connected via Bluetooth\" e riavvia la testata. Niente e' stato scritto.",
                        "First, in iDrive: OPTION, Settings, Advanced, tick \"Always keep telephone connected via Bluetooth\" and restart the head unit. Nothing was written."));
                }
                foreach (string v in MusicVariables)
                {
                    RequireSupport(nbt, "nbt_knob", v);
                }
            }
            foreach (char slot in todo)
            {
                WriteBootScript(nbt, slot, scripts[slot], on ? AddBtMusic(scripts[slot]) : RemoveBtMusic(scripts[slot]));
                Log.Write("  slot " + char.ToUpperInvariant(slot) + ": " + (on ? L.T("righe aggiunte", "lines added") : L.T("righe tolte", "lines removed")));
            }
            return true;
        }

        private static bool AnyBtMusic(Nbt nbt)
        {
            return HasBtMusic(ReadBootScript(nbt, 'a')) || HasBtMusic(ReadBootScript(nbt, 'b'));
        }

        /// <summary>An update brings its own boot.sh: the two lines go into the new one, when its nbt_knob knows them.</summary>
        private static PayloadFile KeepBtMusic(PayloadFile f, AaPackage pkg)
        {
            if (!f.InSlot || f.Name != BootScript)
            {
                return f;
            }
            string text = Encoding.Latin1.GetString(f.Data);
            PayloadFile? knob = pkg.Files.FirstOrDefault(x => x.InSlot && x.Name == "nbt_knob");
            if (knob == null || MusicVariables.Any(v => text.Contains(v) || knob.Data.AsSpan().IndexOf(Encoding.ASCII.GetBytes(v)) < 0))
            {
                Log.Write(L.T("Musica via Bluetooth non riportata: questo pacchetto gestisce la cosa da se'.", "Music over Bluetooth not carried over: this package handles it by itself."));
                return f;
            }
            Log.Write(L.T("Musica via Bluetooth riportata nella versione nuova.", "Music over Bluetooth carried over to the new version."));
            byte[] data = Encoding.Latin1.GetBytes(AddBtMusic(text));
            return new PayloadFile { Source = f.Source, Target = f.Target, Mode = f.Mode, Data = data, Sha256 = Hash.Sha256(data) };
        }
    }
}
