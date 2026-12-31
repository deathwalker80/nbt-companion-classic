using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NbtClassic.Core;

namespace NbtClassic.UI
{
    /// <summary>
    /// Window: header, state bar, page list on the left, page in the middle, complete log at the bottom.
    /// Every page has the same layout: title, description, content, action buttons at the bottom left in a fixed order.
    /// Same look as NBT Companion.
    /// </summary>
    public sealed partial class MainForm : Form
    {
        private readonly Settings _settings;
        private Nbt? _nbt;
        private DiscoveryResult? _disc;
        private UnitInfo? _unit;
        private InstalledAa? _installed;
        private List<GhRelease> _releases = new List<GhRelease>();
        private bool _port22;
        private bool _port31;
        private bool _port8000;
        private bool _busy;

        private readonly List<Button> _actions = new List<Button>();
        private readonly Dictionary<string, Panel> _pages = new Dictionary<string, Panel>();
        private readonly List<NavItem> _navButtons = new List<NavItem>();
        private string _currentPage = "connect";

        private Panel _host = null!;
        private LogView _log = null!;
        private Chip _stNet = null!;
        private Chip _stUnit = null!;
        private Chip _stSsh = null!;
        private Chip _stAa = null!;
        private Chip _stLatest = null!;
        private Chip _stBusy = null!;
        private BusyBar _busyBar = null!;

        public MainForm()
        {
            _settings = Settings.Load();
            if (_settings.Language.Length == 0)
            {
                _settings.Language = L.DefaultLanguage();
            }
            L.English = _settings.Language == "en";
            Text = AppInfo.Name + " " + AppInfo.Version + " by DeathWalkeR";
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            MinimumSize = new Size(1100, 760);
            Size = new Size(1280, 900);
            StartPosition = FormStartPosition.CenterScreen;
            Theme.DarkTitleBar(this);
            try
            {
                if (Environment.ProcessPath != null)
                {
                    Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
                }
            }
            catch (Exception)
            {
                // default icon
            }
            Log.Line += OnLogLine;
            BuildUi();
            Log.Write(AppInfo.Name + " " + AppInfo.Version + L.T(" avviato. Log completo: ", " started. Complete log: ") + Log.FilePath);
            StartAutoConnect();
            Shown += (s, e) => RunTask(L.T("Controllo online", "Online check"), () =>
            {
                try
                {
                    LoadReleases();
                }
                catch (StepException ex)
                {
                    Log.Write(L.T("Elenco delle versioni non disponibile: ", "Version list not available: ") + ex.Message.Split('\n')[0]);
                }
                CheckSelfUpdate(false);
            }, false, false);
            FormClosing += (s, e) =>
            {
                _settings.Save();
                _nbt?.Dispose();
                Log.ClearSecrets();
            };
        }

        // ------------------------------------------------------------------ layout

