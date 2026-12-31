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
        /// <summary>Login name: root, or the web interface's user on port 8000 (it has root's rights there).</summary>
        public string User { get; }

        private Nbt(string host, int port, string user, SshClient client)
        {
            Host = host;
            Port = port;
            User = user;
            _client = client;
        }

        public static Nbt Connect(string host, int port, string user, string password)
        {
            if (password != user)
            {
                // "admin" / "admin" is public, and hiding that word would only spoil the log
                Log.AddSecret(password);
            }
            var pwd = new PasswordAuthenticationMethod(user, password);
            var kbd = new KeyboardInteractiveAuthenticationMethod(user);
            kbd.AuthenticationPrompt += (s, e) =>
            {
                foreach (AuthenticationPrompt p in e.Prompts)
                {
                    p.Response = password;
                }
            };
            var info = new ConnectionInfo(host, port, user, pwd, kbd)
            {
                Timeout = TimeSpan.FromSeconds(20),
            };
            var client = new SshClient(info);
            string? hostKey = null;
            client.HostKeyReceived += (s, e) =>
            {
                // lay users cannot verify host keys; the link is a direct cable to the car. The fingerprint is logged, and a
                // connection made again after a drop must find the same one.
                Log.Write("SSH host key " + e.HostKeyName + " " + e.FingerPrintSHA256);
                hostKey ??= e.FingerPrintSHA256;
                e.CanTrust = hostKey == e.FingerPrintSHA256;
            };
            client.KeepAliveInterval = TimeSpan.FromSeconds(15);
            try
            {
                client.Connect();
            }
            catch (SshAuthenticationException)
            {
                client.Dispose();
                throw new StepException(port == DiagNet.PackageSshPort
                    ? L.T("Utente o password della porta 8000 rifiutati dalla testata (sono quelli dell'interfaccia web, di serie admin / admin).",
                        "User or password of port 8000 rejected by the head unit (they are the web interface's, admin / admin by default).")
                    : L.T("Password SSH rifiutata dalla testata.", "SSH password rejected by the head unit."), true);
            }
            catch (Exception ex)
            {
                client.Dispose();
                throw new StepException(L.T("Collegamento SSH a ", "SSH connection to ") + host + ":" + port + L.T(" non riuscito: ", " failed: ") + ex.Message);
            }
            Log.Write(L.T("SSH: collegato a ", "SSH: connected to ") + host + ":" + port + " (" + client.ConnectionInfo.CurrentServerEncryption + ", "
                + client.ConnectionInfo.CurrentServerHmacAlgorithm + ", " + client.ConnectionInfo.CurrentHostKeyAlgorithm + ")");
            return new Nbt(host, port, user, client);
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

        /// <summary>How many times the connection was made again after a drop (see Put).</summary>
        public int Reconnects { get; private set; }

        private const int MaxResumes = 5;
        private const int ReconnectSeconds = 120;
        private const int PieceSize = 256 * 1024;

        /// <summary>The connection dropped, or the head unit does not answer any more: Put connects again and goes on.</summary>
        private sealed class LinkLostException : Exception
        {
            public LinkLostException(string message) : base(message)
            {
            }
        }

        /// <summary>
        /// Writes a file atomically, as put() of nbt_aa_installer.py: target.tmp, read back, compare, chmod, rename.
        /// A running HMI never sees a half-written file. If the connection drops it is made again and the file goes on from
        /// where it stopped, in small pieces.
        /// </summary>
        public void Put(byte[] data, string target, string mode)
        {
            CheckedPath(target);
            if (!Regex.IsMatch(mode, "^[0-7]{3}$"))
            {
                throw new StepException("mode " + mode);
            }
            for (int resumes = 0; ; resumes++)
            {
                try
                {
                    PutOnce(data, target, mode, resumes > 0);
                    return;
                }
                catch (LinkLostException ex)
                {
                    if (resumes == MaxResumes)
                    {
                        throw new StepException(L.T("Il collegamento cade di continuo durante la scrittura di ", "The connection keeps dropping while writing ") + target
                            + L.T(": controlla cavo e presa OBD, quadro acceso, e riprova.", ": check the cable and the OBD socket, ignition on, and try again."));
                    }
                    Log.Write(L.T("Collegamento caduto durante la scrittura di ", "Connection dropped while writing ") + target + " (" + ex.Message.Trim() + ")");
                    Reconnect();
                }
            }
        }

        private void PutOnce(byte[] data, string target, string mode, bool resume)
        {
            string tmp = target + ".tmp";
            string place = "chmod " + mode + " '" + tmp + "' && mv '" + tmp + "' '" + target + "'";
            if (!resume)
            {
                MustWrite(LinkRun("cat > '" + tmp + "'", 180, data), tmp);
            }
            else
            {
                if (LinkRun("test -f '" + tmp + "'", 30).Exit != 0 && SameContent(target, data))
                {
                    // the drop came right after the rename
                    MustWrite(LinkRun("chmod " + mode + " '" + target + "'", 30), target);
                    return;
                }
                int have = KeepWritten(tmp, data);
                Log.Write(L.T("  riprendo da ", "  going on from ") + have + L.T(" di ", " of ") + data.Length + " byte");
                for (int at = have; at < data.Length; at += PieceSize)
                {
                    MustWrite(LinkRun("cat >> '" + tmp + "'", 60, data.AsSpan(at, Math.Min(PieceSize, data.Length - at)).ToArray()), tmp);
                }
            }
            if (!SameContent(tmp, data))
            {
                LinkRun("rm -f '" + tmp + "'", 30);
                throw new StepException(L.T("Il file riletto non e' identico all'originale: ", "Read-back mismatch: ") + target);
            }
            MustWrite(LinkRun(place, 30), target);
        }

        /// <summary>
        /// How much of the file is already there and right. The part goes into a new file first: the write that was cut off may
        /// still be open on the head unit, and must not reach the file that goes on.
        /// </summary>
        private int KeepWritten(string tmp, byte[] data)
        {
            string part = tmp + ".part";
            LinkRun("rm -f '" + part + "'; test -f '" + tmp + "' && cp '" + tmp + "' '" + part + "' && mv '" + part + "' '" + tmp + "'", 60);
            CmdResult old = LinkRun("cat '" + tmp + "'", 180);
            if (old.Ok && old.Output.Length <= data.Length && data.AsSpan(0, old.Output.Length).SequenceEqual(old.Output))
            {
                return old.Output.Length;
            }
            MustWrite(LinkRun("rm -f '" + tmp + "' && : > '" + tmp + "'", 30), tmp);
            return 0;
        }

        private bool SameContent(string path, byte[] data)
        {
            CmdResult r = LinkRun("cat '" + path + "'", 180);
            return r.Ok && r.Output.SequenceEqual(data);
        }

        private static void MustWrite(CmdResult r, string path)
        {
            if (!r.Ok)
            {
                throw new StepException(L.T("Scrittura non riuscita: ", "Write failed: ") + path + " " + r.All.Trim());
            }
        }

        /// <summary>Run for Put: no exit code (connection gone, no answer in time) is a lost link, not a refused command.</summary>
        private CmdResult LinkRun(string command, int timeoutSec, byte[]? stdin = null)
        {
            CmdResult r;
            try
            {
                r = Run(command, timeoutSec, stdin, true);
            }
            catch (Exception ex) when (ex is SshException || ex is System.Net.Sockets.SocketException || ex is IOException
                || ex is ObjectDisposedException || ex is InvalidOperationException || ex is AggregateException)
            {
                throw new LinkLostException(ex.Message);
            }
            if (r.TimedOut || r.Exit == null)
            {
                throw new LinkLostException(r.TimedOut ? L.T("nessuna risposta", "no answer") : r.Error);
            }
            return r;
        }

        /// <summary>
        /// Run for reading many files: null = the connection is gone. A single command without an answer in time comes back as
        /// TimedOut when the head unit still answers the next one.
        /// </summary>
        public CmdResult? TryRun(string command, int timeoutSec)
        {
            try
            {
                return LinkRun(command, timeoutSec);
            }
            catch (LinkLostException)
            {
                try
                {
                    LinkRun("true", 10);
                    return new CmdResult { TimedOut = true };
                }
                catch (LinkLostException)
                {
                    return null;
                }
            }
        }

        /// <summary>The same connection again (address, password still in memory), only to the same head unit.</summary>
        private void Reconnect()
        {
            Log.Write(L.T("Riprovo per ", "Trying again for ") + ReconnectSeconds + L.T(" secondi: cavo inserito e quadro acceso.", " seconds: cable in, ignition on."));
            DateTime end = DateTime.Now.AddSeconds(ReconnectSeconds);
            while (true)
            {
                try
                {
                    _client.Disconnect();
                }
                catch (Exception)
                {
                    // already gone
                }
                try
                {
                    _client.Connect();
                    Reconnects++;
                    Log.Write(L.T("Collegamento ripreso.", "Connected again."));
                    return;
                }
                catch (Exception ex)
                {
                    if (DateTime.Now > end || ex is SshAuthenticationException)
                    {
                        throw new StepException(L.T("Il collegamento con la testata e' caduto e non e' tornato: ", "The connection to the head unit dropped and did not come back: ") + ex.Message.TrimEnd('.', ' ') + "."
                            + L.T(" Controlla cavo e quadro, collegati di nuovo (se la testata si e' riavviata, prima riapri l'SSH dalla pagina 2) e ripeti l'operazione.",
                                " Check the cable and the ignition, connect again (if the head unit restarted, open SSH again on page 2 first) and repeat the operation."));
                    }
                    System.Threading.Thread.Sleep(3000);
                }
            }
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
