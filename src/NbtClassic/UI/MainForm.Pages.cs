using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using NbtClassic.Core;

namespace NbtClassic.UI
{
    public sealed partial class MainForm
    {
        // connection
        private TextBox _tHost = null!;
        private TextBox _tPassword = null!;
        private TextBox _tUser8000 = null!;
        private TextBox _tPassword8000 = null!;
        private string _user8000 = "admin";
        private string _password8000 = "admin";
        private TextBox _connectInfo = null!;
        private string _password = "";

        // ssh
        private Label _lPorts = null!;
        private Label _lOnline = null!;
        private ComboBox _cbDrive = null!;
        private ComboBox _cbEmergency = null!;
        private TextBox _tBin = null!;
        private TextBox _tNumber = null!;

        // android auto
        private ListView _relList = null!;
        private TextBox _relNotes = null!;
        private CheckBox _cPre = null!;
        private TextBox _tGateway = null!;
        private Label _lInstalled = null!;
        private Label _lProfile = null!;
        private Label _lSlots = null!;
        private Label _lOptions = null!;
        private Label _lKnob = null!;
        private Label _lMusic = null!;
        private AaProfile? _profile;

        // diagnostics
        private Label _lDiag = null!;

        /// <summary>Rows of a page: share 0 = as tall as the content, otherwise a share of the free height.</summary>
        private static TableLayoutPanel Grid(params (Control control, float share)[] rows)
        {
            var t = new TableLayoutPanel { ColumnCount = 1, RowCount = rows.Length, BackColor = Theme.Panel };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < rows.Length; i++)
            {
                t.RowStyles.Add(rows[i].share <= 0 ? new RowStyle(SizeType.AutoSize) : new RowStyle(SizeType.Percent, rows[i].share));
                Control c = rows[i].control is TextBox || rows[i].control is ListView ? new Frame(rows[i].control) : rows[i].control;
                c.Dock = DockStyle.Fill;
                if (c is Frame)
                {
                    c.Margin = new Padding(0, 2, 0, 8);
                }
                t.Controls.Add(c, 0, i);
            }
            return t;
        }

        private Button Act(string text, Action onClick, bool primary = false)
        {
            Button b = Theme.Button(text, primary);
            b.Click += (s, e) => onClick();
            return b;
        }

        /// <summary>Label of a form row, vertically centred on its field, bold.</summary>
        private static Label FormLabel(string text)
        {
            Label l = Theme.Label(text, Theme.Bold, Theme.Dim);
            l.Anchor = AnchorStyles.Left;
            l.Margin = new Padding(0, 0, 18, 8);
            return l;
        }

        private static TextBox Output()
        {
            TextBox t = Theme.TextBox(true, true);
            t.ReadOnly = true;
            t.BackColor = Theme.Back;
            return t;
        }

        private static Label Note(string text)
        {
            Label l = Theme.Label(text, Theme.Body, Theme.Dim);
            l.MaximumSize = new Size(880, 0);
            return l;
        }

        // ================================================================== 1. connection

        private Panel PageConnect()
        {
            _tHost = Theme.TextBox();
            _tHost.Width = 220;
            _tHost.Text = _settings.Host.Length > 0 ? _settings.Host : DiagNet.DefaultHost;
            _tPassword = Theme.TextBox();
            _tPassword.Width = 220;
            _tPassword.UseSystemPasswordChar = true;
            _tPassword.Text = _password.Length > 0 ? _password : Nbt.DefaultPassword;
            _tUser8000 = Theme.TextBox();
            _tUser8000.Width = 105;
            _tUser8000.Text = _user8000;
            _tPassword8000 = Theme.TextBox();
            _tPassword8000.Width = 105;
            _tPassword8000.UseSystemPasswordChar = true;
            _tPassword8000.Text = _password8000;
            _connectInfo = Output();

            var form = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, BackColor = Theme.Panel };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            form.Controls.Add(FormLabel(L.T("Indirizzo della testata", "Head unit address")), 0, 0);
            form.Controls.Add(Row(_tHost, Theme.Label(L.T("modificabile; porta 22, poi 31 (chiavetta), poi 8000",
                "editable; port 22, then 31 (stick), then 8000"), Theme.Small, Theme.Dim)), 1, 0);
            form.Controls.Add(FormLabel(L.T("Password root", "root password")), 0, 1);
            form.Controls.Add(Row(_tPassword, Theme.Label(L.T("modificabile; mai salvata ne' scritta nei log",
                "editable; never saved nor written to the logs"), Theme.Small, Theme.Dim)), 1, 1);
            form.Controls.Add(FormLabel(L.T("Porta 8000: utente, password", "Port 8000: user, password")), 0, 2);
            form.Controls.Add(Row(_tUser8000, _tPassword8000, Theme.Label(L.T("SSH del pacchetto (pagina 2); di serie admin / admin",
                "the package's own SSH (page 2); default admin / admin"), Theme.Small, Theme.Dim)), 1, 2);

