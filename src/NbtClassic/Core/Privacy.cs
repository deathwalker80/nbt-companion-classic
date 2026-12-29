using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NbtClassic.Core
{
    /// <summary>
    /// Takes personal data out of the copy of the diagnostic files meant for a public report. The complete zip and the files
    /// on the head unit stay as they are. It knows the shapes these values have in the logs of the package, of the system and
    /// of this app; a value found once (VIN, phone, Wi-Fi name) is then removed everywhere, in every file.
    /// </summary>
    public sealed class Privacy
    {
        private sealed class Rule
        {
            public string What { get; }
            public Regex Pattern { get; }
            /// <summary>The value in group "v" is also searched in the other files.</summary>
            public bool Everywhere { get; }

            public Rule(string what, string pattern, bool everywhere = false)
            {
                What = what;
                Pattern = new Regex(pattern, RegexOptions.CultureInvariant);
                Everywhere = everywhere;
            }
        }

        private const string Removed = "<removed>";
        private const string Vin = "VIN";

        /// <summary>Group "v" is what goes away; the rest of the match stays, so that the line can still be read.</summary>
        private static readonly Rule[] Rules =
        {
            new Rule(Vin, @"(?<![A-Za-z0-9])(?<v>(?=[A-Z]*[0-9])(?=[0-9]*[A-Z])[A-HJ-NPR-Z0-9]{17})(?![A-Za-z0-9])"),
            // the maker's half of the address stays: it tells which Wi-Fi stick or phone it is
            new Rule("device address", @"(?<![0-9A-Fa-f:-])(?:[0-9A-Fa-f]{2}[:-]){3}(?<v>[0-9A-Fa-f]{2}[:-][0-9A-Fa-f]{2}[:-][0-9A-Fa-f]{2})(?![0-9A-Fa-f:-])"),
            new Rule("device address", @"(?i)(?<![0-9a-f:])fe80:(?<v>[0-9a-f:]*[0-9a-f](?:%[0-9a-z]+)?)"),
            new Rule("street name", @"\[NAV\][^\r\n]*? road='(?<v>[^\r\n]+)'"),
            new Rule("street name", @"\[cluster\] big arrow: [^\r\n]*?, next: type -?[0-9]+ '(?<v>[^\r\n]+)'"),
            new Rule("Wi-Fi name", @"(?:\bssid=|\baccess point |\bwifi: |\bWi-Fi |\bmdns: |\bre-announced )""(?<v>[^""\r\n]+)""", true),
            new Rule("Wi-Fi name", @"(?<![A-Za-z0-9])BMW (?<v>(?=[A-Z]{0,4}[0-9])[A-HJ-NPR-Z0-9]{5})(?![A-Za-z0-9])"),
            new Rule("password", @"(?i)(?<![a-z])(?:passphrase|password|psk)""?[ \t]*[:=][ \t]*""?(?<v>[^\s"",}]+)"),
            new Rule("phone name", @"(?<![A-Za-z])name: ""(?<v>[^\r\n]*?)""(?=, [A-Za-z]+: |[ \t]*[}\r\n]|$)", true),
            new Rule("phone name", @"(?<![A-Za-z])iPhone ""(?<v>[^\r\n]*)""(?= \()", true),
            new Rule("telephone list", @"\[Cluster\] [a-z ]+\([^)\r\n]*\), list [0-9A-Fa-f]{2}: (?<v>[^\r\n]*?)(?=; focus [0-9]|[\r\n]|$)"),
            new Rule("telephone number", @"\[Cluster\] to the iPhone: dial (?<v>[^\r\n]+)"),
            new Rule("telephone number", @"\[Cluster\] push on ""dial (?<v>[^""\r\n]+)"""),
            new Rule("telephone number", @"(?i)(?<![a-z])tel:(?<v>[+0-9(][0-9 ().%-]{3,})"),
            new Rule("telephone number", @"(?<![0-9A-Za-z])(?<v>\+[0-9]{9,15})(?![0-9])"),
            new Rule("pairing identifier", @"\bHostID (?<v>[^\s)]+)"),
            new Rule("pairing identifier", @"airplay: (?:new )?identity (?<v>[^\s,]+(?:, key [0-9A-Fa-f]+\.*)?)"),
            new Rule("pairing identifier", @"(?:pair-setup M5|pair-verify(?: done)?): iPhone (?<v>[^\s,]+)"),
            new Rule("serial number", @"(?i)(?<![a-z])(?:serial(?:[ _]?number)?|udid|imei)""?[ \t]*[:=][ \t]*""?(?<v>[^\s"",}]+)"),
            new Rule("position", @"(?i)(?<![a-z])(?:lat(?:itude)?|lon(?:gitude)?|lng)""?[ \t]*[:=][ \t]*""?(?<v>-?[0-9]{1,3}\.[0-9]{3,})"),
            new Rule("position", @"\$G[A-Z](?:GGA|RMC|GLL),(?<v>[^\r\n]+)"),
            new Rule("Windows user", @"(?i)\b[A-Z]:\\Users\\(?<v>[^\\/:*?""<>|\r\n]+)"),
        };

        /// <summary>Names that say nothing about the owner, or would take ordinary words out of the logs.</summary>
        private static readonly HashSet<string> CommonNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "iphone", "android", "android auto", "carplay", "phone", "unknown", "none", "null", "bluetooth", "wireless", "default", "removed", Removed,
        };

        private readonly Dictionary<string, string> _known = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>File in the zip, then what was removed and in how many places.</summary>
        public SortedDictionary<string, SortedDictionary<string, int>> Report { get; } = new SortedDictionary<string, SortedDictionary<string, int>>(StringComparer.Ordinal);

        public int Places
        {
            get { return Report.Values.Sum(c => c.Values.Sum()); }
        }

        /// <summary>The cleaned files, in the same order, with privacy.txt at the end.</summary>
        public List<(string Name, byte[] Data)> Clean(IReadOnlyList<(string Name, byte[] Data)> files)
        {
            // Latin-1: one byte is one character, so nothing but the values changes
            List<(string Name, string Text)> texts = files.Select(f => (f.Name, Encoding.Latin1.GetString(f.Data))).ToList();
            foreach ((string _, string text) in texts)
            {
                Learn(text);
            }
            var result = texts.Select(t => (t.Name, Encoding.Latin1.GetBytes(CleanText(t.Name, t.Text)))).ToList();
            result.Add(("privacy.txt", Encoding.UTF8.GetBytes(ReportText())));
            return result;
        }

        private void Learn(string text)
        {
            foreach (Rule r in Rules)
            {
                if (r.What != Vin && !r.Everywhere)
                {
                    continue;
                }
                foreach (Match m in r.Pattern.Matches(text))
                {
                    string v = m.Groups["v"].Value.Trim();
                    if (r.What == Vin)
                    {
                        // the end of the VIN alone is what the car shows and uses in names
                        _known[v.Substring(10)] = Vin;
                    }
                    else if (v.Length >= 4 && !CommonNames.Contains(v))
                    {
                        _known[v] = r.What;
                    }
                }
            }
        }

        private string CleanText(string file, string text)
        {
            foreach (Rule r in Rules)
            {
                text = r.Pattern.Replace(text, m =>
                {
                    Group v = m.Groups["v"];
                    if (v.Length == 0 || v.Value == Removed)
                    {
                        return m.Value;
                    }
                    Count(file, r.What);
                    int at = v.Index - m.Index;
                    return m.Value.Substring(0, at) + Removed + m.Value.Substring(at + v.Length);
                });
            }
            foreach (KeyValuePair<string, string> k in _known.OrderByDescending(k => k.Key.Length))
            {
                text = Regex.Replace(text, "(?<![A-Za-z0-9])" + Regex.Escape(k.Key) + "(?![A-Za-z0-9])", m =>
                {
                    Count(file, k.Value);
                    return Removed;
                });
            }
            return text;
        }

        private void Count(string file, string what)
        {
            if (!Report.TryGetValue(file, out SortedDictionary<string, int>? counts))
            {
                counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
                Report[file] = counts;
            }
            counts[what] = counts.TryGetValue(what, out int n) ? n + 1 : 1;
        }

        private string ReportText()
        {
            var sb = new StringBuilder();
            sb.Append("Personal data removed from the files of this zip (the complete zip and the head unit keep them).\n");
            sb.Append("Only known kinds are found, and nothing inside hex dumps: look through the files before posting them.\n\n");
            foreach (KeyValuePair<string, SortedDictionary<string, int>> f in Report)
            {
                sb.Append(f.Key).Append(": ").Append(string.Join(", ", f.Value.Select(c => c.Key + " x" + c.Value))).Append('\n');
            }
            if (Report.Count == 0)
            {
                sb.Append("nothing found\n");
            }
            return sb.ToString();
        }
    }
}
