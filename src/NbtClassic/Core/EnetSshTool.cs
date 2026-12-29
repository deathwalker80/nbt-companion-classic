using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace NbtClassic.Core
{
    /// <summary>
    /// NBT Tool by MMSA TECH (GPL-3.0-only, https://github.com/mmsa-tech/nbt-tool) opens SSH on the original NBT over the
    /// ENET cable. It is not part of this app: it is downloaded from its author's releases, checked against the SHA-256
    /// GitHub publishes and started unchanged.
    /// </summary>
    public static class EnetSshTool
    {
        public const string Repo = "mmsa-tech/nbt-tool";
        public const string Page = "https://github.com/" + Repo;

        /// <summary>The only bootloader (BTLD) of the original NBT the unlock is made for.</summary>
        public const string Bootloader = "00001275";

        private static readonly Regex ExeName = new Regex(@"^NBT_Tool_\d+(\.\d+)*\.exe$");

        /// <summary>The newest release with the exe: path on this PC, downloaded only when it is not there yet.</summary>
        public static string Get(out string version)
        {
            foreach (GhRelease rel in GitHub.Releases(Repo).Where(r => !r.Prerelease))
            {
                GhAsset? exe = rel.Assets.FirstOrDefault(a => ExeName.IsMatch(a.Name));
                if (exe == null)
                {
                    continue;
                }
                version = rel.Tag;
                string path = GitHub.AssetPath(rel, exe);
                if (exe.Sha256.Length > 0 && File.Exists(path) && Hash.Sha256(File.ReadAllBytes(path)) == exe.Sha256)
                {
                    Log.Write(exe.Name + L.T(": gia' su questo PC, SHA-256 verificato con GitHub", ": already on this PC, SHA-256 checked with GitHub"));
                    return path;
                }
                GitHub.DownloadAsset(rel, exe, false);
                return path;
            }
            throw new StepException(L.T("Nessuna release di NBT Tool con l'exe: ", "No release of NBT Tool with the exe: ") + Page);
        }

        public static void Start(string path)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = path, WorkingDirectory = Path.GetDirectoryName(path)!, UseShellExecute = true });
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException)
            {
                throw new StepException(L.T("Windows non ha avviato NBT Tool: ", "Windows did not start NBT Tool: ") + ex.Message + "\n" + path);
            }
        }
    }
}
