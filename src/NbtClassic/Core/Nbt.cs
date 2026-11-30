using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace NbtClassic.Core
{
    public sealed class CmdResult
    {
        public int? Exit { get; set; }
        public byte[] Output { get; set; } = Array.Empty<byte>();
        public string Error { get; set; } = "";
        public bool TimedOut { get; set; }

        public bool Ok
        {
            get { return !TimedOut && Exit == 0; }
        }

        public string Text
        {
            get { return Encoding.UTF8.GetString(Output); }
        }

        public string All
        {
            get
            {
                string t = Text;
                if (Error.Length > 0)
                {
                    t += (t.Length > 0 && !t.EndsWith("\n") ? "\n" : "") + Error;
                }
                return t;
            }
        }
    }

    /// <summary>
    /// SSH session with an original NBT (QNX 6.5 on x86, one system: every command runs where the login lands).
    /// Only exec channels, as in the installer of JayJay3071 (the NBT's sshd has no reliable SFTP); files go through
    /// stdin and are read back byte for byte. The interactive shell is used only for sysetshell.
    /// </summary>
    public sealed class Nbt : IDisposable
    {
        /// <summary>Default root password of the NBT / NBT EVO head units, pre-filled in the connection page (editable).</summary>
        public const string DefaultPassword = "ts&SK412";

        private static readonly Regex SafePath = new Regex(@"^/[A-Za-z0-9_./-]+$");

        private readonly SshClient _client;

        public string Host { get; }
        public int Port { get; }

        private Nbt(string host, int port, SshClient client)
        {
            Host = host;
            Port = port;
            _client = client;
        }

        public static Nbt Connect(string host, int port, string password)
        {
            Log.AddSecret(password);
            var pwd = new PasswordAuthenticationMethod("root", password);
            var kbd = new KeyboardInteractiveAuthenticationMethod("root");
            kbd.AuthenticationPrompt += (s, e) =>
            {
                foreach (AuthenticationPrompt p in e.Prompts)
                {
                    p.Response = password;
                }
            };
            var info = new ConnectionInfo(host, port, "root", pwd, kbd)
            {
                Timeout = TimeSpan.FromSeconds(20),
            };
            var client = new SshClient(info);
            client.HostKeyReceived += (s, e) =>
            {
                // lay users cannot verify host keys; the link is a direct cable to the car. The fingerprint is logged.
                Log.Write("SSH host key " + e.HostKeyName + " " + e.FingerPrintSHA256);
                e.CanTrust = true;
            };
            client.KeepAliveInterval = TimeSpan.FromSeconds(15);
            try
            {
                client.Connect();
            }
            catch (SshAuthenticationException)
            {
                client.Dispose();
                throw new StepException(L.T("Password SSH rifiutata dalla testata.", "SSH password rejected by the head unit."), true);
            }
            catch (Exception ex)
            {
                client.Dispose();
                throw new StepException(L.T("Collegamento SSH a ", "SSH connection to ") + host + ":" + port + L.T(" non riuscito: ", " failed: ") + ex.Message);
            }
            Log.Write(L.T("SSH: collegato a ", "SSH: connected to ") + host + ":" + port + " (" + client.ConnectionInfo.CurrentServerEncryption + ", "
                + client.ConnectionInfo.CurrentServerHmacAlgorithm + ", " + client.ConnectionInfo.CurrentHostKeyAlgorithm + ")");
            return new Nbt(host, port, client);
        }

        public bool Connected
        {
            get { return _client.IsConnected; }
        }

        public void Dispose()
        {
            try
            {
                _client.Disconnect();
            }
            catch (Exception)
            {
                // already closed
            }
            _client.Dispose();
        }

        /// <summary>Runs a command; stdout is read binary safe while it runs; optional bytes on stdin.</summary>
        public CmdResult Run(string command, int timeoutSec = 60, byte[]? stdin = null, bool quiet = false)
        {
            if (!quiet)
            {
                Log.Write("$ " + command + (stdin != null ? "   [" + stdin.Length + " byte stdin]" : ""));
            }
            var r = new CmdResult();
            using SshCommand cmd = _client.CreateCommand(command);
            IAsyncResult ar = cmd.BeginExecute();
            var buffer = new MemoryStream();
            Stream output = cmd.OutputStream;
            Task reader = Task.Run(() =>
            {
                var chunk = new byte[65536];
                try
                {
                    int n;
                    while ((n = output.Read(chunk, 0, chunk.Length)) > 0)
                    {
                        buffer.Write(chunk, 0, n);
                    }
                }
                catch (ObjectDisposedException)
                {
                    // stream closed with the channel
                }
            });
            if (stdin != null)
            {
                using (Stream input = cmd.CreateInputStream())
                {
                    input.Write(stdin, 0, stdin.Length);
                    input.Flush();
                }
            }
            DateTime end = DateTime.Now.AddSeconds(timeoutSec);
            while (!ar.IsCompleted)
            {
                if (DateTime.Now > end)
                {
                    r.TimedOut = true;
                    try
                    {
                        cmd.CancelAsync();
                    }
                    catch (Exception)
                    {
                        // channel already gone
                    }
                    break;
                }
                ar.AsyncWaitHandle.WaitOne(200);
            }
            if (!reader.Wait(TimeSpan.FromSeconds(10)))
            {
                output.Dispose();
                reader.Wait(TimeSpan.FromSeconds(2));
            }
            try
            {
                cmd.EndExecute(ar);
            }
            catch (Exception ex)
            {
                if (!r.TimedOut)
                {
                    r.Error = ex.Message;
                }
            }
            r.Output = buffer.ToArray();
            r.Error = (r.Error + cmd.Error).Trim();
            r.Exit = cmd.ExitStatus;
            if (!quiet)
            {
                string shown = r.All.TrimEnd();
                if (shown.Length > 0)
                {
                    Log.Write(shown);
                }
                Log.Write(r.TimedOut
                    ? L.T("(fermato dopo ", "(stopped after ") + timeoutSec + L.T(" s senza risposta)", " s without an answer)")
                    : "(exit " + (r.Exit?.ToString() ?? "?") + ", " + r.Output.Length + " byte)");
            }
            return r;
        }

        /// <summary>Runs a command that must succeed; otherwise StepException with its output.</summary>
        public CmdResult Must(string command, int timeoutSec = 60, byte[]? stdin = null, bool quiet = false)
        {
            CmdResult r = Run(command, timeoutSec, stdin, quiet);
            if (!r.Ok)
            {
                throw new StepException(L.T("Comando non riuscito: ", "Command failed: ") + command + (r.All.Trim().Length > 0 ? "\n" + r.All.Trim() : ""));
            }
            return r;
        }

        /// <summary>True when the command ends with exit 0 (tests: test -d, test -x ...).</summary>
        public bool Test(string command)
        {
            return Run(command, 30, null, true).Ok;
        }

        public static string CheckedPath(string path)
        {
            if (!SafePath.IsMatch(path) || path.Contains(".."))
            {
                throw new StepException(L.T("Percorso non ammesso: ", "Path not allowed: ") + path);
            }
            return path;
        }

        /// <summary>
        /// Writes a file atomically, as put() of nbt_aa_installer.py: target.tmp, read back, compare, chmod, rename.
        /// A running HMI never sees a half-written file.
        /// </summary>
        public void Put(byte[] data, string target, string mode)
        {
            CheckedPath(target);
            if (!Regex.IsMatch(mode, "^[0-7]{3}$"))
            {
                throw new StepException("mode " + mode);
            }
            string tmp = target + ".tmp";
            CmdResult w = Run("cat > '" + tmp + "'", 180, data, true);
            if (!w.Ok)
            {
                throw new StepException(L.T("Scrittura non riuscita: ", "Write failed: ") + tmp + " " + w.All.Trim());
            }
            CmdResult back = Run("cat '" + tmp + "'", 180, null, true);
            if (!back.Ok || !back.Output.SequenceEqual(data))
            {
                Run("rm -f '" + tmp + "'", 30, null, true);
                throw new StepException(L.T("Il file riletto non e' identico all'originale: ", "Read-back mismatch: ") + target);
            }
            Must("chmod " + mode + " '" + tmp + "' && mv '" + tmp + "' '" + target + "'", 30, null, true);
        }

        /// <summary>Reads a file; null if it cannot be read.</summary>
        public byte[]? Cat(string path)
        {
            CmdResult r = Run("cat '" + CheckedPath(path) + "'", 120, null, true);
            return r.Ok ? r.Output : null;
        }

        /// <summary>Interactive shell with a terminal, used only for sysetshell (it reads commands from a prompt).</summary>
        public ShellStream OpenShell()
        {
            return _client.CreateShellStream("vt100", 200, 50, 1600, 800, 8192);
        }
    }
}