        private void BuildUi()
        {
            SuspendLayout();
            Controls.Clear();
            _actions.Clear();
            _pages.Clear();
            _navButtons.Clear();

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 5,
                BackColor = Theme.Back,
                Padding = new Padding(0),
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 262));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 3));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 200));

            // header: icon, name, version, author, subtitle, buttons on the right
            var header = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel, Margin = new Padding(0) };
            var logo = new PictureBox
            {
                Size = new Size(46, 46),
                Location = new Point(14, 9),
                SizeMode = PictureBoxSizeMode.Zoom,
                Image = AppIconImage(),
            };
            header.Controls.Add(logo);
            var title = Theme.Label(AppInfo.Name, Theme.Heading);
            title.Location = new Point(68, 9);
            header.Controls.Add(title);
            var version = Theme.Label(AppInfo.Version + "  by DeathWalkeR", Theme.Small, Theme.Dim);
            version.Location = new Point(70, 37);
            header.Controls.Add(version);
            var sub = Theme.Label(L.T("BMW NBT originale (2013-2016) - Android Auto e CarPlay via cavo ENET",
                "Original BMW NBT (2013-2016) - Android Auto and CarPlay over the ENET cable"), Theme.Small, Theme.Dim);
            sub.Location = new Point(68 + Math.Max(title.PreferredWidth, version.PreferredWidth) + 34, 23);
            header.Controls.Add(sub);
            var lang = Theme.Button(L.English ? "Italiano" : "English");
            lang.MinimumSize = new Size(100, 34);
            lang.Click += (s, e) =>
            {
                if (_busy)
                {
                    return;
                }
                L.English = !L.English;
                _settings.Language = L.English ? "en" : "it";
                _settings.Save();
                var logLines = new List<(string text, Color color)>(_log.Lines);
                BuildUi();
                FillReleaseList();
                _log.SetLines(logLines);
            };
            header.Controls.Add(lang);
            var upd = Theme.Button(L.T("Aggiornamenti", "Updates"));
            upd.MinimumSize = new Size(130, 34);
            upd.Click += (s, e) => RunTask(L.T("Controllo degli aggiornamenti", "Update check"), () =>
            {
                LoadReleases();
                CheckSelfUpdate(true);
            }, false);
            header.Controls.Add(upd);
            _actions.Add(upd);
            header.Resize += (s, e) =>
            {
                lang.Location = new Point(header.Width - lang.Width - 18, 15);
                upd.Location = new Point(lang.Left - upd.Width - 10, 15);
            };
            root.Controls.Add(header, 0, 0);
            root.SetColumnSpan(header, 2);

            _busyBar = new BusyBar { Dock = DockStyle.Fill, Margin = new Padding(0) };
            root.Controls.Add(_busyBar, 0, 1);
            root.SetColumnSpan(_busyBar, 2);

            // state chips
            var state = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Back,
                Padding = new Padding(16, 10, 0, 0),
                WrapContents = false,
                Margin = new Padding(0),
            };
            _stNet = new Chip();
            _stUnit = new Chip();
            _stSsh = new Chip();
            _stAa = new Chip();
            _stLatest = new Chip();
            _stBusy = new Chip { Visible = false, ForeColor = Theme.Accent };
            state.Controls.AddRange(new Control[] { _stNet, _stUnit, _stSsh, _stAa, _stLatest, _stBusy });
            root.Controls.Add(state, 0, 2);
            root.SetColumnSpan(state, 2);

            // page list
            var nav = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Theme.Panel,
                Padding = new Padding(10, 12, 10, 10),
                Margin = new Padding(0),
            };
            AddNav(nav, "connect", "1", L.T("Collegamento", "Connection"));
            AddNav(nav, "ssh", "2", L.T("SSH: apertura", "SSH: opening"));
            AddNav(nav, "aa", "3", "Android Auto / CarPlay");
            AddNav(nav, "options", "4", L.T("Versioni e opzioni", "Versions and options"));
            AddNav(nav, "diag", "5", L.T("Diagnostica", "Diagnostics"));
            root.Controls.Add(nav, 0, 3);

            // page host
            _host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Back, Padding = new Padding(20, 6, 20, 8), Margin = new Padding(0) };
            root.Controls.Add(_host, 1, 3);

            // log
            var logOuter = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Back, Padding = new Padding(16, 6, 16, 14), Margin = new Padding(0) };
            var logCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(14, 8, 14, 12) };
            _log = new LogView { Dock = DockStyle.Fill };
            var logBar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 46, ColumnCount = 2, BackColor = Theme.Panel };
            logBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            logBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var logTitle = Theme.Label(L.T("Log completo", "Complete log"), Theme.Bold, Theme.Dim);
            logTitle.Anchor = AnchorStyles.Left;
            logBar.Controls.Add(logTitle, 0, 0);
            var openLog = Theme.Button(L.T("Apri cartella dei log", "Open log folder"));
            openLog.Click += (s, e) => OpenFolder(AppPaths.Logs);
            var clear = Theme.Button(L.T("Pulisci finestra", "Clear window"));
            clear.Click += (s, e) => _log.ClearLines();
            var logButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Panel, Margin = new Padding(0, 2, 0, 0) };
            logButtons.Controls.Add(openLog);
            logButtons.Controls.Add(clear);
            logBar.Controls.Add(logButtons, 1, 0);
            var logFrame = new Frame(_log) { Dock = DockStyle.Fill };
            logCard.Controls.Add(logFrame);
            logCard.Controls.Add(logBar);
            logOuter.Controls.Add(logCard);
            root.Controls.Add(logOuter, 0, 4);
            root.SetColumnSpan(logOuter, 2);

            // a low window: the log gives up room to the pages (200 -> 120)
            root.SizeChanged += (s, e) =>
            {
                int log = Math.Max(120, Math.Min(200, root.ClientSize.Height - 660));
                if ((int)root.RowStyles[4].Height != log)
                {
                    root.RowStyles[4].Height = log;
                }
            };
            Controls.Add(root);

            _pages["connect"] = PageConnect();
            _pages["ssh"] = PageSsh();
            _pages["aa"] = PageAa();
            _pages["options"] = PageOptions();
            _pages["diag"] = PageDiag();
            ShowPage(_currentPage);
            RefreshState();
            ResumeLayout(true);
        }

        /// <summary>Logo for the header, from the PNG embedded at build time (Assets/NbtClassic.png).</summary>
        private static Image? AppIconImage()
        {
            using System.IO.Stream? s = typeof(MainForm).Assembly.GetManifestResourceStream("NbtClassic.png");
            if (s == null)
            {
                return null;
            }
            using var src = Image.FromStream(s);
            return new Bitmap(src);
        }

        private void AddNav(FlowLayoutPanel nav, string key, string number, string text)
        {
            var b = new NavItem
            {
                Text = text,
                Number = number,
                Tag = key,
                Width = 242,
                Margin = new Padding(0, 0, 0, 4),
            };
            b.Click += (s, e) => ShowPage(key);
            nav.Controls.Add(b);
            _navButtons.Add(b);
        }

        private void ShowPage(string key)
        {
            _currentPage = key;
            _host.Controls.Clear();
            _host.Controls.Add(_pages[key]);
            foreach (NavItem b in _navButtons)
            {
                b.Selected = (string?)b.Tag == key;
            }
        }

        /// <summary>Page frame: title (and an optional state pill), description, content in a card (fills), action bar.</summary>
        private Panel Page(string? status, Color statusColor, string title, string description, Control content, params Button[] actions)
        {
            var t = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = Theme.Back,
            };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var head = Theme.Label(title, Theme.Heading);
            head.Margin = new Padding(0, 0, 0, 2);
            if (status == null)
            {
                t.Controls.Add(head, 0, 0);
            }
            else
            {
                var line = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), BackColor = Theme.Back };
                head.Margin = new Padding(0, 0, 12, 2);
                line.Controls.Add(head);
                line.Controls.Add(new Chip { Text = status, ForeColor = statusColor, Margin = new Padding(0, 2, 0, 0) });
                t.Controls.Add(line, 0, 0);
            }
            var desc = Theme.Label(description, Theme.Body, Theme.Dim);
            // wraps at the width of the page (at most 920), never cut on the right
            t.SizeChanged += (s, e) => desc.MaximumSize = new Size(Math.Max(200, Math.Min(920, t.ClientSize.Width - 10)), 0);
            desc.Margin = new Padding(0, 0, 0, 10);
            t.Controls.Add(desc, 0, 1);
            var card = new Card { Dock = DockStyle.Fill, Margin = new Padding(0) };
            Control inner = content is TextBox || content is ListView ? new Frame(content) : content;
            inner.Dock = DockStyle.Fill;
            card.Controls.Add(inner);
            // lists and text fields keep a usable height: with less room the card scrolls inside the page
            t.Controls.Add(new ScrollPane(card, w => card.Padding.Vertical + CardNeed(inner, w - card.Padding.Horizontal)) { Dock = DockStyle.Fill }, 0, 2);
            // the buttons that do not fit the width go to a second line, the row grows with them
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(0, 10, 0, 0), BackColor = Theme.Back };
            foreach (Button b in actions)
            {
                b.Margin = new Padding(b.Margin.Left, 0, b.Margin.Right, 6);
                bar.Controls.Add(b);
                _actions.Add(b);
            }
            t.Controls.Add(bar, 0, 3);
            var p = new Panel { Dock = DockStyle.Fill };
            p.Controls.Add(t);
            return p;
        }

        /// <summary>Height the content of a card needs at a given width: rows as tall as their content, 110 for each list or text field.</summary>
        private static int CardNeed(Control c, int width)
        {
            if (c is not TableLayoutPanel t)
            {
                return 110;
            }
            int h = t.Padding.Vertical;
            for (int i = 0; i < t.RowCount; i++)
            {
                Control? k = t.GetControlFromPosition(0, i);
                if (k != null)
                {
                    h += k.Margin.Vertical + (t.RowStyles[i].SizeType == SizeType.Percent ? (k is Frame ? 110 : 0)
                        : k.GetPreferredSize(new Size(width - k.Margin.Horizontal, 0)).Height);
                }
            }
            return h;
        }

        private static FlowLayoutPanel Row(params Control[] controls)
        {
            var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 8), Dock = DockStyle.Top };
            foreach (Control c in controls)
            {
                f.Controls.Add(c is TextBox ? new Frame(c) { Margin = new Padding(0, 0, 12, 0) } : c);
            }
            return f;
        }

        // ------------------------------------------------------------------ state and log

        private void OnLogLine(string block)
        {
            if (IsDisposed)
            {
                return;
            }
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(OnLogLine), block);
                return;
            }
            if (_log == null || _log.IsDisposed)
            {
                return;
            }
            bool bad = block.Contains("ERRORE") || block.Contains("ERROR") || block.Contains("MISSING") || block.Contains("ATTENZIONE") || block.Contains("WARNING");
            bool good = block.Contains("  ok ") || block.Contains(" OK") || block.Contains("ESITO") || block.Contains("RESULT");
            Color color = bad ? Theme.Bad : good ? Theme.Good : Theme.Text;
            _log.BeginUpdate();
            foreach (string line in block.Replace("\r\n", "\n").TrimEnd('\n').Split('\n'))
            {
                _log.AddLine(line, color);
            }
            _log.EndUpdate();
        }

        private void RefreshState()
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(RefreshState));
                return;
            }
            List<System.Net.IPAddress> ll = DiagNet.LinkLocalAddresses();
            _stNet.Text = L.T("Rete: ", "Network: ") + (ll.Count > 0 ? string.Join(", ", ll) : L.T("nessun 169.254.x.x", "no 169.254.x.x"));
            _stNet.ForeColor = ll.Count > 0 ? Theme.Good : Theme.Warn;
            bool linked = _nbt != null && _nbt.Connected;
            string unitText = linked && _unit != null ? _unit.Summary() : "";
            if (_disc != null && _disc.Vin.Length > 0)
            {
                unitText += (unitText.Length > 0 ? "  |  " : "") + L.T("telaio ", "VIN ") + _disc.Vin;
            }
            _stUnit.Text = L.T("Testata: ", "Head unit: ") + (unitText.Length > 0 ? unitText : _disc != null ? "? (gateway " + _disc.Gateway + ")" : L.T("non trovata", "not found"));
            _stUnit.ForeColor = linked && _unit != null && (_unit.IsEvo || !_unit.IsQnx) ? Theme.Warn : linked || _disc != null ? Theme.Good : Theme.Dim;
            if (linked)
            {
                _stSsh.Text = "SSH: " + L.T("collegato a ", "connected to ") + _nbt!.Host + ":" + _nbt.Port
                    + (_nbt.Port == DiagNet.UsbSshPort ? L.T(" (chiavetta)", " (stick)") : _nbt.Port == DiagNet.PackageSshPort ? L.T(" (pacchetto)", " (package)") : "");
                _stSsh.ForeColor = _nbt.Port == DiagNet.SshPort ? Theme.Good : Theme.Warn;
            }
            else
            {
                _stSsh.Text = "SSH: " + (_port22 ? L.T("22 aperta, non collegato", "22 open, not connected")
                    : _port31 ? L.T("solo 31 (chiavetta), non collegato", "31 only (stick), not connected")
                    : _port8000 ? L.T("8000 aperta (pacchetto), non collegato", "8000 open (package), not connected")
                    : L.T("chiuso o non verificato", "closed or not checked"));
                _stSsh.ForeColor = _port22 ? Theme.Good : _port31 || _port8000 ? Theme.Warn : Theme.Dim;
            }
            _stAa.Text = "Android Auto: " + (_installed != null ? _installed.Summary() : L.T("non letto", "not read"));
            _stAa.ForeColor = _installed != null && _installed.Installed ? Theme.Good : Theme.Dim;
            GhRelease? latest = Suggested();
            _stLatest.Text = "Online: " + (latest == null ? L.T("non controllato", "not checked") : latest.Tag + (latest.Prerelease ? " (pre-release)" : ""));
            _stLatest.ForeColor = latest == null ? Theme.Dim : Theme.Text;
            UpdatePageState();
        }

        /// <summary>Runs work off the UI thread; buttons are disabled until it ends; errors are written in clear.</summary>
        private void RunTask(string title, Action work, bool needsUnit = true, bool popupOnError = true)
        {
            if (_busy)
            {
                return;
            }
            if (needsUnit && (_nbt == null || !_nbt.Connected))
            {
                Warn(L.T("Prima collega la testata (pagina 1).", "Connect the head unit first (page 1)."));
                return;
            }
            _busy = true;
            foreach (Button b in _actions)
            {
                b.Enabled = false;
            }
            _busyBar.Running = true;
            _stBusy.Text = L.T("In corso: ", "Running: ") + title;
            _stBusy.Visible = true;
            UseWaitCursor = true;
            Log.Section(title);
            Task.Run(() =>
            {
                string? error = null;
                try
                {
                    work();
                    Log.Write(L.T("ESITO: ", "RESULT: ") + title + " - " + L.T("completato", "done"));
                }
                catch (StepException ex)
                {
                    error = ex.Message;
                    Log.Write(L.T("ERRORE: ", "ERROR: ") + ex.Message);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    Log.Write(L.T("ERRORE imprevisto: ", "Unexpected ERROR: ") + ex);
                }
                BeginInvoke(new Action(() =>
                {
                    _busy = false;
                    foreach (Button b in _actions)
                    {
                        b.Enabled = true;
                    }
                    _busyBar.Running = false;
                    _stBusy.Visible = false;
                    UseWaitCursor = false;
                    RefreshState();
                    if (error != null && popupOnError)
                    {
                        MessageBox.Show(this, error, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }));
            });
        }

        private void Warn(string text)
        {
            MessageBox.Show(this, text, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        /// <summary>A message to read; can be called from a running task.</summary>
        private void Info(string text)
        {
            Ui(() => MessageBox.Show(this, text, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information));
        }

        private bool Confirm(string text)
        {
            return MessageBox.Show(this, text, AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        /// <summary>Asks to type a word, for the steps that change the head unit in a way that is not undone by the app.</summary>
        private bool ConfirmWord(string text, string word)
        {
            using var f = new Form
            {
                Text = AppInfo.Name,
                BackColor = Theme.Back,
                ForeColor = Theme.Text,
                Font = Theme.Body,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false,
                MaximizeBox = false,
                ClientSize = new Size(760, 300),
            };
            Theme.DarkTitleBar(f);
            var msg = Theme.Label(text + "\n\n" + L.T("Per confermare scrivi: ", "To confirm type: ") + word);
            msg.MaximumSize = new Size(f.ClientSize.Width - 40, 0);
            msg.Location = new Point(20, 18);
            // the field and the buttons go under the text, however long it is
            int textBottom = 18 + msg.GetPreferredSize(new Size(f.ClientSize.Width - 40, 0)).Height;
            var box = Theme.TextBox();
            box.Width = 220;
            var boxFrame = new Frame(box) { Location = new Point(20, Math.Max(196, textBottom + 16)) };
            var ok = Theme.Button(L.T("Conferma", "Confirm"), true);
            ok.Location = new Point(20, boxFrame.Bottom + 15);
            ok.DialogResult = DialogResult.OK;
            var no = Theme.Button(L.T("Annulla", "Cancel"));
            no.Location = new Point(160, boxFrame.Bottom + 15);
            f.ClientSize = new Size(f.ClientSize.Width, ok.Bottom + 20);
            no.DialogResult = DialogResult.Cancel;
            f.Controls.AddRange(new Control[] { msg, boxFrame, ok, no });
            f.AcceptButton = ok;
            f.CancelButton = no;
            return f.ShowDialog(this) == DialogResult.OK && box.Text.Trim() == word;
        }

        private static void OpenFolder(string path)
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
        }

        private T Ui<T>(Func<T> f)
        {
            return InvokeRequired ? (T)Invoke(f) : f();
        }

        /// <summary>Looks for a newer version of this app; asks before installing it.</summary>
        private void CheckSelfUpdate(bool userAsked)
        {
            SelfUpdate.Available? up;
            try
            {
                up = SelfUpdate.Check();
            }
            catch (StepException ex)
            {
                Log.Write(L.T("Controllo aggiornamenti dell'app non riuscito: ", "App update check failed: ") + ex.Message.Split('\n')[0]);
                if (userAsked)
                {
                    throw new StepException(L.T("Controllo aggiornamenti non riuscito (repository ", "Update check failed (repository ") + SelfUpdate.Repo
                        + L.T(" non raggiungibile o privato).", " not reachable or private)."));
                }
                return;
            }
            if (up == null)
            {
                Log.Write(AppInfo.Name + " " + AppInfo.Version + L.T(": nessuna versione piu' nuova pubblicata", ": no newer version published"));
                return;
            }
            Log.Write(AppInfo.Name + " " + up.Version + L.T(" disponibile (", " available (") + up.Release.Published.ToString("yyyy-MM-dd") + ")");
            bool yes = Ui(() => MessageBox.Show(this,
                L.T("E' disponibile ", "Available: ") + AppInfo.Name + " " + up.Version + L.T(" (in uso: ", " (running: ") + AppInfo.Version + ").\n\n"
                + (up.Release.Body.Length > 0 ? up.Release.Body + "\n\n" : "")
                + L.T("Scarico, controllo lo SHA-256 e riavvio il programma aggiornato?", "Download, check the SHA-256 and restart the updated program?"),
                AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1) == DialogResult.Yes);
            if (!yes)
            {
                Log.Write(L.T("Aggiornamento rimandato", "Update postponed"));
                return;
            }
            SelfUpdate.Apply(up);
            BeginInvoke(new Action(Close));
        }

        /// <summary>The newest normal release; a pre-release only when there is no other.</summary>
        private GhRelease? Suggested()
        {
            return _releases.FirstOrDefault(r => !r.Prerelease) ?? _releases.FirstOrDefault();
        }

        private void LoadReleases()
        {
            var found = new List<GhRelease>();
            string error = "";
            foreach (string repo in AaPackage.Repos)
            {
                List<GhRelease> packages;
                try
                {
                    packages = GitHub.Releases(repo).Where(r => AaPackage.ZipAsset(r) != null).ToList();
                }
                catch (StepException ex)
                {
                    error = ex.Message.Split('\n')[0];
                    Log.Write(repo + ": " + error);
                    continue;
                }
                List<GhRelease> offered = packages.Where(AaPackage.Offered).ToList();
                GhRelease? latest = offered.FirstOrDefault();
                Log.Write(repo + ": " + offered.Count + L.T(" versioni installabili. Ultima: ", " versions this app installs. Latest: ")
                    + (latest != null ? latest.Tag + (latest.Prerelease ? " (pre-release)" : "") + ", " + latest.Published.ToString("yyyy-MM-dd HH:mm") + " UTC" : "-")
                    + (packages.Count > offered.Count ? L.T("; piu' vecchie, non mostrate: ", "; older, not shown: ") + (packages.Count - offered.Count) : ""));
                found.AddRange(offered);
            }
            if (found.Count == 0 && error.Length > 0)
            {
                throw new StepException(error);
            }
            _releases = found.OrderByDescending(r => r.Published).ToList();
            BeginInvoke(new Action(FillReleaseList));
        }
    }
}
