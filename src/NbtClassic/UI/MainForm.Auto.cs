using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using NbtClassic.Core;

namespace NbtClassic.UI
{
    /// <summary>
    /// Automatic connection: every few seconds, while nothing else is running and no unit is connected, the app looks
    /// for a 169.254.x.x adapter, tries SSH port 22 and then 31 (USB stick in) on the address of page 1 and on
    /// 169.254.199.99, and connects with the password of page 1. Read-only checks until the real connection, which is
    /// the same as the "Connect" button. It never touches what the user is typing.
    /// </summary>
    public partial class MainForm
    {
        private const int AutoIntervalMs = 4000;
        private const int AutoPortTimeoutMs = 400;
        private const int AutoRetrySeconds = 30;

        private System.Windows.Forms.Timer? _autoTimer;
        /// <summary>Off after a manual disconnection or a refused password; on again with "Connect" or a new cable link.</summary>
        private volatile bool _autoOff;
        private volatile bool _autoProbing;
        private bool _autoHadLink;
        private bool _autoClosedLogged;
        /// <summary>After an automatic attempt the next one waits: a unit that refuses does not fill the log.</summary>
        private DateTime _autoRetryAt = DateTime.MinValue;

        private void StartAutoConnect()
        {
            _autoTimer = new System.Windows.Forms.Timer { Interval = AutoIntervalMs };
            _autoTimer.Tick += (s, e) => AutoConnectTick();
            _autoTimer.Start();
        }

        private void AutoConnectTick()
        {
            if (_busy || _autoProbing || (_nbt != null && _nbt.Connected) || DateTime.Now < _autoRetryAt)
            {
                return;
            }
            // the user is writing the address or the password: wait
            if (_tHost == null || _tPassword == null || LoginFocused() || _tPassword.Text.Length == 0)
            {
                return;
            }
            string configured = _tHost.Text.Trim();
            _autoProbing = true;
            Task.Run(() =>
            {
                try
                {
                    AutoProbe(configured);
                }
                catch (Exception ex)
                {
                    Log.Write(L.T("Collegamento automatico: ", "Automatic connection: ") + ex.Message);
                }
                finally
                {
                    _autoProbing = false;
                }
            });
        }

        /// <summary>The user is writing in one of the fields of page 1.</summary>
        private bool LoginFocused()
        {
            return _tHost.Focused || _tPassword.Focused || _tUser8000.Focused || _tPassword8000.Focused;
        }

        private void AutoProbe(string configured)
        {
            List<IPAddress> ll = DiagNet.LinkLocalAddresses();
            if (ll.Count == 0)
            {
                if (_autoHadLink)
                {
                    // cable unplugged: a new link starts from scratch, automatic connection on again
                    _autoHadLink = false;
                    _autoOff = false;
                    _autoClosedLogged = false;
                    _disc = null;
                    _port22 = false;
                    _port31 = false;
                    _port8000 = false;
                    RefreshState();
                }
                return;
            }
            if (!_autoHadLink)
            {
                _autoHadLink = true;
                _autoOff = false;
                Log.Write(L.T("Collegamento automatico: scheda 169.254 presente (", "Automatic connection: 169.254 adapter present (") + string.Join(", ", ll)
                    + L.T("), cerco la testata", "), looking for the head unit"));
                RefreshState();
            }
            if (_autoOff)
            {
                return;
            }
            SshEndpoint? ep = DiagNet.FindSsh(configured, AutoPortTimeoutMs);
            if (ep == null)
            {
                if (!_autoClosedLogged)
                {
                    _autoClosedLogged = true;
                    Log.Write(L.T("Collegamento automatico: porte SSH 22, 31 e 8000 chiuse (vedi la pagina 2); continuo a controllare", "Automatic connection: SSH ports 22, 31 and 8000 closed (see page 2); still checking"));
                }
                return;
            }
            _autoClosedLogged = false;
            BeginInvoke(new Action(() =>
            {
                if (_autoOff || _busy || (_nbt != null && _nbt.Connected) || LoginFocused())
                {
                    return;
                }
                Log.Write(L.T("Collegamento automatico: porta SSH aperta su ", "Automatic connection: SSH port open on ") + ep);
                _autoRetryAt = DateTime.Now.AddSeconds(AutoRetrySeconds);
                ConnectTo(true);
            }));
        }
    }
}
