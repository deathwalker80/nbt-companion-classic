using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace NbtClassic.Core
{
    /// <summary>
    /// Packages of valinet/nbt-aacp since 2026.12.24: the same steps, in the same order, as install() of nbt_aa_installer.py
    /// 2026.12.24.150 to 2026.12.29.204, without its SRM option. The whole package goes into NbtAndroidAutoUpdate, then the new
    /// loader, and the request last: the loader puts the package into the slot not in use at the next start of the head unit
    /// (src/srm/aa_service.h). Without the request nothing is applied, so an install cut short changes no version.
    /// </summary>
    public static partial class AaInstaller
    {
        private const string UpdateDir = AaPackage.UpdateDir;
        private const string RequestFile = UpdateDir + "/request";
        private const string SrmConfig = AaPackage.SrmDir + "/srm.cfg";
        private const string SrmGuardName = "libnbt_aa_guard.so";

        /// <summary>The request waiting for the next start: "install a", "install b", "install auto", "uninstall" or "".</summary>
        private static string ReadRequest(Nbt nbt)
        {
            byte[]? b = nbt.Cat(RequestFile);
            return b == null ? "" : Encoding.ASCII.GetString(b).Trim();
        }

        /// <summary>The loader on the head unit applies requests (it names the folder; the loaders before it do not).</summary>
        private static bool LoaderReadsRequests(Nbt nbt)
        {
            byte[]? loader = nbt.Cat(Plugin + "/" + AaPackage.LoaderName);
            return loader != null && AaPackage.NamesUpdateDir(loader);
        }

        private static void RequireNoPending(Nbt nbt)
        {
            if (ReadRequest(nbt).Length > 0)
            {
                throw new StepException(L.T("C'e' un'installazione o una rimozione in attesa del riavvio: riavvia prima la testata, poi riprova. Niente e' stato scritto.",
                    "An install or a removal is waiting for the restart: restart the head unit first, then try again. Nothing was written."));
            }
        }

        /// <summary>
        /// Clears the preparation folder, the request first: were the head unit to lose power half way with a request still
        /// there, it would put an incomplete package in place (its service only looks for the plugin).
        /// </summary>
        private static void DropStaged(Nbt nbt)
        {
            nbt.Must("rm -f '" + RequestFile + "'", 30, null, true);
            nbt.Must("rm -rf '" + UpdateDir + "'", 120, null, true);
        }

        private static void InstallStaged(Nbt nbt, AaPackage pkg)
        {
            nbt.Must("chmod 700 '" + Rt + "'", 30);
            string request = "install " + StagedTarget(nbt, pkg);
            List<PayloadFile> files = pkg.Files.Where(f => !f.IsSrm).ToList();
            if (AnyKnobFix(nbt))
            {
                files = files.Select(f => KeepKnobFix(f, pkg)).ToList();
            }
            if (AnyBtMusic(nbt))
            {
                files = files.Select(f => KeepBtMusic(f, pkg)).ToList();
            }

            DropStaged(nbt);
            try
            {
                // 1. the complete package, aside: nothing of what runs now is touched
                foreach (string dir in files.Select(f => f.StagedPath).Append(UpdateDir + "/slot/version")
                    .Select(p => p.Substring(0, p.LastIndexOf('/'))).Distinct().OrderBy(d => d, StringComparer.Ordinal))
                {
                    nbt.Must("mkdir -p '" + Nbt.CheckedPath(dir) + "'", 30);
                }
                int reconnects = nbt.Reconnects;
                int n = 0;
                foreach (PayloadFile f in files)
                {
                    n++;
                    Log.Write("  write " + f.Name.PadRight(46) + " " + f.Data.Length.ToString().PadLeft(8) + " bytes  (" + n + "/" + files.Count + ")");
                    nbt.Put(f.Data, f.StagedPath, f.Mode);
                }
                WriteAgainAfterDrop(nbt, reconnects, files.Select(f => (f, f.StagedPath)).ToList());
                nbt.Put(Encoding.ASCII.GetBytes(pkg.Version + "\n"), UpdateDir + "/slot/version", "644");

                // 2. the loader that applies it; it also starts the version in use now, should the request never come
                InstallPluginFolder(nbt, files.Where(f => f.Target.StartsWith(Plugin + "/", StringComparison.Ordinal)).ToList());

                // 3. the request last
                nbt.Put(Encoding.ASCII.GetBytes(request + "\n"), RequestFile, "644");
            }
            catch (Exception)
            {
                // the connection may be gone: then the files stay, but without a request the head unit ignores them
                try
                {
                    DropStaged(nbt);
                    Log.Write(L.T("Preparazione annullata: al prossimo avvio la testata usa la versione di prima.", "Preparation undone: at the next start the head unit uses the version it had."));
                }
                catch (Exception ex)
                {
                    Log.Write(L.T("Cartella di preparazione non tolta: ", "Preparation folder not removed: ") + ex.Message.Split('\n')[0]);
                }
                throw;
            }
            nbt.Run("ls -l '" + Rt + "' '" + UpdateDir + "' '" + UpdateDir + "/slot' '" + Plugin + "'", 30);
            if (ReadRequest(nbt) != request || !LoaderReadsRequests(nbt))
            {
                throw new StepException(L.T("Installazione scritta ma riletta diversa dall'atteso.", "Install written but read back differently."));
            }
            Log.Write(L.T("Pacchetto pronto sulla testata: viene messo al suo posto al prossimo riavvio, nello slot che non e' in uso.",
                "Package ready on the head unit: it is put in place at the next restart, into the slot not in use."));
        }

        /// <summary>
        /// "auto" (the slot not in use), except when this very version is there already: the loader then drops an "auto"
        /// request, and it drops any request while a slot holds the same version with its first start cut short.
        /// </summary>
        private static string StagedTarget(Nbt nbt, AaPackage pkg)
        {
            (char? running, char selected) = ReadSlotState(nbt);
            foreach (char letter in new[] { 'a', 'b' })
            {
                AaSlot s = ReadSlot(nbt, letter);
                if (s.Unproven && s.Version == pkg.Version && running != letter)
                {
                    Log.Write(L.T("Lo slot ", "Slot ") + s.Name + L.T(" ha questa versione col primo avvio interrotto: lo svuoto, altrimenti la testata scarterebbe l'installazione.",
                        " has this version with its first start cut short: emptied, else the head unit would drop the install."));
                    nbt.Must("rm -r '" + SlotDir(letter) + "'", 120);
                }
            }
            AaSlot now = ReadSlot(nbt, selected);
            if (!now.Startable || now.Version != pkg.Version)
            {
                return "auto";
            }
            char other = OtherSlot(selected);
            Log.Write(L.T("Questa versione c'e' gia' nello slot ", "This version is already in slot ") + now.Name + L.T(": la reinstallo nell'altro.", ": installed again into the other one."));
            return other.ToString();
        }

        /// <summary>
        /// The SRM way of valinet's installer is in use (srm.cfg names the guard): only the head unit can take it out safely,
        /// at its next start. true = the removal is waiting for the restart.
        /// </summary>
        private static bool QueueSrmUninstall(Nbt nbt)
        {
            byte[]? cfg = nbt.Cat(SrmConfig);
            if (cfg == null || !Encoding.Latin1.GetString(cfg).Contains(SrmGuardName))
            {
                return false;
            }
            DropStaged(nbt);
            nbt.Must("mkdir -p '" + UpdateDir + "'", 30);
            nbt.Put(Encoding.ASCII.GetBytes("uninstall\n"), RequestFile, "644");
            Log.Write(L.T("Installato con l'opzione SRM dell'installer di valinet: la rimozione avviene al prossimo riavvio della testata.",
                "Installed with the SRM option of valinet's installer: the removal happens at the next restart of the head unit."));
            return true;
        }
    }
}