            Control content = Grid((form, 0), (Theme.Label(L.T("Esito", "Result"), Theme.Bold, Theme.Dim), 0), (_connectInfo, 100));
            return Page(null, Theme.Text, L.T("Collegamento", "Connection"),
                L.T("Cavo ENET dall'OBD al PC, scheda di rete con indirizzo 169.254.x.x, quadro acceso. L'app trova l'auto (telaio), controlla le porte SSH 22, 31 e 8000, entra come root e legge che testata e' (NBT originale o NBT EVO), versione software, orologio e cosa c'e' installato. Col cavo inserito si collega da sola.",
                    "ENET cable from the OBD port to the PC, network adapter with a 169.254.x.x address, ignition on. The app finds the car (VIN), checks SSH ports 22, 31 and 8000, logs in as root and reads which head unit it is (original NBT or NBT EVO), software version, clock and what is installed. With the cable in it connects by itself."),
                content,
                Act(L.T("Cerca la testata", "Find the head unit"), DoFind),
                Act(L.T("Collega", "Connect"), DoConnect, true),
                Act(L.T("Scollega", "Disconnect"), DoDisconnect));
        }

        private void DoFind()
        {
            RunTask(L.T("Ricerca della testata", "Head unit search"), () => FindUnit(Ui(() => _tHost.Text)), false);
        }

        private SshEndpoint? FindUnit(string configured)
        {
            List<System.Net.IPAddress> ll = DiagNet.LinkLocalAddresses();
            if (ll.Count == 0)
            {
                string why = CarCheck.Of(CarCheck.ReadAdapters(), false, false).Text();
                Ui(() => _connectInfo.Text = why);
                throw new StepException(why.TrimEnd());
            }
            Log.Write(L.T("Schede 169.254: ", "169.254 adapters: ") + string.Join(", ", ll));
            string h22 = DiagNet.FindPort(configured, DiagNet.SshPort, 1500) ?? "";
            string h31 = DiagNet.FindPort(configured, DiagNet.UsbSshPort, 1500) ?? "";
            _port22 = h22.Length > 0;
            _port31 = h31.Length > 0;
            bool web8000 = false;
            string h8000 = _port22 || _port31 ? "" : DiagNet.FindPackageSsh(configured, 1500, out web8000) ?? "";
            _port8000 = h8000.Length > 0;
            string state8000 = _port22 || _port31 ? L.T("non serve", "not needed") : _port8000 ? L.T("aperta (pacchetto)", "open (package)")
                : web8000 ? L.T("solo interfaccia web, SSH non attivo (pagina 2)", "web interface only, SSH not on (page 2)") : L.T("chiusa", "closed");
            string nbtHost = h22.Length > 0 ? h22 : h31.Length > 0 ? h31 : h8000.Length > 0 ? h8000 : DiagNet.DefaultHost;
            _disc = DiagNet.Discover(3000, nbtHost);
            Log.Write(_disc != null
                ? L.T("Risposta HSFZ dal gateway ", "HSFZ answer from the gateway ") + _disc.Gateway + L.T(", telaio ", ", VIN ") + (_disc.Vin.Length > 0 ? _disc.Vin : "-")
                : L.T("Nessuna risposta HSFZ sulla porta 6811 (quadro spento, cavo o scheda di rete?)", "No HSFZ answer on port 6811 (ignition off, cable or network adapter?)"));
            Log.Write("SSH 22: " + (_port22 ? L.T("aperta su ", "open on ") + h22 : L.T("chiusa", "closed")) + "  |  SSH 31: " + (_port31 ? L.T("aperta su ", "open on ") + h31 : L.T("chiusa", "closed")) + "  |  SSH 8000: " + state8000);
            SshEndpoint? ep = _port22 ? new SshEndpoint { Host = h22, Port = DiagNet.SshPort }
                : _port31 ? new SshEndpoint { Host = h31, Port = DiagNet.UsbSshPort }
                : _port8000 ? new SshEndpoint { Host = h8000, Port = DiagNet.PackageSshPort } : null;
            string text = L.T("Telaio: ", "VIN: ") + (_disc != null && _disc.Vin.Length > 0 ? _disc.Vin : "-") + "\r\n"
                + L.T("Gateway HSFZ: ", "HSFZ gateway: ") + (_disc?.Gateway ?? "-") + "\r\n"
                + "SSH 22: " + (_port22 ? L.T("aperta", "open") : L.T("chiusa", "closed")) + "\r\n"
                + "SSH 31: " + (_port31 ? L.T("aperta (chiavetta inserita)", "open (stick in)") : L.T("chiusa", "closed")) + "\r\n"
                + "SSH 8000: " + state8000 + "\r\n"
                + (ep == null ? "\r\n" + CarCheck.Of(CarCheck.ReadAdapters(), _disc != null, false).Text() : "");
            Ui(() => _connectInfo.Text = text);
            Ui(() =>
            {
                if (_disc != null && _tNumber.Text.Length == 0)
                {
                    _tNumber.Text = SshUnlock.NumberFromVin(_disc.Vin);
                }
                return 0;
            });
            RefreshState();
            return ep;
        }

        private void DoConnect()
        {
            // a manual connection also switches the automatic one back on
            _autoOff = false;
            ConnectTo(false);
        }

        /// <summary>Connection with the address and password of page 1; auto = started by the automatic connection.</summary>
        private void ConnectTo(bool auto)
        {
            string configured = _tHost.Text.Trim();
            string pw = _tPassword.Text;
            string user8000 = _tUser8000.Text.Trim();
            string pw8000 = _tPassword8000.Text;
            if (!auto)
            {
                _settings.Host = configured;
                _settings.Save();
            }
            RunTask(auto ? L.T("Collegamento automatico", "Automatic connection") : L.T("Collegamento", "Connection"), () =>
            {
                SshEndpoint ep = FindUnit(configured)
                    ?? throw new StepException(CarCheck.Of(CarCheck.ReadAdapters(), _disc != null, false).Text().TrimEnd());
                _nbt?.Dispose();
                _nbt = null;
                try
                {
                    _nbt = ep.Port == DiagNet.PackageSshPort
                        ? Nbt.Connect(ep.Host, ep.Port, user8000, pw8000)
                        : Nbt.Connect(ep.Host, ep.Port, "root", pw);
                }
                catch (StepException ex) when (ex.AuthRejected)
                {
                    // never retried by itself with a refused password: the user corrects it and presses Connect
                    _autoOff = true;
                    throw new StepException(ex.Message + L.T(" Collegamento automatico fermato: correggi la password e premi \"Collega\".",
                        " Automatic connection stopped: correct the password and press \"Connect\"."));
                }
                _password = pw;
                _user8000 = user8000;
                _password8000 = pw8000;
                _unit = UnitInfo.Read(_nbt);
                _installed = AaInstaller.ReadInstalled(_nbt);
                _profile = _installed.Installed ? AaInstaller.ReadProfile(_nbt) : null;
                string info = Ui(() => _connectInfo.Text)
                    + L.T("Collegato come root a ", "Logged in as root on ") + ep + (ep.Port == DiagNet.UsbSshPort ? L.T(" (porta della chiavetta: vale finche' resta inserita)", " (stick port: works while it stays in)")
                        : ep.Port == DiagNet.PackageSshPort ? L.T(" (SSH del pacchetto, utente ", " (the package's SSH, user ") + _nbt.User + ")" : "") + "\r\n"
                    + L.T("Sistema: ", "System: ") + _unit.System + " " + _unit.Machine + "\r\n"
                    + L.T("Testata: ", "Head unit: ") + _unit.Family + "\r\n"
                    + L.T("Versione NBT: ", "NBT version: ") + (_unit.NbtVersion.Length > 0 ? _unit.NbtVersion : L.T("non nel log di sistema (dopo un riavvio c'e')", "not in the system log (it is there after a restart)")) + "\r\n"
                    + L.T("Versione HMI: ", "HMI version: ") + (_unit.HmiVersion.Length > 0 ? _unit.HmiVersion : "?") + "\r\n"
                    + L.T("Orologio: ", "Clock: ") + _unit.Clock + (_unit.ClockWrong ? L.T("  <- SBAGLIATO: imposta data e ora in iDrive", "  <- WRONG: set date and time in iDrive") : "") + "\r\n"
                    + "Android Auto / CarPlay: " + _installed.Summary() + "\r\n"
                    + (_unit.IsEvo ? L.T("ATTENZIONE: questa e' una NBT EVO. Questa app e' per l'NBT originale: per le NBT EVO usa NBT Companion.\r\n",
                        "WARNING: this is an NBT EVO. This app is for the original NBT: for NBT EVO use NBT Companion.\r\n") : "")
                    + (_installed.NbtAadPresent ? L.T("ATTENZIONE: c'e' anche NbtAad (NBT-AAD): non farli girare insieme.\r\n", "WARNING: NbtAad (NBT-AAD) is also there: do not run both at once.\r\n") : "");
                Ui(() => _connectInfo.Text = info);
                if (OfferCorrections() && Ui(() => TryGateway(out _)))
                {
                    AskRestart(Ui(() => AaInstaller.CheckedGateway(_tGateway.Text)));
                }
            }, false, !auto);
        }

        private void DoDisconnect()
        {
            if (_nbt == null)
            {
                return;
            }
            Nbt nbt = _nbt;
            // after a manual disconnection the app does not connect again by itself (until "Connect" or a new cable link)
            _autoOff = true;
            RunTask(L.T("Scollegamento", "Disconnection"), () =>
            {
                nbt.Dispose();
                _nbt = null;
                _unit = null;
                Log.Write(L.T("Scollegato.", "Disconnected."));
            });
        }

        // ================================================================== 2. ssh

        private Panel PageSsh()
        {
            _lPorts = Theme.Label(L.T("Porte: non controllate", "Ports: not checked"), Theme.Bold, Theme.Dim);
            _lOnline = Theme.Label(L.T("Servizi BMW online: non controllati", "BMW online services: not checked"), Theme.Small, Theme.Dim);
            TextBox steps = Theme.TextBox(true);
            steps.ReadOnly = true;
            steps.BackColor = Theme.Back;
            steps.Text = L.T(
                "VIA VELOCE, DAL CAVO ENET (senza chiavetta): \"Apri SSH dal cavo\" scarica NBT Tool di MMSA TECH dalla sua pagina GitHub, controlla lo SHA-256 e lo avvia. In auto: quadro acceso, cavo ENET, E-Sys e ISTA chiusi. " +
                "In NBT Tool, prima scheda: FIND CAR, poi OPEN SSH. Appena la porta 22 risponde questa app si collega da sola. L'SSH resta aperto fino al riavvio della testata: non premere REBOOT NBT in NBT Tool prima di aver finito qui; dopo un riavvio, se serve ancora, si ripete. " +
                "Android Auto / CarPlay una volta installato non ha bisogno dell'SSH. Secondo il suo autore e' provato su oltre 30 auto; con questa app non ancora.\n\n" +
                "SE LA TESTATA HA UN BOOTLOADER (BTLD) DIVERSO DA " + EnetSshTool.Bootloader + ", NBT Tool blocca l'apertura: fermati. Lo sblocco e' fatto solo per quel bootloader. Per gli altri (visti: 00001ABA, e un'NBT senza navigatore con schermo da 6.5\") oggi non c'e' un modo sicuro: su quella senza navigatore non hanno funzionato ne' la chiavetta ne' un codice FC valido, gia' pagato. Non comprare codici FC e non forzare: la testata puo' restare morta. (kdrcoding/bmw-headunit-carplay #76 e #94)\n\n" +
                "PACCHETTO DI VALINET GIA' INSTALLATO (per esempio con la sua chiavetta USB): l'SSH di BMW puo' restare chiuso. In auto: tieni premuto BACK, poi OPTION, Settings, System, Developer Options, spunta \"Enable SSH and SFTP on port 8000\". C'e' dalla 2026.12.24.150. " +
                "L'app si collega da sola con utente e password della porta 8000 (pagina 1). Un proprietario di X5 F15 ci ha gia' usato i comandi e salvato la diagnostica con l'installer di valinet; con questa app non ancora provato in auto. " +
                "Quell'SSH fa parte del pacchetto: se rimuovi il pacchetto sparisce. Cambia la password di serie dall'interfaccia web: chi e' sul Wi-Fi dell'auto e la conosce ha accesso completo. (valinet/nbt-aacp, docs/REMOTE.md e PR 551)\n\n" +
                "VIA CON LA CHIAVETTA (SSH permanente). L'NBT di fabbrica non accetta l'SSH. Via documentata senza smontare la testata (guida \"Enable SSH\" di Bimmerfest, provata dal suo autore su NBT ID4 fino ai livelli 2018):\n" +
                "1. Un file UPDxxxxx.bin generato da HU Tool (Patching -> NBT-SSH -> Generate). HU Tool e' un programma chiuso di terzi: l'app NON lo contiene e NON genera il file.\n" +
                "2. \"Prepara chiavetta\": copia quel file su una chiavetta FAT32 vuota col nome UPD + 5 cifre (proposte: le ultime 5 del telaio) e lo rilegge.\n" +
                "3. In auto, quadro acceso, cavo ENET collegato: chiavetta nella USB, iDrive -> Impostazioni -> Aggiornamento software -> Aggiorna software. Finisce con un errore: e' normale.\n" +
                "4. Con la chiavetta inserita l'SSH risponde sulla porta 31: l'app si collega da sola (stessa password).\n" +
                "5. \"Rendi SSH permanente\": in sysetshell connect / login Diagnose / setk SYS_DEBUG=0x01 / store / exit. Ogni riga parte solo dopo il prompt syset:>; a qualsiasi risposta anomala si ferma prima di store.\n" +
                "6. Togli la chiavetta, scollega i cavi, chiudi l'auto e lasciala andare a riposo. Alla riaccensione l'SSH risponde sulla porta 22.\n" +
                "Chiusura dell'SSH: questa app non la fa. L'installer ufficiale di valinet, dalla 2026.12.29.203, ha il pulsante \"Close SSH\" via cavo ENET: rimette lo stato salvato quando l'SSH e' stato aperto con lui, altrimenti lo stato bloccato di fabbrica. Con questa app non provato. Si fa tutto a tuo rischio: la modifica cambia la configurazione della testata.\n" +
                "Servizi BMW online fermi dopo lo sblocco (My BMW, chiusura remota, BMW Online, ora automatica): il file della chiavetta resta sulla testata (" + SshUnlock.SrmCfg + ") e a ogni avvio spegne il filtro di rete da cui passano. " +
                "\"Ripara servizi online\" lo sposta in " + SshUnlock.SrmCfgOff + " (solo collegati sulla porta 22, perche' la porta 31 sparisce); vale dal prossimo avvio della testata. \"Annulla riparazione\" lo rimette. " +
                "Fonte: JayJay3071/nbt-android-auto issue #195 (provato da due utenti su F11 NBT_O16255A); stessa riparazione di NBT CarPlay 1.1.0. Non provata in auto con questa app.",
                "QUICK WAY, OVER THE ENET CABLE (no stick): \"Open SSH over ENET\" downloads NBT Tool by MMSA TECH from its GitHub page, checks the SHA-256 and starts it. In the car: ignition on, ENET cable in, E-Sys and ISTA closed. " +
                "In NBT Tool, first tab: FIND CAR, then OPEN SSH. As soon as port 22 answers this app connects by itself. SSH stays open until the head unit restarts: do not press REBOOT NBT in NBT Tool before you are done here; after a restart, if still needed, do it again. " +
                "Once installed, Android Auto / CarPlay does not need SSH. According to its author it is tested on 30+ cars; with this app not yet.\n\n" +
                "IF THE UNIT HAS A BOOTLOADER (BTLD) OTHER THAN " + EnetSshTool.Bootloader + ", NBT Tool blocks the opening: stop. The unlock is made for that bootloader only. For the others (seen: 00001ABA, and an NBT without navigation with the 6.5\" screen) there is no safe way today: on the one without navigation neither the stick nor a valid, paid FC code worked. Do not buy FC codes and do not force it: the head unit can end up dead. (kdrcoding/bmw-headunit-carplay #76 and #94)\n\n" +
                "VALINET'S PACKAGE ALREADY INSTALLED (for example with its USB stick): BMW's own SSH can stay closed. In the car: hold BACK, then OPTION, Settings, System, Developer Options, tick \"Enable SSH and SFTP on port 8000\". It is there since 2026.12.24.150. " +
                "The app connects by itself with the user and password of port 8000 (page 1). An X5 F15 owner has already run commands and saved the diagnostics through it with valinet's installer; not tried in a car with this app yet. " +
                "That SSH is part of the package: it goes away when the package is removed. Change the default password in the web interface: whoever is on the car's Wi-Fi and knows it has full access. (valinet/nbt-aacp, docs/REMOTE.md and PR 551)\n\n" +
                "WAY WITH THE USB STICK (permanent SSH). The stock NBT does not accept SSH. Documented way without opening the head unit (Bimmerfest \"Enable SSH\" guide, tested by its author on NBT ID4 up to 2018 levels):\n" +
                "1. A file UPDxxxxx.bin made by HU Tool (Patching -> NBT-SSH -> Generate). HU Tool is a closed third-party program: the app does NOT contain it and does NOT make the file.\n" +
                "2. \"Prepare stick\": copies that file to an empty FAT32 stick named UPD + 5 digits (proposed: the last 5 of the VIN) and reads it back.\n" +
                "3. In the car, ignition on, ENET cable in: stick in the USB port, iDrive -> Settings -> Software update -> Update software. It ends with an error: that is normal.\n" +
                "4. While the stick is in, SSH answers on port 31: the app connects by itself (same password).\n" +
                "5. \"Make SSH permanent\": in sysetshell connect / login Diagnose / setk SYS_DEBUG=0x01 / store / exit. Each line is sent only after the syset:> prompt; on any unexpected answer it stops before store.\n" +
                "6. Remove the stick, unplug the cables, lock the car and let it go to sleep. When it wakes up SSH answers on port 22.\n" +
                "Closing SSH: this app does not do it. valinet's official installer has a \"Close SSH\" button over ENET since 2026.12.29.203: it restores the state saved when SSH was opened with it, otherwise the locked factory state. Not tried with this app. Everything at your own risk: the change alters the head unit's configuration.\n" +
                "BMW online services stopped after the unlock (My BMW, remote lock, BMW Online, automatic clock): the stick's file stays on the head unit (" + SshUnlock.SrmCfg + ") and at every start turns off the network filter they run through. " +
                "\"Fix online services\" moves it to " + SshUnlock.SrmCfgOff + " (only connected on port 22, because port 31 goes away); it applies from the next start of the head unit. \"Undo fix\" puts it back. " +
                "Source: JayJay3071/nbt-android-auto issue #195 (tried by two users on F11 NBT_O16255A); same fix as NBT CarPlay 1.1.0. Not tried in a car with this app.").Replace("\n", "\r\n");

            _cbDrive = Theme.Combo();
            _cbDrive.Width = 190;
            _tBin = Theme.TextBox();
            _tBin.Width = 420;
            _tBin.ReadOnly = true;
            _tNumber = Theme.TextBox();
            _tNumber.Width = 80;
            _tNumber.MaxLength = 5;
            var browse = Theme.Button(L.T("Scegli...", "Choose..."));
            browse.Click += (s, e) =>
            {
                using var d = new OpenFileDialog { Filter = "UPD .bin|*.bin|*.*|*.*", Title = L.T("File UPDxxxxx.bin generato da HU Tool", "UPDxxxxx.bin file made by HU Tool") };
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    _tBin.Text = d.FileName;
                }
            };
            var refresh = Theme.Button(L.T("Aggiorna", "Refresh"));
            refresh.Click += (s, e) => FillDrives();
            var form = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, BackColor = Theme.Panel };
            form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            form.Controls.Add(FormLabel(L.T("File .bin", ".bin file")), 0, 0);
            form.Controls.Add(Row(_tBin, browse), 1, 0);
            form.Controls.Add(FormLabel(L.T("Chiavetta", "Stick")), 0, 1);
            form.Controls.Add(Row(_cbDrive, refresh, Theme.Label(L.T("FAT32 e vuota; l'app non formatta e non cancella", "FAT32 and empty; the app never formats or deletes"), Theme.Small, Theme.Dim)), 1, 1);
            form.Controls.Add(FormLabel(L.T("Numero (5 cifre)", "Number (5 digits)")), 0, 2);
            form.Controls.Add(Row(_tNumber, Theme.Label(L.T("nome del file: UPD + numero + .bin", "file name: UPD + number + .bin"), Theme.Small, Theme.Dim)), 1, 2);
            FillDrives();

            Control content = Grid((_lPorts, 0), (_lOnline, 0), (form, 0), (steps, 100));
            return Page(L.T("In sviluppo", "Under development"), Theme.Warn, L.T("SSH: apertura", "SSH: opening"),
                L.T("Apertura dell'SSH sull'NBT originale: dal cavo ENET (fino al riavvio) o con la chiavetta (permanente). Nessuna parte e' stata ancora provata in auto con questa app.",
                    "Opening SSH on the original NBT: over the ENET cable (until a restart) or with the stick (permanent). No part has been tried in a car with this app yet."),
                content,
                Act(L.T("Apri SSH dal cavo", "Open SSH over ENET"), DoOpenOverEnet, true),
                Act(L.T("Controlla porte", "Check ports"), DoCheckPorts),
                Act(L.T("Prepara chiavetta", "Prepare stick"), DoPrepareStick),
                Act(L.T("Rendi SSH permanente", "Make SSH permanent"), DoMakePermanent),
                Act(L.T("Controlla servizi online", "Check online services"), DoCheckOnline),
                Act(L.T("Ripara servizi online", "Fix online services"), () => DoOnlineFix(false)),
                Act(L.T("Annulla riparazione", "Undo fix"), () => DoOnlineFix(true)));
        }

        private void DoOpenOverEnet()
        {
            if (!Confirm(L.T("Scarico NBT Tool di MMSA TECH (programma libero di terzi, GPL-3.0, circa 32 MB) da " + EnetSshTool.Page + ", controllo lo SHA-256 pubblicato da GitHub e lo avvio cosi' com'e'.\n\n" +
                    "In NBT Tool usa solo la prima scheda: FIND CAR, poi OPEN SSH. Le altre schede (xDrive, lingua, app) modificano altro e non servono.\n\nSe il BTLD della testata non e' " + EnetSshTool.Bootloader + ", fermati: per quella non c'e' un modo sicuro di aprire l'SSH.\n\n" +
                    "Quadro acceso, cavo ENET inserito, E-Sys e ISTA chiusi. Procedo?",
                    "I download NBT Tool by MMSA TECH (free third-party program, GPL-3.0, about 32 MB) from " + EnetSshTool.Page + ", check the SHA-256 published by GitHub and start it unchanged.\n\n" +
                    "In NBT Tool use only the first tab: FIND CAR, then OPEN SSH. The other tabs (xDrive, language, apps) change other things and are not needed.\n\nIf the unit's BTLD is not " + EnetSshTool.Bootloader + ", stop: there is no safe way to open SSH on that one.\n\n" +
                    "Ignition on, ENET cable in, E-Sys and ISTA closed. Go ahead?")))
            {
                return;
            }
            RunTask(L.T("SSH dal cavo ENET", "SSH over ENET"), () =>
            {
                string path = EnetSshTool.Get(out string version);
                EnetSshTool.Start(path);
                Log.Write("NBT Tool " + version + L.T(" avviato: FIND CAR, poi OPEN SSH. Quando la porta 22 risponde questa app si collega da sola.",
                    " started: FIND CAR, then OPEN SSH. When port 22 answers this app connects by itself."));
            }, false);
        }

        private bool OnlineUnitOk()
        {
            if (_nbt == null || !_nbt.Connected)
            {
                Warn(L.T("Testata non collegata (pagina 1).", "Head unit not connected (page 1)."));
                return false;
            }
            if (_unit != null && (_unit.IsEvo || !_unit.IsQnx))
            {
                Warn(L.T("Questa non e' un'NBT originale: non eseguito.", "This is not an original NBT: not run."));
                return false;
            }
            return true;
        }

        private void ShowOnline(SshUnlock.OnlineState st)
        {
            Ui(() =>
            {
                _lOnline.Text = L.T("Servizi BMW online: ", "BMW online services: ") + st.Text();
                _lOnline.ForeColor = st.Blocking ? Theme.Warn : Theme.Dim;
                return true;
            });
        }

        private void DoCheckOnline()
        {
            if (!OnlineUnitOk())
            {
                return;
            }
            Nbt nbt = _nbt!;
            RunTask(L.T("Controllo dei servizi BMW online", "BMW online services check"), () => ShowOnline(SshUnlock.ReadOnline(nbt)));
        }

        private void DoOnlineFix(bool undo)
        {
            if (!OnlineUnitOk())
            {
                return;
            }
            if (!undo && _nbt!.Port != DiagNet.SshPort)
            {
                Warn(L.T("Serve il collegamento sulla porta 22 (SSH permanente, auto gia' andata a riposo una volta). Ora: porta ",
                    "The connection on port 22 is needed (permanent SSH, car slept once already). Now: port ") + _nbt.Port
                    + L.T(". La riparazione chiude la porta 31: da li' perderesti l'accesso.", ". The fix closes port 31: from there access would be lost."));
                return;
            }
            string text = undo
                ? L.T("Rimetto " + SshUnlock.SrmCfgOff + " al suo posto (" + SshUnlock.SrmCfg + "): dal prossimo avvio il file della chiavetta riparte (SSH anche sulla porta 31) e i servizi BMW online si fermano di nuovo. Procedo?",
                    "I put " + SshUnlock.SrmCfgOff + " back in its place (" + SshUnlock.SrmCfg + "): from the next start the stick's file runs again (SSH also on port 31) and BMW online services stop again. Go ahead?")
                : L.T("Sposto " + SshUnlock.SrmCfg + " in " + SshUnlock.SrmCfgOff + ", solo se e' quello del file della chiavetta. Dal prossimo avvio della testata (dopo il riposo dell'auto, o con \"Riavvia NBT\" in pagina 3 se il pacchetto e' installato) " +
                    "il filtro di rete resta acceso e i servizi BMW online dovrebbero tornare; la porta 31 sparisce, l'SSH resta sulla porta 22. Fonte: issue #195 di nbt-android-auto (due utenti su F11 NBT_O16255A). Non provata in auto con questa app. Si annulla con \"Annulla riparazione\". Procedo?",
                    "I move " + SshUnlock.SrmCfg + " to " + SshUnlock.SrmCfgOff + ", only if it is the stick file's one. From the next start of the head unit (after the car sleeps, or with \"Restart NBT\" on page 3 when the package is installed) " +
                    "the network filter stays on and BMW online services should come back; port 31 goes away, SSH stays on port 22. Source: nbt-android-auto issue #195 (two users on F11 NBT_O16255A). Not tried in a car with this app. Undone with \"Undo fix\". Go ahead?");
            if (!Confirm(text))
            {
                return;
            }
            Nbt nbt = _nbt!;
            RunTask(undo ? L.T("Annullamento della riparazione dei servizi online", "Undo of the online services fix") : L.T("Riparazione dei servizi BMW online", "BMW online services fix"), () =>
            {
                SshUnlock.OnlineFix(nbt, undo);
                ShowOnline(SshUnlock.ReadOnline(nbt));
            });
        }

        /// <summary>The sticks in the two lists (SSH page and emergency stick).</summary>
        private void FillDrives()
        {
            List<SshUnlock.StickDrive> drives = SshUnlock.RemovableDrives();
            foreach (ComboBox? list in new[] { _cbDrive, _cbEmergency })
            {
                if (list == null || list.IsDisposed)
                {
                    continue;
                }
                list.Items.Clear();
                list.Items.AddRange(drives.ToArray<object>());
                if (list.Items.Count > 0)
                {
                    list.SelectedIndex = 0;
                }
            }
        }

        private void DoEmergencyStick()
        {
            if (!(_cbEmergency.SelectedItem is SshUnlock.StickDrive drive))
            {
                Warn(L.T("Nessuna chiavetta: inseriscila e premi \"Aggiorna\".", "No stick: plug it in and press \"Refresh\"."));
                return;
            }
            if (!Confirm(L.T("Scrivo ", "Write ") + SshUnlock.EmergencyFile + L.T(" sulla chiavetta ", " to the stick ") + drive
                + L.T("?\n\nQuello che c'e' gia' sulla chiavetta resta.", "?\n\nWhat is already on the stick stays.")))
            {
                return;
            }
            RunTask(L.T("Chiavetta d'emergenza", "Emergency stick"), () =>
            {
                string file = SshUnlock.PrepareEmergencyStick(drive);
                Ui(() => _lDiag.Text = L.T("Chiavetta d'emergenza pronta: ", "Emergency stick ready: ") + file);
            }, false);
        }

        private void DoCheckPorts()
        {
            RunTask(L.T("Controllo delle porte SSH", "SSH port check"), () => FindUnit(Ui(() => _tHost.Text)), false);
        }

        private void DoPrepareStick()
        {
            var drive = _cbDrive.SelectedItem as SshUnlock.StickDrive;
            string bin = _tBin.Text.Trim();
            string number = _tNumber.Text.Trim();
            if (drive == null)
            {
                Warn(L.T("Nessuna chiavetta: inseriscila e premi \"Aggiorna\".", "No stick: plug it in and press \"Refresh\"."));
                return;
            }
            if (bin.Length == 0)
            {
                Warn(L.T("Scegli prima il file .bin generato da HU Tool.", "Choose the .bin file made by HU Tool first."));
                return;
            }
            if (!Confirm(L.T("Copio ", "Copy ") + Path.GetFileName(bin) + L.T(" sulla chiavetta ", " to the stick ") + drive + L.T(" come UPD", " as UPD") + number
                + L.T(".bin?\n\nIl file e' di terzi: l'app non puo' verificarne il contenuto.", ".bin?\n\nThe file is third-party: the app cannot check its content.")))
            {
                return;
            }
            RunTask(L.T("Preparazione della chiavetta", "Stick preparation"), () => SshUnlock.PrepareStick(drive, bin, number), false);
        }

        private void DoMakePermanent()
        {
            if (_nbt == null || !_nbt.Connected || _nbt.Port != DiagNet.UsbSshPort)
            {
                Warn(L.T("Serve il collegamento sulla porta 31 (chiavetta inserita, passi 3-4). Ora: ", "The connection on port 31 is needed (stick in, steps 3-4). Now: ")
                    + (_nbt != null && _nbt.Connected ? L.T("collegato sulla porta ", "connected on port ") + _nbt.Port : L.T("non collegato", "not connected")) + ".");
                return;
            }
            if (_unit != null && (_unit.IsEvo || !_unit.IsQnx))
            {
                Warn(L.T("Questa non e' un'NBT originale: passo non eseguito.", "This is not an original NBT: step not run."));
                return;
            }
            if (!ConfirmWord(L.T("Scrivo nella configurazione della testata SYS_DEBUG=0x01 con sysetshell (connect, login Diagnose, setk, store). " +
                    "Dopo il riposo dell'auto l'SSH resta aperto sulla porta 22. L'app NON puo' richiuderlo: per l'NBT originale non c'e' una procedura documentata. " +
                    "Questo passo con questa app non e' ancora stato provato in auto.",
                    "I write SYS_DEBUG=0x01 into the head unit's configuration with sysetshell (connect, login Diagnose, setk, store). " +
                    "After the car has slept SSH stays open on port 22. The app can NOT close it again: there is no documented procedure for the original NBT. " +
                    "This step with this app has not been tried in a car yet."),
                    L.T("APRI", "OPEN")))
            {
                return;
            }
            Nbt nbt = _nbt;
            RunTask(L.T("SSH permanente", "Permanent SSH"), () => SshUnlock.MakePermanent(nbt));
        }

        // ================================================================== 3. android auto

        private Panel PageAa()
        {
            _relList = Theme.List();
            _relList.Columns.Add(L.T("Versione", "Version"), 240);
            _relList.Columns.Add(L.T("Data", "Date"), 130);
            _relList.Columns.Add(L.T("Tipo", "Type"), 110);
            _relList.Columns.Add(L.T("Progetto", "Project"), 220);
            _relList.SelectedIndexChanged += (s, e) =>
            {
                GhRelease? r = SelectedRelease();
                _relNotes.Text = r == null ? "" : r.Name + "\r\n\r\n" + r.Body.Replace("\r\n", "\n").Replace("\n", "\r\n");
            };
            _relNotes = Output();
            _cPre = Theme.Check(L.T("Mostra le pre-release (le versioni di JayJay3071 lo sono tutte)", "Show pre-releases (every version of JayJay3071 is one)"), _settings.ShowPrereleases);
            _cPre.CheckedChanged += (s, e) =>
            {
                _settings.ShowPrereleases = _cPre.Checked;
                _settings.Save();
                FillReleaseList();
            };
            _tGateway = Theme.TextBox();
            _tGateway.Width = 180;
            var search = Theme.Button(L.T("Cerca", "Search"));
            search.Click += (s, e) => RunTask(L.T("Ricerca del gateway", "Gateway search"), () =>
            {
                string host = _nbt?.Host ?? DiagNet.DefaultHost;
                string g = AaInstaller.FindGateway(host);
                Log.Write(g.Length > 0 ? L.T("Gateway trovato: ", "Gateway found: ") + g : L.T("Nessun gateway trovato: cavo inserito e quadro acceso? Si puo' scrivere a mano.", "No gateway found: cable in and ignition on? It can be written by hand."));
                if (g.Length > 0)
                {
                    Ui(() => _tGateway.Text = g);
                }
            }, false);
            _actions.Add(search);
            _lInstalled = Theme.Label("", Theme.Bold, Theme.Dim);
            _lInstalled.MaximumSize = new Size(880, 0);
            var gw = Row(FormLabel(L.T("Gateway (per \"Riavvia NBT\")", "Gateway (for \"Restart NBT\")")), _tGateway, search,
                Theme.Label(L.T("vuoto = lo cerca l'app; dalla 2026.12.14 non serve", "empty = the app searches it; not needed since 2026.12.14"), Theme.Small, Theme.Dim));

            Control content = Grid((_lInstalled, 0), (_cPre, 0), (_relList, 45), (_relNotes, 55), (gw, 0));
            return Page(L.T("Terze parti", "Third party"), Theme.Warn, "Android Auto / CarPlay",
                L.T("Due progetti per l'NBT originale. valinet/nbt-aacp: quello che va avanti, col cavo o senza (chiavetta Wi-Fi o Wi-Fi dell'auto), consigliata l'ultima \"release\". JayJay3071/nbt-android-auto: solo cavo, fermo alla 2026.12.14; su alcune auto le telecamere laterali o dall'alto riavviano la testata. "
                        + "valinet si installa sopra JayJay3071 senza rimuovere niente. L'app scarica lo zip da GitHub, controlla ogni file (SHA-256) e lo installa con la stessa procedura dell'installer ufficiale. Serve un riavvio della testata. La voce di menu richiede la codifica REMOTE_HMI = aktiv in HU_NBT. NBT senza navigatore con schermo piccolo da 6.5\": nessuno ha ancora confermato che funzioni, meglio aspettare.",
                    "Two projects for the original NBT. valinet/nbt-aacp: the one that moves on, with or without the cable (Wi-Fi stick or the car's own Wi-Fi), the latest \"release\" is recommended. JayJay3071/nbt-android-auto: cable only, still at 2026.12.14; on some cars the side or top view cameras restart the head unit. "
                        + "valinet goes on top of JayJay3071 without removing anything. The app downloads the zip from GitHub, checks every file (SHA-256) and installs it with the same procedure as the official installer. A restart of the head unit is needed. The menu entry needs the coding REMOTE_HMI = aktiv in HU_NBT. NBT without navigation, with the small 6.5\" screen: nobody has confirmed yet that it works, better wait."),
                content,
                Act(L.T("Aggiorna elenco", "Refresh list"), () => RunTask(L.T("Elenco delle release", "Release list"), LoadReleases, false)),
                Act(L.T("Installa / aggiorna", "Install / update"), DoInstall, true),
                Act(L.T("Rimuovi", "Uninstall"), DoUninstall),
                Act(L.T("Riavvia NBT", "Restart NBT"), DoRestart),
                Act(L.T("Crediti", "Credits"), ShowCredits));
        }

        // ================================================================== 4. versions and options

        private Panel PageOptions()
        {
            _lSlots = Theme.Label("", Theme.Bold, Theme.Dim);
            var back = Theme.Button(L.T("Torna all'altro slot", "Back to the other slot"));
            back.Click += (s, e) => DoSwitchSlot();
            var slotNote = Note(L.T(
                "Dalla 2026.12.14 la testata tiene due versioni: se quella nuova da' problemi, da qui torni alla precedente.",
                "Since 2026.12.14 the head unit keeps two versions: if the new one gives trouble, go back to the previous one here."));

            _lProfile = Theme.Label("", Theme.Bold, Theme.Dim);
            var profNote = Note(L.T(
                "Per NBT ID3 lente o che si riavviano: 800x480, decoder hardware, niente video in sottofondo, telefono preso solo quando apri la pagina; 30 fps solo dalla 2026.12.28.182. Vale dopo un riavvio.",
                "For NBT ID3 units that are slow or restart: 800x480, hardware decoder, no background video, phone taken only when you open the page; 30 fps only since 2026.12.28.182. Applies after a restart."));
            var applyLp = Theme.Button(L.T("Basso consumo (ID3)", "Low-power profile (ID3)"));
            applyLp.Click += (s, e) => DoApplyLowPower();
            var defLp = Theme.Button(L.T("Predefiniti (720p)", "Defaults (720p)"));
            defLp.Click += (s, e) => DoRestoreDefaults();

            _lOptions = Theme.Label("", Theme.Bold, Theme.Dim);
            var ma = Theme.Button("iPhone 500 mA / 1 A");
            ma.Click += (s, e) => DoIphone500();
            var audio = Theme.Button("Audio F6 / F3");
            audio.Click += (s, e) => DoAudioSource();
            var optNote = Note(L.T(
                "iPhone che si scollega subito (500 mA); indicazioni si' e musica no (F6; software 2013: meglio la 2026.12.27.174 di valinet o dopo).",
                "iPhone that disconnects at once (500 mA); prompts but no music (F6; software of 2013: rather valinet's 2026.12.27.174 or later)."));

            _lKnob = Theme.Label("", Theme.Bold, Theme.Dim);
            var knobFix = Theme.Button(L.T("Ripara controller", "Fix controller"));
            knobFix.Click += (s, e) => DoKnobFix(true);
            var knobUndo = Theme.Button(L.T("Annulla", "Undo"));
            knobUndo.Click += (s, e) => DoKnobFix(false);
            var knobNote = Note(L.T(
                "Se la manopola non fa niente in Android Auto / CarPlay (NBT 2012-2013).",
                "When the controller does nothing in Android Auto / CarPlay (NBT 2012-2013)."));

            _lMusic = Theme.Label("", Theme.Bold, Theme.Dim);
            var musicOn = Theme.Button(L.T("Musica via Bluetooth", "Music over Bluetooth"));
            musicOn.Click += (s, e) => DoBtMusic(true);
            var musicOff = Theme.Button(L.T("Annulla", "Undo"));
            musicOff.Click += (s, e) => DoBtMusic(false);
            var musicNote = Note(L.T(
                "Indicazioni si' e musica no, con F3 e con F6, o software del 2012: musica dal Bluetooth, CarPlay dal cavo.",
                "Prompts but no music, with F3 and with F6, or software of 2012: music over Bluetooth, CarPlay on the cable."));
            _actions.AddRange(new[] { back, applyLp, defLp, ma, audio, knobFix, knobUndo, musicOn, musicOff });

            // side by side, so that the page also fits the smallest window
            profNote.MaximumSize = new Size(410, 0);
            optNote.MaximumSize = new Size(290, 0);
            slotNote.MaximumSize = new Size(410, 0);
            _lSlots.MaximumSize = new Size(410, 0);
            knobNote.MaximumSize = new Size(290, 0);
            _lKnob.MaximumSize = new Size(290, 0);
            musicNote.MaximumSize = new Size(740, 0);
            _lMusic.MaximumSize = new Size(740, 0);
            var columns = new TableLayoutPanel { ColumnCount = 2, RowCount = 3, AutoSize = true, BackColor = Theme.Panel, Margin = new Padding(0) };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
            columns.Controls.Add(Column(Section(L.T("Le due versioni", "The two versions")), slotNote, Row(back), _lSlots), 0, 0);
            columns.Controls.Add(Column(Section(L.T("Controller iDrive", "iDrive controller")), knobNote, Row(knobFix, knobUndo), _lKnob), 1, 0);
            columns.Controls.Add(Column(Section(L.T("Prestazioni", "Performance")), profNote, Row(applyLp, defLp), _lProfile), 0, 1);
            columns.Controls.Add(Column(Section(L.T("Opzioni", "Options")), optNote, Row(ma, audio), _lOptions), 1, 1);
            TableLayoutPanel music = Column(Section(L.T("Musica muta", "No music")), musicNote, Row(musicOn, musicOff), _lMusic);
            columns.Controls.Add(music, 0, 2);
            columns.SetColumnSpan(music, 2);

            Control content = Grid((columns, 0), (new Panel(), 100));
            return Page(null, Theme.Text, L.T("Versioni e opzioni", "Versions and options"),
                L.T("Scrive solo i file di impostazione del pacchetto in NbtAndroidAutoRT, gli stessi del menu iDrive; per il controller e la musica via Bluetooth, righe in boot.sh.", "It only writes the settings files of the package in NbtAndroidAutoRT, the same ones as the iDrive menu; for the controller and music over Bluetooth, lines in boot.sh."),
                content,
                Act(L.T("Rileggi stato", "Read state again"), () => RunTask(L.T("Lettura dello stato", "State"), ReadAaState), true),
                Act(L.T("Riavvia NBT", "Restart NBT"), DoRestart));
        }

        /// <summary>Title, note, buttons and state of one group, one under the other.</summary>
        private static TableLayoutPanel Column(params Control[] rows)
        {
            TableLayoutPanel t = Grid(rows.Select(c => (c, 0f)).ToArray());
            t.AutoSize = true;
            t.Dock = DockStyle.Fill;
            t.Margin = new Padding(0);
            return t;
        }

        private static Label Section(string text)
        {
            Label l = Theme.Label(text, Theme.Bold, Theme.Text);
            l.Margin = new Padding(0, 8, 12, 0);
            return l;
        }

        private GhRelease? SelectedRelease()
        {
            return _relList.SelectedItems.Count > 0 ? _relList.SelectedItems[0].Tag as GhRelease : null;
        }

        private void FillReleaseList()
        {
            if (_relList == null || _relList.IsDisposed)
            {
                return;
            }
            string? keep = SelectedRelease()?.Tag ?? Suggested()?.Tag;
            _relList.BeginUpdate();
            _relList.Items.Clear();
            foreach (GhRelease r in _releases.Where(x => _cPre.Checked || !x.Prerelease))
            {
                var it = new ListViewItem(r.Tag) { Tag = r };
                it.SubItems.Add(r.Published.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
                it.SubItems.Add(r.Prerelease ? "pre-release" : "release");
                it.SubItems.Add(r.Repo);
                _relList.Items.Add(it);
            }
            _relList.EndUpdate();
            ListViewItem? sel = _relList.Items.Cast<ListViewItem>().FirstOrDefault(i => ((GhRelease)i.Tag!).Tag == keep) ?? (_relList.Items.Count > 0 ? _relList.Items[0] : null);
            if (sel != null)
            {
                sel.Selected = true;
            }
        }

        /// <summary>The real way out for software of 2012: BMW's newer software for the same unit (valinet/nbt-aacp README, 30/12/2026).</summary>
        private static string Update2012()
        {
            return L.T("La soluzione vera e' il software BMW piu' recente per la stessa testata: NBT_O16255A per Serie 5, 6 e 7 (F01, F02, F06, F07, F10-F13, F18), NBT_L15184A per Serie 1 e 3 (F20, F21, F30, F31, F35). "
                    + "Lo fa un concessionario BMW o un codificatore con E-Sys, con un alimentatore collegato all'auto: e' un flash vero, se si interrompe la testata puo' morire. Dopo, SSH, codifica e pacchetto possono essere da rifare.",
                "The real solution is BMW's newest software for the same head unit: NBT_O16255A for 5, 6 and 7 Series (F01, F02, F06, F07, F10-F13, F18), NBT_L15184A for 1 and 3 Series (F20, F21, F30, F31, F35). "
                    + "A BMW dealer or a coder with E-Sys does it, with a power supply on the car: it is a real flash, if it breaks off the head unit can be dead. Afterwards SSH, coding and the package may have to be done again.");
        }

        /// <summary>What does not work on software of 2012-2013 with the version about to be installed, and what to do.</summary>
        private static string EarlyWarning(UnitInfo unit, string version)
        {
            if (!unit.EarlySoftware)
            {
                return "";
            }
            string music = unit.WithoutF3
                ? L.T("- Musica: questo software non ha la sorgente F3 e nessuna versione del pacchetto la fa sentire. Ripiego, dopo l'installazione: pagina 4, \"Musica via Bluetooth\". ",
                    "- Music: this software has no source F3 and no version of the package can play it. Workaround, after installing: page 4, \"Music over Bluetooth\". ") + Update2012()
                : AaPackage.MusicFixed2013(version)
                    ? L.T("- Musica: con questa versione si sente sulla sorgente normale F3.", "- Music: this version plays it on the normal source F3.")
                    : L.T("- Musica: con questa versione resta muta. Scegli la 2026.12.27.174 o successiva di valinet (pre-release).",
                        "- Music: silent with this version. Choose valinet's 2026.12.27.174 or later (pre-release).");
            string knob = AaPackage.CompareVersions(version, "2026.12.25.161") >= 0
                ? L.T("- Manopola iDrive: corretta in questa versione.", "- iDrive controller: fixed in this version.")
                : L.T("- Manopola iDrive: se non risponde, pagina 4, \"Ripara controller\".", "- iDrive controller: if it does nothing, page 4, \"Fix controller\".");
            return L.T("ATTENZIONE: software del ", "WARNING: software of ") + unit.SoftwareYear + " (" + unit.NbtVersion + ").\n" + music + "\n" + knob + "\n\n";
        }

        private void DoInstall()
        {
            GhRelease? rel = SelectedRelease();
            if (rel == null)
            {
                Warn(L.T("Scegli una versione dall'elenco (se e' vuoto: \"Aggiorna elenco\").", "Choose a version from the list (if empty: \"Refresh list\")."));
                return;
            }
            string gateway;
            try
            {
                gateway = AaInstaller.CheckedGateway(_tGateway.Text);
            }
            catch (StepException ex)
            {
                Warn(ex.Message);
                return;
            }
            if (_unit != null && _unit.IsEvo)
            {
                Warn(L.T("La testata collegata e' una NBT EVO: questo pacchetto e' solo per l'NBT originale.", "The connected head unit is an NBT EVO: this package is for the original NBT only."));
                return;
            }
            string now = _installed != null ? _installed.Summary() : L.T("non letto", "not read");
            string old = _unit != null ? EarlyWarning(_unit, rel.Tag.TrimStart('v')) : "";
            string risk = AaPackage.RestartRisk(rel.Tag.TrimStart('v'))
                ? L.T("ATTENZIONE: con la 2026.12.30.210 su una X3 F25 la testata si e' riavviata da sola per mancanza di memoria video (un caso). L'autore l'ha corretto nella 2026.12.31.215: installa quella.\n\n",
                    "WARNING: with 2026.12.30.210 the head unit of an X3 F25 restarted by itself for lack of video memory (one case). The author fixed it in 2026.12.31.215: install that one.\n\n")
                : "";
            if (!Confirm(risk + old + L.T("Installo ", "Install ") + rel.Tag + (rel.Prerelease ? " (pre-release)" : "") + L.T(" sulla testata?\n\nOra: ", " on the head unit?\n\nNow: ") + now
                + L.T("\n\nREMOTE_HMI deve essere codificato. TERMINAL_UI invece va lasciato com'e', anche se REMOTE_HMI e' ancora da codificare: non serve, e attivarlo ha lasciato lo schermo nero su piu' auto finche' non e' stata rimessa la vecchia codifica. "
                        + "Un proprietario, dopo averlo attivato con BimmerCode, e' rimasto con la testata ferma in modalita' flash: schermo nero, E-Sys e ISTA non si collegavano. A lui e' bastato \"Restore\" in BimmerCode.",
                    "\n\nREMOTE_HMI has to be coded. Leave TERMINAL_UI as it is, even if REMOTE_HMI still has to be coded: it is not needed, and switching it on left the screen black on several cars until the old coding was put back. "
                        + "One owner, after switching it on with BimmerCode, was left with the head unit stuck in flash mode: black screen, E-Sys and ISTA could not connect. For that owner \"Restore\" in BimmerCode was enough.")
                + L.T("\n\nSoftware di terzi (" + rel.Repo + "). Scrive solo nelle cartelle del pacchetto; si toglie con \"Rimuovi\".",
                    "\n\nThird-party software (" + rel.Repo + "). It writes only in the package folders; \"Uninstall\" removes it.")))
            {
                return;
            }
            RunTask(L.T("Installazione di ", "Install of ") + rel.Tag, () =>
            {
                AaPackage pkg = AaPackage.Download(rel);
                if (!pkg.InstallerKnown && !_settings.ApprovedInstallers.Contains(pkg.InstallerSha256))
                {
                    bool ok = Ui(() => ConfirmWord(L.T("La release ", "Release ") + rel.Tag + L.T(" ha un installer diverso da quelli che questa versione dell'app riproduce (sha256 ", " has an installer that differs from the ones this app version reproduces (sha256 ")
                        + pkg.InstallerSha256.Substring(0, 16) + L.T("...). Potrebbe richiedere passi nuovi che l'app non fa. Leggi le note della release; in dubbio usa l'installer ufficiale della release.",
                            "...). It may need new steps the app does not do. Read the release notes; when in doubt use the release's official installer."),
                        L.T("APPROVA", "APPROVE")));
                    if (!ok)
                    {
                        throw new StepException(L.T("Installer nuovo non approvato: niente e' stato scritto sulla testata.", "New installer not approved: nothing was written to the head unit."));
                    }
                    _settings.ApprovedInstallers.Add(pkg.InstallerSha256);
                    _settings.Save();
                    Log.Write(L.T("Installer approvato dall'utente: ", "Installer approved by the user: ") + pkg.InstallerSha256);
                }
                _installed = AaInstaller.ReadInstalled(_nbt!);
                if (AaInstaller.NeedsUninstallFirst(_installed, pkg))
                {
                    if (_nbt!.Port == DiagNet.PackageSshPort)
                    {
                        throw new StepException(L.T("Sei collegato con l'SSH del pacchetto (porta 8000). Per passare a questa versione va prima rimosso il pacchetto, e con lui sparisce il collegamento: dopo non si potrebbe piu' installare niente. Niente e' stato scritto. Apri prima l'SSH di BMW (pagina 2), poi ripeti.",
                            "You are connected through the package's own SSH (port 8000). This version needs the package removed first, and the connection goes away with it: nothing could be installed afterwards. Nothing was written. Open BMW's SSH first (page 2), then repeat."));
                    }
                    UninstallFirst(pkg, gateway);
                    return;
                }
                if (!pkg.Slots && _installed.Version.Length > 0 && AaPackage.CompareVersions(pkg.Version, _installed.Version) < 0)
                {
                    bool down = Ui(() => Confirm(L.T("Sulla testata c'e' la ", "The head unit has ") + _installed.Version + L.T(", piu' nuova di ", ", newer than ") + pkg.Version
                        + L.T(". Tornare indietro lascia sulla testata i file che la versione vecchia non ha (come fa l'installer ufficiale). Procedo?",
                            ". Going back leaves on the head unit the files the old version does not have (as the official installer does). Go on?")));
                    if (!down)
                    {
                        throw new StepException(L.T("Annullato: niente e' stato scritto.", "Cancelled: nothing was written."));
                    }
                }
                string before = _installed.Version;
                AaInstaller.Install(_nbt!, pkg, gateway);
                _installed = AaInstaller.ReadInstalled(_nbt!);
                _profile = _installed.Installed ? AaInstaller.ReadProfile(_nbt!) : null;
                if (pkg.Permission.Length > 0)
                {
                    Log.Write(Credits(pkg.Permission));
                }
                string tick = pkg.Staged && AaPackage.CompareVersions(before, AaPackage.OldestValinet) < 0
                    ? L.T("\n\nUNA VOLTA SOLA, dopo il riavvio, altrimenti il telefono non parte: tieni premuto BACK, OPTION, Settings, Connections, e spunta il tuo telefono in Wired (cavo) o Wireless.",
                        "\n\nONCE, after the restart, else the phone does not start: hold BACK, OPTION, Settings, Connections, and tick your phone under Wired or Wireless.")
                    : "";
                if (tick.Length > 0)
                {
                    Log.Write(tick.Trim());
                }
                OfferCorrections();
                bool restart = _installed!.ResetTool && Ui(() => Confirm(L.T("Installato. La voce del menu compare solo dopo un riavvio della testata. Riavvio ora con nbt_reset (schermo nero, radio e navigazione via per circa un minuto)?",
                    "Installed. The menu entry appears only after a restart of the head unit. Restart now with nbt_reset (black screen, radio and navigation gone for about a minute)?")
                    + (TwoMinutes().Length > 0 ? "\n\n" + TwoMinutes() : "") + tick));
                if (restart)
                {
                    RestartUnit(gateway);
                }
            });
        }

        /// <summary>
        /// Two settings that do harm with the version on the head unit: 30 fps where the video stops (black screen), and audio
        /// source F6 where F3 plays by now. Asks for each of them and corrects it. true = something was written: restart.
        /// </summary>
        private bool OfferCorrections()
        {
            bool written = false;
            if (_installed == null || !_installed.Installed || _unit == null || _unit.IsEvo)
            {
                return false;
            }
            if (_profile != null && _profile.Fps30Breaks)
            {
                Log.Write(L.T("30 fps attivi con una versione prima della 2026.12.28.182: lo schermo puo' restare nero.", "30 fps set with a version before 2026.12.28.182: the screen can stay black."));
                if (Ui(() => Confirm(L.T("Sulla testata e' attivo il limite a 30 fps (dal profilo \"Basso consumo\" o dal menu iDrive). Con le versioni prima della 2026.12.28.182 il video si ferma all'avvio e lo schermo resta nero.\n\nTolgo i 30 fps? Il resto delle impostazioni non cambia. Vale dopo un riavvio.",
                    "The 30 fps limit is set on the head unit (by the \"Low-power profile\" or the iDrive menu). With versions before 2026.12.28.182 the video stops at the start and the screen stays black.\n\nRemove the 30 fps limit? The other settings stay as they are. It applies after a restart."))))
                {
                    AaInstaller.RemoveFps30(_nbt!);
                    written = true;
                }
            }
            string version = _installed.PendingVersion.Length > 0 ? _installed.PendingVersion : _installed.Version;
            if (_installed.AudioF6 && AaPackage.MusicFixed2013(version) && !_unit.WithoutF3 && _settings.KeepF6Version != version)
            {
                if (Ui(() => Confirm(L.T("La musica usa la sorgente F6, un ripiego. Con la ", "Music uses source F6, a workaround. With ") + version
                    + L.T(" la sorgente normale F3 funziona anche sui software del 2013 e l'audio torna da solo dopo un cambio di sorgente.\n\nTorno a F3? Vale dopo un riavvio. Se la musica resta muta, rimetti F6 da pagina 4.",
                        " the normal source F3 also works with software of 2013, and the sound comes back by itself after a change of source.\n\nBack to F3? It applies after a restart. If music stays silent, set F6 again on page 4."))))
                {
                    AaInstaller.SetAudioF6(_nbt!, false);
                    written = true;
                }
                else
                {
                    _settings.KeepF6Version = version;
                    _settings.Save();
                }
            }
            if (written)
            {
                ReadAaState();
            }
            return written;
        }

        private void ReadAaState()
        {
            _installed = AaInstaller.ReadInstalled(_nbt!);
            _profile = _installed.Installed ? AaInstaller.ReadProfile(_nbt!) : null;
        }

        /// <summary>
        /// A package that must not go on top of the one on the head unit: removes it, sends the restart and says what to do
        /// next. Nothing of the new package is written in this step.
        /// </summary>
        private void UninstallFirst(AaPackage pkg, string gateway)
        {
            if (!Ui(() => Confirm(L.T("Sulla testata c'e' ", "The head unit has ") + _installed!.Summary() + L.T(". La ", ". ") + pkg.Version
                + L.T(" ha file e voce di menu diversi e non va installata sopra.\n\nProcedo cosi': tolgo il pacchetto attuale con le sue impostazioni, poi riavvio la testata. "
                    + "Quando lo schermo e' tornato e l'app e' di nuovo collegata, premi ancora \"Installa / aggiorna\".\n\nTolgo e riavvio ora?",
                    " has other files and another menu entry and must not go on top of it.\n\nThe steps: the present package is removed with its settings, then the head unit restarts. "
                    + "When the screen is back and the app is connected again, press \"Install / update\" once more.\n\nRemove and restart now?"))))
            {
                throw new StepException(L.T("Annullato: niente e' stato scritto ne' tolto.", "Cancelled: nothing was written or removed."));
            }
            string host = _nbt!.Host;
            AaInstaller.Uninstall(_nbt!);
            ReadAaState();
            string next = L.T("Pacchetto vecchio tolto. ", "Old package removed. ");
            try
            {
                AaInstaller.RestartFromPc(host, gateway);
                next += L.T("La testata si riavvia (circa un minuto). Se avevi aperto l'SSH dal cavo ENET si richiude: riaprilo dalla pagina 2.", "The head unit is restarting (about a minute). SSH opened over the ENET cable closes: open it again on page 2.");
            }
            catch (StepException ex)
            {
                Log.Write(ex.Message);
                next += L.T("Il riavvio dal PC non e' riuscito: tieni premuta la manopola di accensione della radio per 30-60 secondi (non funziona su tutte le unita').",
                    "The restart from the PC did not work: hold the radio's power knob for 30-60 seconds (it does not work on every unit).");
            }
            next += L.T("\n\nPoi, con l'app di nuovo collegata, premi \"Installa / aggiorna\" per la ", "\n\nThen, with the app connected again, press \"Install / update\" for ") + pkg.Version + ".";
            Log.Write(next.Replace("\n\n", " "));
            Info(next);
        }

        /// <summary>The 2-minute check of a new slot, in words (empty when the next start has nothing to prove).</summary>
        private string TwoMinutes()
        {
            if (_installed == null || _installed.PendingVersion.Length == 0 && (!_installed.Slots || _installed.SelectedSlot.Proven))
            {
                return "";
            }
            return L.T("PRIMO AVVIO DELLA VERSIONE NUOVA: per 2 minuti lascia il quadro acceso, non chiudere l'auto e non riavviare. "
                    + "In basso sullo schermo un riquadro rosso fa il conto alla rovescia e diventa verde quando ha finito. "
                    + "Se il controllo viene interrotto, quella versione non parte piu' (resta quella nell'altro slot, se c'e') finche' non la installi di nuovo.",
                "FIRST START OF THE NEW VERSION: for 2 minutes leave the ignition on, do not lock the car and do not restart. "
                    + "A red box at the bottom of the screen counts down and turns green when it is done. "
                    + "If the check is cut short, that version is not started again (the one in the other slot is used, if there is one) until you install it once more.");
        }

        /// <summary>Restart, then the 2-minute warning when the next start is the first one of a version.</summary>
        private void RestartUnit(string gateway)
        {
            AaInstaller.Restart(_nbt!, gateway);
            string check = TwoMinutes();
            if (check.Length > 0)
            {
                Log.Write(check);
                Info(check);
            }
        }

        private void DoSwitchSlot()
        {
            if (_installed == null || !_installed.Slots || !_installed.OtherSlot.Present)
            {
                Warn(L.T("Nell'altro slot non c'e' nessuna versione: serve un pacchetto 2026.12.14 o successivo, installato almeno due volte.",
                    "There is no version in the other slot: it needs a package 2026.12.14 or later, installed at least twice."));
                return;
            }
            AaSlot to = _installed.OtherSlot;
            string lose = _nbt != null && _nbt.Port == DiagNet.PackageSshPort && AaPackage.CompareVersions(to.Version, AaPackage.OldestValinet) < 0
                ? L.T("ATTENZIONE: sei collegato con l'SSH del pacchetto (porta 8000) e la versione nell'altro slot non ce l'ha. Dopo il riavvio serve l'SSH di BMW (pagina 2).\n\n",
                    "WARNING: you are connected through the package's own SSH (port 8000) and the version in the other slot does not have it. After the restart BMW's SSH is needed (page 2).\n\n")
                : "";
            if (!TryGateway(out string gateway) || !Confirm(lose + _installed.SlotSummary() + L.T("\n\nUso lo slot ", "\n\nUse slot ") + to.Name + " (" + to.Version
                + L.T(") dal prossimo riavvio? Le impostazioni sono comuni ai due slot e restano.", ") from the next restart? The settings are shared by the two slots and stay.")))
            {
                return;
            }
            RunTask(L.T("Cambio di slot", "Slot change"), () =>
            {
                AaInstaller.SwitchSlot(_nbt!);
                ReadAaState();
                OfferCorrections();
                AskRestart(gateway);
            });
        }

        private void DoKnobFix(bool on)
        {
            if (!RequireInstalled() || !TryGateway(out string gateway))
            {
                return;
            }
            if (!Confirm(on
                ? L.T("Alcune NBT 2012-2013 hanno una versione piu' vecchia del collegamento del controller (4.3) di quella che il pacchetto chiede (4.4). Aggiungo una riga in boot.sh dei due slot (NBT_MOST_MINOR=3), SOLO se il log della testata mostra questo difetto; gli aggiornamenti fatti con questa app la conservano. "
                        + "Confermata da piu' proprietari nei progetti di JayJay3071 e valinet; con questa app non ancora provata in auto. Non risolve la musica muta. Vale dopo un riavvio.\n\nProcedo?",
                    "Some 2012-2013 NBT units have an older version of the controller link (4.3) than the one the package asks for (4.4). I add one line to boot.sh of the two slots (NBT_MOST_MINOR=3), ONLY if the head unit's log shows this fault; updates made with this app keep it. "
                        + "Confirmed by several owners in the projects of JayJay3071 and valinet; not tried in a car with this app yet. It does not solve silent music. It applies after a restart.\n\nGo ahead?")
                : L.T("Tolgo la riga del controller da boot.sh dei due slot? Vale dopo un riavvio.", "Remove the controller line from boot.sh of the two slots? It applies after a restart.")))
            {
                return;
            }
            RunTask(on ? L.T("Riparazione del controller iDrive", "iDrive controller fix") : L.T("Annullamento della riparazione del controller", "Undo of the controller fix"), () =>
            {
                bool written = AaInstaller.SetKnobFix(_nbt!, on);
                ReadAaState();
                if (written)
                {
                    AskRestart(gateway);
                }
            });
        }

        private void DoBtMusic(bool on)
        {
            if (!RequireInstalled() || !TryGateway(out string gateway))
            {
                return;
            }
            string better = on && _unit != null && _unit.WithoutF3 ? _unit.NbtVersion + ": " + Update2012() + "\n\n" : "";
            if (!Confirm(better + (on
                ? L.T("Alcune auto rifiutano la sorgente della musica, sia F3 sia F6 (ERROR 42 nel log): si sentono indicazioni e Siri, la musica no. Aggiungo due righe in boot.sh dei due slot (NBT_BT_AUDIO=0, NBT_PLAY_AUX=0), SOLO se il log della testata mostra F6 rifiutata (F3 per i software del 2012): "
                        + "CarPlay resta sul cavo e la musica passa dal Bluetooth del telefono. Gli aggiornamenti fatti con questa app le conservano.\n\n"
                        + "In iDrive il telefono deve avere Telefono e Audio spuntati nel Bluetooth, e come sorgente in Multimedia va scelto il Bluetooth. Se dopo il collegamento la musica non si sente, scegli un'altra sorgente e poi di nuovo il Bluetooth, oppure sull'iPhone apri il Centro di Controllo e scegli il Bluetooth dell'auto come uscita audio.\n\n"
                        + "E' un ripiego, riferito da un solo proprietario con CarPlay (F31 2013, nbt-android-auto #203); con questa app non ancora provato in auto. Vale dopo un riavvio.\n\nProcedo?",
                    "Some cars refuse the music source, both F3 and F6 (ERROR 42 in the log): prompts and Siri are heard, music is not. I add two lines to boot.sh of the two slots (NBT_BT_AUDIO=0, NBT_PLAY_AUX=0), ONLY if the head unit's log shows F6 refused (F3 for software of 2012): "
                        + "CarPlay stays on the cable and the music goes over the phone's Bluetooth. Updates made with this app keep them.\n\n"
                        + "In iDrive the phone needs Telephone and Audio ticked for Bluetooth, and Bluetooth chosen as the source in Multimedia. If there is no music after connecting, choose another source and then Bluetooth again, or open Control Center on the iPhone and pick the car's Bluetooth as the audio output.\n\n"
                        + "It is a workaround, reported by one owner with CarPlay (F31 2013, nbt-android-auto #203); not tried in a car with this app yet. It applies after a restart.\n\nGo ahead?")
                : L.T("Tolgo le due righe della musica via Bluetooth da boot.sh dei due slot? Vale dopo un riavvio.", "Remove the two music-over-Bluetooth lines from boot.sh of the two slots? It applies after a restart."))))
            {
                return;
            }
            RunTask(on ? L.T("Musica via Bluetooth", "Music over Bluetooth") : L.T("Annullamento della musica via Bluetooth", "Undo of music over Bluetooth"), () =>
            {
                bool written = AaInstaller.SetBtMusic(_nbt!, on, _unit != null && _unit.WithoutF3);
                ReadAaState();
                if (written)
                {
                    AskRestart(gateway);
                }
            });
        }

        private void DoIphone500()
        {
            if (!RequireInstalled())
            {
                return;
            }
            bool on = !_installed!.Iphone500;
            if (!Confirm(on
                ? L.T("CarPlay offre all'iPhone 500 mA invece di 1 A. Serve solo agli iPhone che si scollegano subito dopo il collegamento, piu' volte di fila. L'autore non ha dimostrato che funzioni; l'iPhone si carica piu' lentamente.\n\nAttivo?",
                    "CarPlay offers the iPhone 500 mA instead of 1 A. Only for iPhones that disconnect right after connecting, again and again. The author has not proven that it helps; the iPhone charges more slowly.\n\nSwitch it on?")
                : L.T("Torno al valore predefinito (1 A)?", "Back to the default (1 A)?")))
            {
                return;
            }
            RunTask("iPhone 500 mA / 1 A", () =>
            {
                AaInstaller.SetIphone500(_nbt!, on);
                ReadAaState();
            });
        }

        private void DoAudioSource()
        {
            if (!RequireInstalled() || !TryGateway(out string gateway))
            {
                return;
            }
            bool on = !_installed!.AudioF6;
            string better = !on || _unit == null ? ""
                : _unit.WithoutF3 ? L.T("Il software di quest'auto (" + _unit.NbtVersion + ") e' del 2012: F6 di solito viene rifiutata come F3. Il ripiego e' \"Musica via Bluetooth\", qui sotto nella pagina. ",
                    "This car's software (" + _unit.NbtVersion + ") is of 2012: F6 is usually refused like F3. The workaround is \"Music over Bluetooth\", further down the page. ") + Update2012() + "\n\n"
                : AaPackage.MusicFixed2013(_installed.Version) ? L.T("Con la " + _installed.Version + " F3 funziona sui software dal 2013 in poi: F6 di norma non serve.\n\n",
                    "With " + _installed.Version + " F3 works with software since 2013: F6 is normally not needed.\n\n")
                : _unit.SoftwareYear == 2013 ? L.T("Il software di quest'auto e' del 2013: la soluzione vera e' installare la 2026.12.27.174 o successiva di valinet, che fa sentire la musica con F3.\n\n",
                    "This car's software is of 2013: the real solution is valinet's 2026.12.27.174 or later, which plays music with F3.\n\n")
                : "";
            if (!Confirm(better + (on
                ? L.T("Sorgente audio F6 invece di F3. Serve solo se le indicazioni si sentono e la musica no (confermata da proprietari di X3 F25 2014, F30 e NBT_B13322A). E' un ripiego: con F6 l'audio puo' non tornare da solo dopo il cambio di sorgente. Vale dopo un riavvio della testata.\n\nAttivo?",
                    "Audio source F6 instead of F3. Only when prompts are heard and music is not (confirmed by owners of an X3 F25 2014, an F30 and NBT_B13322A). It is a workaround: with F6 the sound may not come back by itself after a change of source. It applies after a restart of the head unit.\n\nSwitch it on?")
                : L.T("Torno alla sorgente audio predefinita (F3)? Vale dopo un riavvio della testata.", "Back to the default audio source (F3)? It applies after a restart of the head unit."))))
            {
                return;
            }
            RunTask("Audio F6 / F3", () =>
            {
                AaInstaller.SetAudioF6(_nbt!, on);
                ReadAaState();
                AskRestart(gateway);
            });
        }

        private bool RequireInstalled()
        {
            if (_installed != null && _installed.Installed)
            {
                return true;
            }
            Warn(L.T("Android Auto / CarPlay non e' installato: installalo prima (pulsante \"Installa / aggiorna\").",
                "Android Auto / CarPlay is not installed: install it first (\"Install / update\" button)."));
            return false;
        }

        private bool TryGateway(out string gateway)
        {
            gateway = "";
            try
            {
                gateway = AaInstaller.CheckedGateway(_tGateway.Text);
                return true;
            }
            catch (StepException ex)
            {
                Warn(ex.Message);
                return false;
            }
        }

        private void AskRestart(string gateway)
        {
            if (_installed!.ResetTool && Ui(() => Confirm(L.T("Scritto. Vale dopo un riavvio della testata. Riavvio ora (schermo nero, radio e navigazione via per circa un minuto)?",
                "Written. It applies after a restart of the head unit. Restart now (black screen, radio and navigation gone for about a minute)?"))))
            {
                RestartUnit(gateway);
            }
        }

        /// <summary>Connected through the package's own SSH: without the package there is no connection any more.</summary>
        private string Lose8000()
        {
            return _nbt != null && _nbt.Port == DiagNet.PackageSshPort
                ? L.T("ATTENZIONE: sei collegato con l'SSH del pacchetto (porta 8000), che sparisce insieme a lui. Dopo, per reinstallare serve l'SSH di BMW (pagina 2) o la chiavetta USB di valinet.\n\n",
                    "WARNING: you are connected through the package's own SSH (port 8000), which goes away with it. Installing again then needs BMW's SSH (page 2) or valinet's USB stick.\n\n")
                : "";
        }

        private void DoUninstall()
        {
            if (!Confirm(Lose8000() + L.T("Tolgo Android Auto / CarPlay dalla testata? Ferma il servizio e cancella le cartelle del pacchetto (NbtAndroidAutoRT, NbtAndroidAutoUpdate e Plugins/NbtAndroidAuto), nient'altro.",
                "Remove Android Auto / CarPlay from the head unit? It stops the service and deletes the package folders (NbtAndroidAutoRT, NbtAndroidAutoUpdate and Plugins/NbtAndroidAuto), nothing else.")))
            {
                return;
            }
            RunTask(L.T("Rimozione", "Uninstall"), () =>
            {
                AaInstaller.Uninstall(_nbt!);
                _installed = AaInstaller.ReadInstalled(_nbt!);
                _profile = null;
            });
        }

        private void DoRestart()
        {
            string gateway;
            try
            {
                gateway = AaInstaller.CheckedGateway(_tGateway.Text);
            }
            catch (StepException ex)
            {
                Warn(ex.Message);
                return;
            }
            if (!Confirm(L.T("Riavvio la testata ora? Usa nbt_reset del pacchetto (UDS 11 01, prima una prova a vuoto) o, se manca, questo PC tramite il gateway. Schermo nero, radio e navigazione via per circa un minuto. Mai /sbin/shutdown.",
                "Restart the head unit now? It uses nbt_reset of the package (UDS 11 01, a dry run first) or, if missing, this PC through the gateway. Black screen, radio and navigation gone for about a minute. Never /sbin/shutdown.")))
            {
                return;
            }
            RunTask(L.T("Riavvio della testata", "Head unit restart"), () => RestartUnit(gateway));
        }

        private void DoApplyLowPower()
        {
            if (_installed == null || !_installed.Installed)
            {
                Warn(L.T("Android Auto / CarPlay non e' installato: installalo prima (pulsante \"Installa / aggiorna\").",
                    "Android Auto / CarPlay is not installed: install it first (\"Install / update\" button)."));
                return;
            }
            string gateway;
            try
            {
                gateway = AaInstaller.CheckedGateway(_tGateway.Text);
            }
            catch (StepException ex)
            {
                Warn(ex.Message);
                return;
            }
            if (!Confirm(L.T("Scrivo il profilo basso consumo (ID3), per Android Auto e CarPlay: 30 fps (solo se tutte le versioni sulla testata sono dalla 2026.12.28.182 in poi, altrimenti restano 60: a 30 lo schermo puo' restare nero), immagine 800x480, decoder hardware dell'auto, niente video in sottofondo, e telefono preso solo quando apri la pagina (niente connessione automatica). Tocca solo i file-marcatore in NbtAndroidAutoRT. Vale dopo un riavvio della testata.",
                "Write the low-power profile (ID3), for Android Auto and CarPlay: 30 fps (only when every version on the head unit is 2026.12.28.182 or later, else it stays at 60: at 30 the screen can stay black), 800x480 picture, the car's hardware decoder, no background video, and the phone taken only when you open the page (no auto-connect). It only touches the marker files in NbtAndroidAutoRT. It applies after a restart of the head unit.")))
            {
                return;
            }
            RunTask(L.T("Profilo basso consumo", "Low-power profile"), () =>
            {
                AaInstaller.ApplyLowPower(_nbt!);
                _profile = AaInstaller.ReadProfile(_nbt!);
                bool restart = _installed!.ResetTool && Ui(() => Confirm(L.T("Scritto. Vale dopo un riavvio della testata. Riavvio ora con nbt_reset (schermo nero, radio e navigazione via per circa un minuto)?",
                    "Written. It applies after a restart of the head unit. Restart now with nbt_reset (black screen, radio and navigation gone for about a minute)?")));
                if (restart)
                {
                    RestartUnit(gateway);
                }
            });
        }

        private void DoRestoreDefaults()
        {
            if (_installed == null || !_installed.Installed)
            {
                Warn(L.T("Android Auto / CarPlay non e' installato.", "Android Auto / CarPlay is not installed."));
                return;
            }
            string gateway;
            try
            {
                gateway = AaInstaller.CheckedGateway(_tGateway.Text);
            }
            catch (StepException ex)
            {
                Warn(ex.Message);
                return;
            }
            if (!Confirm(L.T("Riporto i valori predefiniti: 60 fps, immagine 1280x720, niente video in sottofondo, connessione automatica del telefono. Il tipo di decoder (hardware o software) resta com'e'. Vale dopo un riavvio della testata.",
                "Restore the defaults: 60 fps, 1280x720 picture, no background video, phone auto-connect on. The decoder type (hardware or software) is left as it is. It applies after a restart of the head unit.")))
            {
                return;
            }
            RunTask(L.T("Valori predefiniti", "Defaults"), () =>
            {
                AaInstaller.RestoreDefaults(_nbt!);
                _profile = AaInstaller.ReadProfile(_nbt!);
                bool restart = _installed!.ResetTool && Ui(() => Confirm(L.T("Scritto. Vale dopo un riavvio della testata. Riavvio ora con nbt_reset (schermo nero, radio e navigazione via per circa un minuto)?",
                    "Written. It applies after a restart of the head unit. Restart now with nbt_reset (black screen, radio and navigation gone for about a minute)?")));
                if (restart)
                {
                    RestartUnit(gateway);
                }
            });
        }

        private static string Credits(string permission)
        {
            return "Android Auto / CarPlay: valinet and contributors, https://github.com/valinet/nbt-aacp, and JayJay3071, https://github.com/JayJay3071/nbt-android-auto (PolyForm Noncommercial 1.0.0 / GPL-3.0-only)\n"
                + "Sharp picture and hardware decoding (nbt_decoder), CarPlay (nbt_carplay) and the head unit reset (nbt_reset): Copyright (c) 2026 Valentin Radu <valentin.radu@valinet.ro>, https://github.com/valinet/nbt-android-auto\n"
                + "Android Auto core and controller code: NBT-AAD, Copyright (c) 2026 nanaisu, https://github.com/Sq00ky/Supra-iDrive6-Android-Auto\n"
                + (permission.Length > 0 ? "\nRequired Notice: Copyright (c) 2026 Valentin Radu <valentin.radu@valinet.ro>\n\n" + permission.Trim() + "\n" : "")
                + L.T("Questa app non contiene ne' ridistribuisce i loro programmi: li scarica da GitHub sul PC di chi la usa.",
                    "This app does not contain or redistribute their programs: it downloads them from GitHub onto the user's PC.");
        }

        private void ShowCredits()
        {
            GhRelease? rel = SelectedRelease();
            RunTask(L.T("Crediti", "Credits"), () =>
            {
                string permission = "";
                if (rel != null)
                {
                    try
                    {
                        permission = AaPackage.Download(rel).Permission;
                    }
                    catch (StepException ex)
                    {
                        Log.Write(ex.Message);
                    }
                }
                Log.Write(Credits(permission));
            }, false);
        }

        // ================================================================== 5. diagnostics

        private Panel PageDiag()
        {
            _lDiag = Theme.Label(L.T("Nessun file salvato in questa sessione.", "No file saved in this session."), Theme.Body, Theme.Dim);
            _lDiag.MaximumSize = new Size(880, 0);
            var what = Note(L.T(
                "Due zip con gli stessi file: \"complete\" con tutto, da mandare in privato, e \"public\" senza telaio, numeri di telefono, nomi, vie, reti Wi-Fi e posizioni, da allegare in pubblico (toglie solo i tipi noti, elencati in privacy.txt: dagli un'occhiata prima di pubblicarlo). Contengono: versioni e orologio della testata (versions.txt), i log del pacchetto (logs, logs.prev, snapshots di NbtAndroidAutoRT), i log in /fs/ram3 (tutte le sessioni dall'accensione, switch.log), i rapporti di blocco e riavvio della testata (/var/dump), l'ultimo blocco grafico, l'uso della CPU (cpu.txt), gateway, versioni dei due slot, vid.dpi, sessions.log, il log di sistema, le tabelle multimediali dell'auto (media.txt: servono agli autori per la musica muta), un riepilogo (uname, cartelle, processi) e il log completo di questa app. Se il collegamento cade restano i file raccolti fino a quel momento. Sulla testata legge soltanto.",
                "Two zips with the same files: \"complete\" with everything, to send privately, and \"public\" without VIN, telephone numbers, names, streets, Wi-Fi networks and positions, to attach in public (only known kinds are removed, listed in privacy.txt: look through it before posting). They hold: versions and clock of the head unit (versions.txt), the package logs (logs, logs.prev, snapshots of NbtAndroidAutoRT), the logs in /fs/ram3 (every session since the start, switch.log), the head unit's crash and restart reports (/var/dump), the last graphics freeze, the CPU use (cpu.txt), gateway, versions of the two slots, vid.dpi, sessions.log, the system log, the car's media tables (media.txt: the authors need them for silent music), an overview (uname, folders, processes) and the complete log of this app. If the connection drops, the files collected until then are kept. It only reads on the head unit."));
            _cbEmergency = Theme.Combo();
            _cbEmergency.Width = 260;
            var refresh = Theme.Button(L.T("Aggiorna", "Refresh"));
            refresh.Click += (s, e) => FillDrives();
            var prepare = Theme.Button(L.T("Prepara chiavetta d'emergenza", "Prepare emergency stick"));
            prepare.Click += (s, e) => DoEmergencyStick();
            _actions.Add(prepare);
            FillDrives();
            var stickNote = Note(L.T(
                "Per quando la testata si riavvia di continuo o iDrive non parte bene dopo l'installazione. Spegne Android Auto / CarPlay senza PC e senza SSH: l'app scrive il file " + SshUnlock.EmergencyFile + " su una chiavetta FAT32 (il resto della chiavetta non viene toccato). "
                    + "In auto: scollega il telefono, metti la chiavetta nella USB e riavvia la testata. Finche' la chiavetta e' inserita il pacchetto non parte; toglila e riavvia, e tutto torna come prima. Vale dalla 2026.12.14. "
                    + "Funzione dei due pacchetti: gli autori non l'hanno ancora provata in auto, noi nemmeno. Preparala prima di installare.",
                "For when the head unit keeps restarting or iDrive does not come up properly after installing. It switches Android Auto / CarPlay off without a PC and without SSH: the app writes the file " + SshUnlock.EmergencyFile + " to a FAT32 stick (nothing else on the stick is touched). "
                    + "In the car: unplug the phone, put the stick in the USB port and restart the head unit. While the stick is in, the package does not start; take it out and restart, and everything is as before. Since 2026.12.14. "
                    + "A function of both packages: their authors have not tried it in a car yet, nor have we. Prepare it before installing."));
            Control content = Grid((what, 0), (_lDiag, 0), (Section(L.T("Chiavetta d'emergenza", "Emergency stick")), 0), (stickNote, 0), (Row(_cbEmergency, refresh, prepare), 0), (new Panel(), 100));
            return Page(null, Theme.Text, L.T("Diagnostica", "Diagnostics"),
                L.T("Zip per le segnalazioni (a valinet o JayJay3071 per il pacchetto, a DeathWalkeR per l'app).", "Zips for reports (to valinet or JayJay3071 for the package, to DeathWalkeR for the app)."),
                content,
                Act(L.T("Salva diagnostica", "Save diagnostics"), () => RunTask(L.T("Diagnostica", "Diagnostics"), () =>
                {
                    (string complete, string cleaned, int missing) = AaInstaller.SaveLogs(_nbt!);
                    Ui(() => _lDiag.Text = (missing > 0 ? L.T("PARZIALE (vedi missing.txt). ", "PARTIAL (see missing.txt). ") : "")
                        + L.T("Completo: ", "Complete: ") + complete + "\r\n" + L.T("Da pubblicare: ", "To post: ") + cleaned);
                    if (missing > 0)
                    {
                        Ui(() =>
                        {
                            Warn(L.T("Diagnostica salvata solo in parte: mancano " + missing + " voci, elencate in missing.txt dentro gli zip. I file raccolti si possono gia' mandare. Per averli tutti controlla cavo e quadro acceso, collegati di nuovo e ripeti, prima di riavviare la testata: molti log stanno in memoria e il riavvio li cancella.",
                                "Diagnostics saved only in part: " + missing + " entries are missing, listed in missing.txt inside the zips. The files collected can already be sent. To get them all check the cable and the ignition, connect again and repeat, before restarting the head unit: many logs are in memory and a restart deletes them."));
                            return true;
                        });
                    }
                }), true),
                Act(L.T("Apri cartella", "Open folder"), () => OpenFolder(AppPaths.Diagnostics)));
        }

        // ================================================================== state of the pages

        private void UpdatePageState()
        {
            if (_lPorts != null && !_lPorts.IsDisposed)
            {
                _lPorts.Text = "SSH 22: " + (_port22 ? L.T("aperta", "open") : L.T("chiusa", "closed"))
                    + "   |   SSH 31: " + (_port31 ? L.T("aperta (chiavetta inserita)", "open (stick in)") : L.T("chiusa", "closed"))
                    + (_port8000 ? L.T("   |   SSH 8000: aperta (pacchetto)", "   |   SSH 8000: open (package)") : "")
                    + (_nbt != null && _nbt.Connected ? L.T("   |   collegato sulla ", "   |   connected on port ") + _nbt.Port : "");
                _lPorts.ForeColor = _port22 ? Theme.Good : _port31 || _port8000 ? Theme.Warn : Theme.Dim;
            }
            if (_lInstalled != null && !_lInstalled.IsDisposed)
            {
                _lInstalled.Text = L.T("Sulla testata: ", "On the head unit: ") + (_installed != null ? _installed.Summary()
                    + (_installed.Gateway.Length > 0 ? "   |   gateway " + _installed.Gateway : "") : L.T("non letto (collega la testata)", "not read (connect the head unit)"));
                string load = _installed != null ? _installed.LoadText() : "";
                _lInstalled.Text += load.Length > 0 ? "\r\n" + load : "";
                _lInstalled.ForeColor = load.Length > 0 ? Theme.Warn : _installed != null && _installed.Installed ? Theme.Good : Theme.Dim;
            }
            if (_lSlots != null && !_lSlots.IsDisposed)
            {
                _lSlots.Text = _installed != null && _installed.Slots ? _installed.SlotSummary()
                    : _installed != null && _installed.Installed ? L.T("Una sola versione sulla testata: ", "One version only on the head unit: ") + _installed.Summary()
                    : L.T("Non letto (installa e collega la testata)", "Not read (install and connect the head unit)");
            }
            if (_lOptions != null && !_lOptions.IsDisposed)
            {
                _lOptions.Text = _installed != null && _installed.Installed
                    ? L.T("Ora: iPhone ", "Now: iPhone ") + (_installed.Iphone500 ? "500 mA" : L.T("1 A (predefinito)", "1 A (default)"))
                        + ", audio " + (_installed.AudioF6 ? "F6" : L.T("F3 (predefinito)", "F3 (default)"))
                    : L.T("Non letto (installa e collega la testata)", "Not read (install and connect the head unit)");
            }
            if (_lMusic != null && !_lMusic.IsDisposed)
            {
                bool slots = _installed != null && _installed.Installed && _installed.Slots;
                _lMusic.Text = slots ? L.T("Ora: ", "Now: ") + _installed!.MusicText() : L.T("Non letto (serve la 2026.12.14 o successiva)", "Not read (2026.12.14 or later is needed)");
                _lMusic.ForeColor = slots && _installed!.Music == MusicSource.Refused && !_installed.BtMusic ? Theme.Warn : Theme.Dim;
            }
            if (_lKnob != null && !_lKnob.IsDisposed)
            {
                bool slots = _installed != null && _installed.Installed && _installed.Slots;
                _lKnob.Text = slots ? L.T("Ora: ", "Now: ") + _installed!.KnobText() : L.T("Non letto (serve la 2026.12.14 o successiva)", "Not read (2026.12.14 or later is needed)");
                _lKnob.ForeColor = slots && _installed!.Knob == KnobLink.NeedsFix ? Theme.Warn : Theme.Dim;
            }
            if (_lProfile != null && !_lProfile.IsDisposed)
            {
                if (_installed != null && _installed.Installed && _profile != null)
                {
                    _lProfile.Text = L.T("Video: ", "Video: ") + _profile.Summary();
                    _lProfile.ForeColor = _profile.Fps30Breaks ? Theme.Warn : _profile.LowPower ? Theme.Good : Theme.Dim;
                }
                else
                {
                    _lProfile.Text = L.T("Video: non letto (installa e collega la testata)", "Video: not read (install and connect the head unit)");
                    _lProfile.ForeColor = Theme.Dim;
                }
            }
        }
    }
}
