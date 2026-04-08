using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace NotifSpy
{
    public class TrayApp : ApplicationContext
    {
        private readonly NotifyIcon _trayIcon;
        private readonly ToolStripMenuItem _toggleItem;
        private UserNotificationListener? _listener;
        private bool _isActive = false;
        private NotifLogForm? _logForm;
        private readonly Icon _iconActive;
        private readonly Icon _iconInactive;

        // ── Win32 pour manipuler les fenêtres ────────────────────────────────────
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        [DllImport("user32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("user32.dll")] static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, int dwExtraInfo);

        // Pour fermer les notifications toast (centre de notifications)
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        const uint WM_CLOSE = 0x0010;
        const int SW_RESTORE = 9;
        const uint KEYEVENTF_KEYUP = 0x0002;

        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        public TrayApp()
        {
            _iconActive = CreateDotIcon(Color.FromArgb(50, 205, 100));
            _iconInactive = CreateDotIcon(Color.FromArgb(110, 110, 120));

            _toggleItem = new ToolStripMenuItem("▶  Activer le monitoring")
            {
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
            _toggleItem.Click += OnToggle;

            // "Voir le journal" ouvre la popup à la demande
            var showLogItem = new ToolStripMenuItem("📋  Voir le journal");
            showLogItem.Click += (_, _) => ShowLog();

            var quitItem = new ToolStripMenuItem("✕  Quitter");
            quitItem.Click += (_, _) => ExitApp();

            var menu = new ContextMenuStrip();
            menu.Items.Add(_toggleItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(showLogItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(quitItem);

            _trayIcon = new NotifyIcon
            {
                Icon = _iconInactive,
                Text = "NotifSpy — Inactif",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += (_, _) => OnToggle(null, EventArgs.Empty);
        }

        // ─── Toggle ON / OFF ──────────────────────────────────────────────────────


        private async void OnToggle(object? sender, EventArgs e)
        {
            if (_isActive) { StopMonitoring(); return; }

            var tcs = new TaskCompletionSource<bool>();
            var thread = new System.Threading.Thread(async () =>
            {
                try
                {
                    await StartMonitoringAsync();
                    tcs.SetResult(true);
                }
                catch (COMException ex)
                {
                    tcs.SetException(ex);
                    MessageBox.Show(
                        $"Erreur COM : 0x{ex.HResult:X8}\n{ex.Message}",
                        "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                catch (Exception ex)
                {
                    tcs.SetException(ex);
                }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();

            try { await tcs.Task; }
            catch { }
        }


        private async Task StartMonitoringAsync()
        {
            try
            {
                _listener = UserNotificationListener.Current;
                var status = await _listener.RequestAccessAsync();

                if (status != UserNotificationListenerAccessStatus.Allowed)
                {
                    MessageBox.Show(
                        "Permission refusée.\n\nParamètres → Système → Notifications\n→ Autorisez NotifSpy.",
                        "Accès aux notifications", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                _listener.NotificationChanged += OnNotificationChanged;

                var existing = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
                foreach (var notif in existing)
                    DispatchNotification(notif, isExisting: true);

                _isActive = true;
                _trayIcon.Icon = _iconActive;
                _trayIcon.Text = "NotifSpy — Actif 🟢";
                _toggleItem.Text = "⏹  Désactiver le monitoring";
                _trayIcon.ShowBalloonTip(2000, "NotifSpy", "Surveillance active.", ToolTipIcon.Info);
            }
            catch (COMException ex)
            {
                MessageBox.Show(
                    $"Erreur COM : {ex.Message}\n\nCode : 0x{ex.HResult:X8}\n\n" +
                    "Causes possibles :\n" +
                    "- L'app n'est pas installee via MSIX\n" +
                    "- Windows a bloque l'acces aux notifications\n" +
                    "- Redemarrez l'application",
                    "Erreur d'initialisation", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void StopMonitoring()
        {
            if (_listener != null)
                _listener.NotificationChanged -= OnNotificationChanged;

            _isActive = false;
            _trayIcon.Icon = _iconInactive;
            _trayIcon.Text = "NotifSpy — Inactif";
            _toggleItem.Text = "▶  Activer le monitoring";

            if (_logForm != null && !_logForm.IsDisposed)
                _logForm.AddSystemMessage("⏹ Monitoring arrêté.");
        }

        // ─── Réception notification ───────────────────────────────────────────────

        private async void OnNotificationChanged(UserNotificationListener sender,
                                                  UserNotificationChangedEventArgs args)
        {
            if (args.ChangeKind != UserNotificationChangedKind.Added) return;

            try
            {
                var all = await sender.GetNotificationsAsync(NotificationKinds.Toast);
                foreach (var notif in all)
                {
                    if (notif.Id == args.UserNotificationId)
                    {
                        DispatchNotification(notif, isExisting: false);
                        return;
                    }
                }
            }
            catch { }
        }

        // ─── Traitement d'une notification ────────────────────────────────────────

        private void DispatchNotification(UserNotification notif, bool isExisting)
        {
            try
            {
                var app = notif.AppInfo?.DisplayInfo?.DisplayName ?? "App inconnue";
                var binding = notif.Notification.Visual
                                   .GetBinding(KnownNotificationBindings.ToastGeneric);
                if (binding == null) return;

                string title = "", body = "";
                var texts = binding.GetTextElements();
                for (int i = 0; i < texts.Count; i++)
                {
                    if (i == 0) title = texts[i].Text;
                    else if (i == 1) body = texts[i].Text;
                }

                if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body)) return;

                var entry = new NotifEntry
                {
                    Timestamp = DateTime.Now,
                    App = app,
                    Title = title,
                    Body = body,
                    IsExisting = isExisting,
                    NotifId = notif.Id
                };

                // Poster sur le thread UI
                PostToUI(() =>
                {
                    // Ajouter au journal si ouvert, sinon juste loguer en mémoire
                    if (_logForm != null && !_logForm.IsDisposed)
                        _logForm.AddEntry(entry);

                    // ── Logique Dofus ────────────────────────────────────────────
                    if (IsDofusNotification(app, title, body))
                        HandleDofusNotification(entry, notif.Id);
                });
            }
            catch { }
        }

        // ─── Logique Dofus ────────────────────────────────────────────────────────

        /// <summary>
        /// Détecte si la notification vient de Dofus.
        /// </summary>
        private static bool IsDofusNotification(string app, string title, string body)
        {
            var combined = $"{app} {title} {body}".ToLowerInvariant();
            return app.Contains("Dofus", StringComparison.OrdinalIgnoreCase)
                || combined.Contains("dofus");
        }

        /// <summary>
        /// 1. TOUJOURS : ferme le toast immédiatement
        /// 2. SEULEMENT si le texte contient "c'est à X de jouer" : focus la fenêtre Dofus du perso
        /// </summary>
        private void HandleDofusNotification(NotifEntry entry, uint notifId)
        {
            // 1. Toujours supprimer le toast — sans délai
            DismissToastNotification(notifId);

            // 2. Focus uniquement si c'est le tour du perso
            string? charName = ExtractTurnName(entry.Title, entry.Body);
            if (charName != null)
                FocusDofusWindow(charName);

        }

        /// <summary>
        /// Cherche le pattern "c'est à X de jouer" dans titre ou corps.
        /// Retourne le nom du personnage si trouvé, null sinon.
        /// </summary>
        private static string? ExtractTurnName(string title, string body)
        {
            foreach (var text in new[] { title, body })
            {
                if (string.IsNullOrEmpty(text)) continue;

                // Normaliser les apostrophes typographiques
                var normalized = text
                    .Replace("\u2019", "'")
                    .Replace("\u02BC", "'");

                var lower = normalized.ToLowerInvariant();
                var prefix = "c'est à ";
                var suffix = " de jouer";

                int start = lower.IndexOf(prefix, StringComparison.Ordinal);
                if (start < 0) continue;

                int nameStart = start + prefix.Length;
                int end = lower.IndexOf(suffix, nameStart, StringComparison.Ordinal);
                if (end < 0) continue;

                var name = normalized[nameStart..end].Trim();
                if (!string.IsNullOrEmpty(name))
                    return name;
            }

            return null; // Pas ce pattern → pas de focus
        }

        /// <summary>
        /// Ferme le popup toast en bas à droite via l'API UserNotificationListener.
        /// </summary>
        private void DismissToastNotification(uint notifId)
        {


            const int maxAttempts = 3;
            int attempt = 0;

            try
            {
                while (attempt < maxAttempts)
                {
                    attempt++;

                    // Supprime la notif
                    _listener?.RemoveNotification(notifId);

                    // Petit délai pour laisser Windows traiter
                    Thread.Sleep(100);

                    // Vérifie si elle existe encore
                    var notif = _listener?.GetNotification(notifId);

                    if (notif == null)
                    {
                        Console.WriteLine($"Notif supprimée (tentative {attempt})");
                        return;
                    }

                    Console.WriteLine($"Notif encore présente, retry {attempt}...");
                }

                Console.WriteLine("Impossible de supprimer la notif après plusieurs tentatives");

                // Suppression immédiate, sans délai
                _listener?.RemoveNotification(notifId);
            }
            catch(Exception e) {

                Console.WriteLine($"{e}aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa");
                var test = e.Message;
                var test2 = e;

            }
        }

        /// <summary>
        /// Cherche une fenêtre dont le titre contient "Dofus" et optionnellement le nom du perso,
        /// puis met le focus dessus.
        /// </summary>
        /// <summary>
        /// Lance le script AHK focus.ahk avec AutoHotkey64.exe pour mettre le focus
        /// sur la fenêtre Dofus — AHK bypasse les restrictions UIPI de Windows.
        /// </summary>
        private static void FocusDofusWindow(string? charName)
        {
            // Chemin vers AutoHotkey64.exe
            string ahkExe = @"C:\Program Files\AutoHotkey\v2\AutoHotkey64.exe";
            if (!File.Exists(ahkExe))
            {
                // Fallback 32 bits
                ahkExe = @"C:\Program Files\AutoHotkey\v2\AutoHotkey32.exe";
                if (!File.Exists(ahkExe)) return; // AHK pas installé
            }

            // Chemin vers focus.ahk — dans le même dossier que l'exe
            string ahkScript = Path.Combine(
                AppContext.BaseDirectory, "focus.ahk");

            if (!File.Exists(ahkScript)) return;

            // Lancer AHK avec le nom du perso en argument
            Process.Start(new ProcessStartInfo
            {
                FileName = ahkExe,
                Arguments = string.Format("\"{0}\" \"{1}\"", ahkScript, charName ?? ""),
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden,
                CreateNoWindow = true
            });
        }

        // ─── Journal (ouvert uniquement à la demande) ─────────────────────────────

        public void ShowLog()
        {
            if (_logForm == null || _logForm.IsDisposed)
                _logForm = new NotifLogForm();

            _logForm.Show();
            _logForm.BringToFront();
        }

        // ─── Helpers ──────────────────────────────────────────────────────────────

        private static void PostToUI(Action action)
        {
            if (Application.OpenForms.Count > 0 && Application.OpenForms[0] is { } f)
                f.BeginInvoke(action);
            else
                action();
        }

        private static Icon CreateDotIcon(Color color)
        {
            using var bmp = new Bitmap(16, 16);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            g.FillEllipse(new SolidBrush(Color.FromArgb(28, 28, 35)), 0, 0, 15, 15);
            g.FillEllipse(new SolidBrush(color), 2, 2, 11, 11);
            g.FillEllipse(new SolidBrush(Color.FromArgb(70, 255, 255, 255)), 4, 3, 5, 4);
            return Icon.FromHandle(bmp.GetHicon());
        }

        private void ExitApp()
        {
            StopMonitoring();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _logForm?.Close();
            Application.Exit();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _trayIcon.Dispose(); _iconActive.Dispose(); _iconInactive.Dispose(); }
            base.Dispose(disposing);
        }
    }

    public class NotifEntry
    {
        public DateTime Timestamp { get; set; }
        public string App { get; set; } = "";
        public string Title { get; set; } = "";
        public string Body { get; set; } = "";
        public bool IsExisting { get; set; }
        public uint NotifId { get; set; }
    }
}
