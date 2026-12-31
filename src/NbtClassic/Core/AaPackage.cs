using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NbtClassic.Core
{
    public sealed class PayloadFile
    {
        public string Source { get; set; } = "";
        public string Target { get; set; } = "";
        public string Mode { get; set; } = "";
        public byte[] Data { get; set; } = Array.Empty<byte>();
        public string Sha256 { get; set; } = "";

        public string Name
        {
            get { return Target.Substring(Target.LastIndexOf('/') + 1); }
        }

        /// <summary>Belongs to a slot (target "{slot}/name" in the manifest).</summary>
        public bool InSlot
        {
            get { return Target.StartsWith(AaPackage.SlotPrefix, StringComparison.Ordinal); }
        }

        /// <summary>File of valinet's SRM option (/var/opt/sys): checked, never installed by this app.</summary>
        public bool IsSrm
        {
            get { return Target.StartsWith(AaPackage.SrmDir + "/", StringComparison.Ordinal); }
        }

        /// <summary>Where the file waits for the restart (staged_entries() of valinet's installer).</summary>
        public string StagedPath
        {
            get
            {
                return AaPackage.UpdateDir + (InSlot ? "/slot/" + Name
                    : Target.StartsWith(AaPackage.PluginDir + "/", StringComparison.Ordinal) ? "/plugin/" + Name
                    : "/rt/" + Target.Substring(AaPackage.RtDir.Length + 1));
            }
        }

        /// <summary>Where the file goes when the package is installed into slot 'a' or 'b'.</summary>
        public string PathIn(char slot)
        {
            return InSlot ? AaPackage.RtDir + "/slot-" + slot + "/" + Name : Target;
        }
    }

    /// <summary>
    /// Android Auto / CarPlay package of valinet/nbt-aacp or JayJay3071/nbt-android-auto, taken from the Python zip of a
    /// release (NBT-AndroidAuto-Installer-&lt;version&gt;-python.zip, NBT-AndroidAuto-Python-&lt;version&gt;.zip): payload/manifest.json lists every file with target, mode and SHA-256.
    /// Nothing of the package is in this program: it is downloaded from GitHub onto the PC and checked before use.
    /// </summary>
    public sealed class AaPackage
    {
        public const string JayJay = "JayJay3071/nbt-android-auto";

        /// <summary>The project both packages come from; since 2026.12.24 with wireless, a boot service and two slots.</summary>
        public const string Valinet = "valinet/nbt-aacp";
        public static readonly string[] Repos = { Valinet, JayJay };
        public const string RtDir = "/var/opt/hmi/data/rw/NbtAndroidAutoRT";
        public const string PluginDir = "/var/opt/hmi/data/rw/Plugins/NbtAndroidAuto";
        public const string UpdateDir = "/var/opt/hmi/data/rw/NbtAndroidAutoUpdate";
        public const string SrmDir = "/var/opt/sys";
        public const string LoaderName = "libNbtAndroidAuto.so";
        public const string SumsAsset = "SHA256SUMS.txt";
        public const string SlotPrefix = "{slot}/";

        /// <summary>
        /// Oldest version offered and installed. Up to 2026.11.28 a crash at the start could leave the head unit in a restart
        /// loop, with nothing to fall back on (nbt-android-auto #59: unit replaced; cause not established).
        /// </summary>
        public const string OldestVersion = "2026.12.08";

        /// <summary>First release of valinet whose install steps this app reproduces.</summary>
        public const string OldestValinet = "2026.12.24";

        /// <summary>
        /// 2026.12.30.210: in an X3 F25 the video decoder crashed for lack of video memory and the head unit restarted; fixed in
        /// 2026.12.31.215 (valinet/nbt-aacp discussion 537).
        /// </summary>
        public static bool RestartRisk(string version)
        {
            return version.StartsWith("2026.12.30.210", StringComparison.Ordinal);
        }

        public static bool TooOld(string version)
        {
            return CompareVersions(version.TrimStart('v'), OldestVersion) < 0;
        }

        /// <summary>Shown in the list and installed by this app.</summary>
        public static bool Offered(GhRelease r)
        {
            return ZipAsset(r) != null && CompareVersions(r.Tag.TrimStart('v'), r.Repo == Valinet ? OldestValinet : OldestVersion) >= 0;
        }

        /// <summary>
        /// SHA-256 of the nbt_aa_installer.py versions whose procedure this app reproduces (read on 30/11, 22/12, 26/12,
        /// 29/12, 30/12 and 31/12/2026; the app does the steps that belong to the layout of the package: one folder, or two slots).
        /// A release with another installer is used only after the user approves it.
        /// </summary>
        public static readonly Dictionary<string, string> KnownInstallers = new Dictionary<string, string>
        {
            { "3ddd2abb2ede04bd76358af1518709c021065947c5b6cf2718edcf70775e8d8c", "valinet 2026.12.31.215" },
            { "abaafc83474061b3d4961a6f9db653f9337bfd4096c91be3da3956b202862b62", "valinet 2026.12.30.210" },
            { "6a4ffc06e2bcc7bd07b92d5991f2d342aaef4ecdc331c8683c3091e8a739290e", "valinet 2026.12.29.203 / 204" },
            { "cf5ee36a60fea472a02c20e0021b1a44917656a1086d25071b71a092aa6a95f2", "valinet 2026.12.28.182 to 2026.12.29.199" },
            { "ad636e1e6138929166e405f1b65bcbb466e305fc857e5e49aa8c8ebdc1938b30", "valinet 2026.12.26.166 to 2026.12.27.174" },
            { "f28e2a7b0139d91b394b2244e883fe6b3de4e8faaee20c4c53bbfb557f237aaa", "valinet 2026.12.25.161" },
            { "8d1020d87c0015088f9a9f78fde48818978f51f4f13e890d345b9d81e2e569b6", "valinet 2026.12.25.154" },
            { "9d9fa7dd40f3136033ea20a3b418ed54217e833fa5d283bd8e0c8e1620500ec0", "valinet 2026.12.24.150" },
            { "c0412b03c90a947ee4901dcd98f36be2b50d20429d2da4b19c146ef1505577b9", "2026.12.14" },
            { "309855c0210c939368c8bb283fbfd4a857237806246b0464763fe4487e0a1166", "2026.12.08" },
            { "9f7c44c3eaa2514f8a0ed6b734015736ec26534c2c273f4c073eb752d4302aa6", "2026.11.28" },
            { "7e3de29a1852d592f0561b6c6529a9892be7e7500abd8dc2e1d53d43704ed018", "2026.11.24.2 / 2026.11.26" },
            { "81f94a4082a3fa1772789e067bbff321766dbed281621b2caf08e01c041f09f5", "2026.11.24" },
            { "36fd2365588030c8a80466e6c21b95de1b3972ac4b81570ffdd095613442b9ec", "2026.11.10.2" },
        };

        private static readonly Regex ZipName = new Regex(@"^NBT-AndroidAuto-(Python-[0-9][0-9A-Za-z.\-]*|Installer-[0-9][0-9A-Za-z.\-]*-python)\.zip$");
        private static readonly string[] AllowedModes = { "600", "644", "700", "755" };

        public string Version { get; private set; } = "";
        public string ReleaseName { get; private set; } = "";
        public List<PayloadFile> Files { get; } = new List<PayloadFile>();
        public string InstallerSha256 { get; private set; } = "";
        public string Permission { get; private set; } = "";

        /// <summary>Layout "slots" (2026.12.14 and later): two complete versions, slot-a and slot-b.</summary>
        public bool Slots { get; private set; }

        /// <summary>The loader of the package applies the install at the next start (valinet, 2026.12.24 and later).</summary>
        public bool Staged { get; private set; }

        public static bool NamesUpdateDir(byte[] loader)
        {
            return loader.AsSpan().IndexOf(Encoding.ASCII.GetBytes(UpdateDir)) >= 0;
        }

        /// <summary>
        /// nbt_decoder sets the car's own video stream to 30 when the phone is asked for 30 fps, and at 30 that stream stops for
        /// good: black screen (valinet/nbt-aacp discussion 418). Fixed in 2026.12.28.182, where the option "--fps" is gone.
        /// </summary>
        public static bool StopsAt30Fps(byte[] decoder)
        {
            return decoder.AsSpan().IndexOf(Encoding.ASCII.GetBytes("--fps")) >= 0;
        }

        /// <summary>
        /// valinet's version with music on source F3 also with software of 2013 (since 2026.12.27.174, valinet/nbt-aacp #348).
        /// Its versions end in the build and its commit ("174-f564d09d"); JayJay3071's do not.
        /// </summary>
        public static bool MusicFixed2013(string version)
        {
            return Regex.IsMatch(version, @"^\d{4}\.\d+\.\d+\.\d+-[0-9a-f]{7,}") && CompareVersions(version, "2026.12.27.174") >= 0;
        }

        public bool InstallerKnown
        {
            get { return KnownInstallers.ContainsKey(InstallerSha256); }
        }

        public bool Has(string name)
        {
            return Files.Any(f => f.Target.EndsWith("/" + name, StringComparison.Ordinal));
        }

        public static GhAsset? ZipAsset(GhRelease r)
        {
            return r.Assets.FirstOrDefault(a => ZipName.IsMatch(a.Name));
        }

        /// <summary>Downloads the zip of the release, checks it (GitHub SHA-256, SHA256SUMS.txt, every file of the manifest).</summary>
        public static AaPackage Download(GhRelease rel)
        {
            GhAsset asset = ZipAsset(rel) ?? throw new StepException(L.T("La release ", "Release ") + rel.Name
                + L.T(" non ha lo zip del pacchetto.", " has no package zip."));
            byte[] zip = GitHub.DownloadAsset(rel, asset, false);
            GhAsset? sums = rel.Asset(SumsAsset);
            if (sums != null)
            {
                string text = Encoding.UTF8.GetString(GitHub.DownloadAsset(rel, sums, true));
                string sha = Hash.Sha256(zip);
                bool listed = text.Split('\n').Any(l =>
                {
                    string[] p = l.Trim().Split(new[] { ' ', '\t', '*' }, StringSplitOptions.RemoveEmptyEntries);
                    return p.Length == 2 && p[1] == asset.Name && p[0].Equals(sha, StringComparison.OrdinalIgnoreCase);
                });
                if (!listed)
                {
                    throw new StepException(asset.Name + L.T(": lo SHA-256 non corrisponde a SHA256SUMS.txt della release.", ": the SHA-256 does not match SHA256SUMS.txt of the release."));
                }
                Log.Write(asset.Name + L.T(": SHA-256 presente in SHA256SUMS.txt", ": SHA-256 listed in SHA256SUMS.txt"));
            }
            else
            {
                Log.Write(L.T("La release non ha SHA256SUMS.txt: controllato solo lo SHA-256 di GitHub", "The release has no SHA256SUMS.txt: only GitHub's SHA-256 checked"));
            }
            AaPackage p = FromZip(zip);
            p.ReleaseName = rel.Name;
            return p;
        }

        public static AaPackage FromZip(byte[] zipBytes)
        {
            using var ms = new MemoryStream(zipBytes);
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
            ZipArchiveEntry man = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith("payload/manifest.json", StringComparison.Ordinal))
                ?? throw new StepException(L.T("Nello zip manca payload/manifest.json.", "payload/manifest.json is missing in the zip."));
            string payloadRoot = man.FullName.Substring(0, man.FullName.Length - "manifest.json".Length);
            string top = payloadRoot.Substring(0, payloadRoot.Length - "payload/".Length);
            var p = new AaPackage();
            ZipArchiveEntry? inst = zip.GetEntry(top + "nbt_aa_installer.py");
            if (inst == null)
            {
                throw new StepException(L.T("Nello zip manca nbt_aa_installer.py.", "nbt_aa_installer.py is missing in the zip."));
            }
            p.InstallerSha256 = Hash.Sha256(Read(inst));
            using JsonDocument doc = JsonDocument.Parse(Read(man));
            JsonElement root = doc.RootElement;
            p.Version = root.TryGetProperty("version", out JsonElement v) ? v.GetString() ?? "" : "";
            if (!Regex.IsMatch(p.Version, @"^[0-9][0-9A-Za-z.+\-]{0,50}$"))
            {
                throw new StepException(L.T("Versione del pacchetto non valida: ", "Invalid package version: ") + p.Version);
            }
            string layout = root.TryGetProperty("layout", out JsonElement lay) ? lay.GetString() ?? "" : "";
            if (layout.Length > 0 && layout != "slots")
            {
                throw new StepException(L.T("Struttura del pacchetto sconosciuta: ", "Unknown package layout: ") + layout);
            }
            p.Slots = layout == "slots";
            foreach (JsonElement e in root.GetProperty("files").EnumerateArray())
            {
                var f = new PayloadFile
                {
                    Source = e.GetProperty("source").GetString() ?? "",
                    Target = e.GetProperty("target").GetString() ?? "",
                    Mode = e.GetProperty("mode").GetString() ?? "",
                    Sha256 = (e.GetProperty("sha256").GetString() ?? "").ToLowerInvariant(),
                };
                CheckTarget(f.Target, p.Slots);
                if (!AllowedModes.Contains(f.Mode))
                {
                    throw new StepException(L.T("Permessi non ammessi nel manifest: ", "Mode not allowed in the manifest: ") + f.Mode + " " + f.Target);
                }
                if (f.Source.Contains("..") || f.Source.StartsWith("/", StringComparison.Ordinal))
                {
                    throw new StepException(L.T("Sorgente non ammessa nel manifest: ", "Source not allowed in the manifest: ") + f.Source);
                }
                ZipArchiveEntry data = zip.GetEntry(payloadRoot + f.Source)
                    ?? throw new StepException(L.T("Nello zip manca ", "Missing in the zip: ") + "payload/" + f.Source);
                f.Data = Read(data);
                if (Hash.Sha256(f.Data) != f.Sha256)
                {
                    throw new StepException(L.T("Pacchetto danneggiato (SHA-256 diverso dal manifest): ", "Package damaged (SHA-256 differs from the manifest): ") + f.Source);
                }
                if (e.TryGetProperty("size", out JsonElement sz) && sz.TryGetInt64(out long size) && size != f.Data.Length)
                {
                    throw new StepException(L.T("Dimensione diversa dal manifest: ", "Size differs from the manifest: ") + f.Source);
                }
                p.Files.Add(f);
            }
            if (p.Files.Count == 0)
            {
                throw new StepException(L.T("Il manifest non elenca file.", "The manifest lists no files."));
            }
            if (p.Files.Select(f => f.Target).Distinct().Count() != p.Files.Count)
            {
                throw new StepException(L.T("Il manifest elenca due volte lo stesso file.", "The manifest lists the same file twice."));
            }
            if (p.Slots)
            {
                CheckSlotPackage(p);
                p.Staged = NamesUpdateDir(p.Files.First(f => f.Target == PluginDir + "/" + LoaderName).Data);
            }
            if (!p.Staged && p.Files.Any(f => f.IsSrm || f.Target.StartsWith(RtDir + "/", StringComparison.Ordinal) && f.Target.Substring(RtDir.Length + 1).Contains('/')))
            {
                throw new StepException(L.T("Il pacchetto ha file fuori posto per la sua struttura.", "The package has files that do not belong to its layout."));
            }
            ZipArchiveEntry? perm = zip.GetEntry(payloadRoot + "slot/PERMISSION-valinet-binary-releases.txt") ?? zip.GetEntry(payloadRoot + "rt/PERMISSION-valinet-binary-releases.txt") ?? zip.GetEntry(top + "PERMISSION-valinet-binary-releases.txt");
            if (perm != null)
            {
                p.Permission = Encoding.UTF8.GetString(Read(perm));
            }
            Log.Write(L.T("Pacchetto ", "Package ") + p.Version + ": " + p.Files.Count + L.T(" file, tutti verificati col manifest (SHA-256)", " files, all checked against the manifest (SHA-256)"));
            Log.Write("nbt_aa_installer.py sha256 " + p.InstallerSha256 + " -> " + (p.InstallerKnown
                ? L.T("procedura nota (", "known procedure (") + KnownInstallers[p.InstallerSha256] + ")"
                : L.T("procedura NON ancora verificata in questa versione dell'app", "procedure NOT yet checked in this app version")));
            return p;
        }

        private const string PlainName = "[A-Za-z0-9_][A-Za-z0-9_.-]*";

        /// <summary>
        /// Only files inside the two folders of the package (one subfolder at most, as wifi-firmware/) and the two files of
        /// valinet's SRM option, which this app does not install.
        /// </summary>
        private static void CheckTarget(string target, bool slots)
        {
            if (slots && target.StartsWith(SlotPrefix, StringComparison.Ordinal))
            {
                string name = target.Substring(SlotPrefix.Length);
                if (!Regex.IsMatch(name, @"^[A-Za-z0-9_][A-Za-z0-9_.-]*$") || name == "version" || name == "proven" || name == "unproven")
                {
                    throw new StepException(L.T("Nome non ammesso nello slot: ", "Name not allowed in the slot: ") + target);
                }
                return;
            }
            Nbt.CheckedPath(target);
            if (Regex.IsMatch(target, "^" + Regex.Escape(PluginDir) + "/" + PlainName + "$")
                || Regex.IsMatch(target, "^" + Regex.Escape(RtDir) + "/(" + PlainName + "/)?" + PlainName + "$")
                || target == SrmDir + "/srm.cfg" || target == SrmDir + "/libnbt_aa_guard.so")
            {
                return;
            }
            throw new StepException(L.T("Destinazione fuori dalle cartelle del pacchetto: ", "Target outside the package folders: ") + target);
        }

        /// <summary>What the loader and the restart need: without these files a slot package is not installed.</summary>
        private static void CheckSlotPackage(AaPackage p)
        {
            foreach (string need in new[]
            {
                SlotPrefix + "libNbtAndroidAutoMain.so", SlotPrefix + "boot.sh", SlotPrefix + "native_service", SlotPrefix + "nbt_reset",
                PluginDir + "/" + LoaderName, PluginDir + "/NbtAndroidAuto.manifest",
            })
            {
                if (!p.Files.Any(f => f.Target == need))
                {
                    throw new StepException(L.T("Pacchetto a slot incompleto, manca ", "Incomplete slot package, missing ") + need);
                }
            }
        }

        /// <summary>Compares dotted versions number by number (2026.11.24.2 &gt; 2026.11.24; of "169-f82bc723" the 169 counts).</summary>
        public static int CompareVersions(string a, string b)
        {
            int[] x = a.Split('.').Select(LeadingNumber).ToArray();
            int[] y = b.Split('.').Select(LeadingNumber).ToArray();
            for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                int c = (i < x.Length ? x[i] : 0).CompareTo(i < y.Length ? y[i] : 0);
                if (c != 0)
                {
                    return c;
                }
            }
            return 0;
        }

        private static int LeadingNumber(string part)
        {
            return int.TryParse(new string(part.TakeWhile(char.IsAsciiDigit).ToArray()), out int n) ? n : 0;
        }

        private static byte[] Read(ZipArchiveEntry e)
        {
            using Stream s = e.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }
}
