using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NbtClassic.Core
{
    /// <summary>What nbt_knob (iDrive controller) wrote in its log since the start of the head unit.</summary>
    public enum KnobLink
    {
        /// <summary>No log, or not decided yet.</summary>
        Unknown,
        Up,

        /// <summary>DSYSMOSTServer 4.4 asked for and never attached: older NBT software that only has 4.3.</summary>
        NeedsFix,

        /// <summary>Not attached for another reason: the fix is not for this.</summary>
        OtherProblem,
    }

    /// <summary>
    /// iDrive controller dead in Android Auto / CarPlay on older NBT software (JayJay3071/nbt-android-auto #93, #203;
    /// valinet/nbt-aacp discussion 252): nbt_knob opens DSYSMOSTServer 4.4, those head units serve 4.3. nbt_knob reads the
    /// minor version from NBT_MOST_MINOR; one line in boot.sh of the slots sets it to 3.
    /// </summary>
    public static partial class AaInstaller
    {
        private const string KnobLine = "export NBT_MOST_MINOR=3 # iDrive controller fix for older NBT software";
        private const string KnobVariable = "NBT_MOST_MINOR";
        private const string BootScript = "boot.sh";

        /// <summary>The line of this app, or the same one added by NBT CarPlay (kdrcoding) or by hand.</summary>
        private static readonly Regex KnobFixLine = new Regex(@"^export NBT_MOST_MINOR=3[ \t]*(#.*)?$");

        private static bool HasKnobFix(string script)
        {
            return script.Split('\n').Any(l => KnobFixLine.IsMatch(l));
        }

        /// <summary>The script with the line right after "#!/bin/sh".</summary>
        private static string AddKnobFix(string script)
        {
            int first = script.IndexOf('\n');
            if (!script.StartsWith("#!", StringComparison.Ordinal) || first < 0)
            {
                throw new StepException(BootScript + L.T(" non ha la forma attesa: non lo tocco.", " does not have the expected form: not touched."));
            }
            return script.Substring(0, first + 1) + KnobLine + "\n" + script.Substring(first + 1);
        }

        private static string RemoveKnobFix(string script)
        {
            return string.Join("\n", script.Split('\n').Where(l => !KnobFixLine.IsMatch(l)));
        }

        private static string ReadBootScript(Nbt nbt, char slot)
        {
            byte[]? b = nbt.Cat(SlotDir(slot) + "/" + BootScript);
            return b == null ? "" : Encoding.Latin1.GetString(b);
        }

        private static bool AnyKnobFix(Nbt nbt)
        {
            return HasKnobFix(ReadBootScript(nbt, 'a')) || HasKnobFix(ReadBootScript(nbt, 'b'));
        }

        /// <summary>State of the controller link from the end of knob.log: the last version opened and the last state.</summary>
        public static KnobLink ParseKnobLog(string log)
        {
            string opened = "";
            string link = "";
            foreach (string raw in log.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Contains("[MOST] opening"))
                {
                    opened = line;
                    link = "";
                }
                Match m = Regex.Match(line, @"\blink=(\S+)|\[MOST\] link (?!not )(\S+)");
                if (m.Success)
                {
                    link = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                }
            }
            if (link == "up")
            {
                return KnobLink.Up;
            }
            if (link.Length == 0)
            {
                return KnobLink.Unknown;
            }
            return link == "detached" && opened.EndsWith("DSYSMOSTServer 4.4", StringComparison.Ordinal) ? KnobLink.NeedsFix : KnobLink.OtherProblem;
        }

        private static KnobLink ReadKnob(Nbt nbt)
        {
            // nbt_knob writes one line every 30 s: the opening line can be far up, so it is taken apart from the tail
            CmdResult r = nbt.Run("grep 'MOST. opening' '" + NativeDir + "/knob.log' 2>/dev/null | tail -1; tail -400 '" + NativeDir + "/knob.log' 2>/dev/null", 60, null, true);
            return ParseKnobLog(r.Text);
        }

        /// <summary>
        /// Adds the line to boot.sh of both slots, or takes it out. Added only when knob.log of this start shows exactly
        /// this problem. true = something was written: it applies after a restart.
        /// </summary>
        public static bool SetKnobFix(Nbt nbt, bool on)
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
            List<char> todo = scripts.Where(s => HasKnobFix(s.Value) != on).Select(s => s.Key).ToList();
            if (todo.Count == 0)
            {
                Log.Write(on ? L.T("La riparazione del controller c'e' gia'.", "The controller fix is already there.") : L.T("La riparazione del controller non c'e': niente da togliere.", "The controller fix is not there: nothing to remove."));
                return false;
            }
            if (on && !scripts.Values.Any(HasKnobFix))
            {
                KnobLink link = ReadKnob(nbt);
                if (link == KnobLink.Unknown)
                {
                    throw new StepException(L.T("Il log del controller non dice ancora niente: con la testata accesa collega il telefono, aspetta 1 minuto e riprova. Niente e' stato scritto.",
                        "The controller's log does not say anything yet: with the head unit on plug the phone in, wait 1 minute and try again. Nothing was written."));
                }
                if (link == KnobLink.Up)
                {
                    throw new StepException(L.T("Su questa testata il controller e' collegato: la riparazione non serve. Niente e' stato scritto.", "On this head unit the controller is connected: the fix is not needed. Nothing was written."));
                }
                if (link == KnobLink.OtherProblem)
                {
                    throw new StepException(L.T("Il log del controller mostra un problema diverso da quello che questa riparazione risolve. Niente e' stato scritto: salva i log in Diagnostica.",
                        "The controller's log shows another problem than the one this fix solves. Nothing was written: save the logs in Diagnostics."));
                }
                RequireSupport(nbt, "nbt_knob", KnobVariable);
            }
            foreach (char slot in todo)
            {
                WriteBootScript(nbt, slot, scripts[slot], on ? AddKnobFix(scripts[slot]) : RemoveKnobFix(scripts[slot]));
                Log.Write("  slot " + char.ToUpperInvariant(slot) + ": " + (on ? L.T("riga aggiunta", "line added") : L.T("riga tolta", "line removed")));
            }
            return true;
        }

        /// <summary>Written atomically and checked by the head unit's own shell (sh -n); on an error the old script goes back.</summary>
        private static void WriteBootScript(Nbt nbt, char slot, string old, string text)
        {
            string path = SlotDir(slot) + "/" + BootScript;
            string check = Rt + "/boot.check";
            nbt.Put(Encoding.Latin1.GetBytes(text), check, "600");
            bool ok = nbt.Test("sh -n '" + check + "'");
            nbt.Run("rm -f '" + check + "'", 30, null, true);
            if (!ok)
            {
                throw new StepException(BootScript + L.T(": la shell della testata non accetta il file modificato. Quello in uso non e' stato toccato.", ": the head unit's shell does not accept the changed file. The one in use was not touched."));
            }
            string mode = "755";
            CmdResult ls = nbt.Run("ls -l '" + path + "'", 30, null, true);
            Match m = Regex.Match(ls.Text, "^-([r-][w-][x-])([r-][w-][x-])([r-][w-][x-])", RegexOptions.Multiline);
            if (m.Success)
            {
                mode = string.Concat(Enumerable.Range(1, 3).Select(g => (m.Groups[g].Value[0] == 'r' ? 4 : 0) + (m.Groups[g].Value[1] == 'w' ? 2 : 0) + (m.Groups[g].Value[2] == 'x' ? 1 : 0)));
            }
            nbt.Put(Encoding.Latin1.GetBytes(text), path, mode);
            if (ReadBootScript(nbt, slot) != text)
            {
                nbt.Put(Encoding.Latin1.GetBytes(old), path, mode);
                throw new StepException(BootScript + L.T(" riletto diverso dall'atteso: rimesso quello di prima.", " read back differently: the previous one was put back."));
            }
        }

        /// <summary>
        /// An update brings its own boot.sh: when the fix is on the head unit the new one gets the line before it is written.
        /// A package that sets the version by itself, or whose nbt_knob does not know the variable, is left as it is.
        /// </summary>
        private static PayloadFile KeepKnobFix(PayloadFile f, AaPackage pkg)
        {
            if (!f.InSlot || f.Name != BootScript)
            {
                return f;
            }
            string text = Encoding.Latin1.GetString(f.Data);
            PayloadFile? knob = pkg.Files.FirstOrDefault(x => x.InSlot && x.Name == "nbt_knob");
            if (text.Contains(KnobVariable) || knob == null || knob.Data.AsSpan().IndexOf(Encoding.ASCII.GetBytes(KnobVariable)) < 0)
            {
                Log.Write(L.T("Riparazione del controller non riportata: questo pacchetto gestisce la cosa da se'.", "Controller fix not carried over: this package handles it by itself."));
                return f;
            }
            Log.Write(L.T("Riparazione del controller iDrive riportata nella versione nuova.", "iDrive controller fix carried over to the new version."));
            byte[] data = Encoding.Latin1.GetBytes(AddKnobFix(text));
            return new PayloadFile { Source = f.Source, Target = f.Target, Mode = f.Mode, Data = data, Sha256 = Hash.Sha256(data) };
        }
    }
}
