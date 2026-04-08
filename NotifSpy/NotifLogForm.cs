using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace NotifSpy
{
    /// <summary>
    /// Fenêtre popup qui affiche en temps réel les notifications Windows capturées.
    /// Design sombre, épuré, style terminal/monitor.
    /// </summary>
    public class NotifLogForm : Form
    {
        private readonly FlowLayoutPanel _feed;
        private readonly Label _statusLabel;
        private readonly Label _countLabel;
        private int _count = 0;

        // Palette
        private static readonly Color BgDark      = Color.FromArgb(13, 13, 18);
        private static readonly Color BgPanel     = Color.FromArgb(22, 22, 30);
        private static readonly Color BgCard      = Color.FromArgb(30, 32, 42);
        private static readonly Color AccentGreen = Color.FromArgb(50, 205, 100);
        private static readonly Color AccentBlue  = Color.FromArgb(80, 160, 255);
        private static readonly Color TextMain    = Color.FromArgb(230, 230, 240);
        private static readonly Color TextSub     = Color.FromArgb(140, 145, 165);
        private static readonly Color Border      = Color.FromArgb(45, 48, 65);

        public NotifLogForm()
        {
            // ── Fenêtre ──────────────────────────────────────────────────────────
            Text            = "";
            Size            = new Size(520, 680);
            MinimumSize     = new Size(400, 300);
            FormBorderStyle = FormBorderStyle.None; // On dessine notre propre chrome
            BackColor       = BgDark;
            StartPosition   = FormStartPosition.Manual;

            // Positionner en bas à droite
            var screen = Screen.PrimaryScreen!.WorkingArea;
            Location = new Point(screen.Right - Width - 16, screen.Bottom - Height - 16);

            // ── Titre custom ─────────────────────────────────────────────────────
            var titleBar = new Panel
            {
                Dock      = DockStyle.Top,
                Height    = 48,
                BackColor = BgPanel
            };

            var titleLabel = new Label
            {
                Text      = "🔔  NotifSpy",
                Font      = new Font("Segoe UI", 12f, FontStyle.Bold),
                ForeColor = TextMain,
                AutoSize  = false,
                Bounds    = new Rectangle(14, 10, 260, 28),
                BackColor = Color.Transparent
            };

            _statusLabel = new Label
            {
                Text      = "● LIVE",
                Font      = new Font("Consolas", 8.5f, FontStyle.Bold),
                ForeColor = AccentGreen,
                AutoSize  = false,
                Bounds    = new Rectangle(14, 30, 120, 14),
                BackColor = Color.Transparent
            };

            _countLabel = new Label
            {
                Text      = "0 notifs",
                Font      = new Font("Consolas", 8.5f),
                ForeColor = TextSub,
                AutoSize  = false,
                TextAlign = ContentAlignment.MiddleRight,
                Bounds    = new Rectangle(280, 10, 100, 28),
                BackColor = Color.Transparent
            };

            // Bouton fermer
            var closeBtn = MakeIconButton("✕", 390, 10);
            closeBtn.Click += (_, _) => Hide();

            // Bouton vider
            var clearBtn = MakeIconButton("🗑", 355, 10);
            clearBtn.Click += (_, _) => ClearLog();

            titleBar.Controls.AddRange(new Control[]
            {
                titleLabel, _statusLabel, _countLabel, closeBtn, clearBtn
            });

            // Drag to move
            bool dragging = false;
            Point dragStart = Point.Empty;
            titleBar.MouseDown += (_, e) => { dragging = true; dragStart = e.Location; };
            titleBar.MouseMove += (_, e) => { if (dragging) Location = new Point(Left + e.X - dragStart.X, Top + e.Y - dragStart.Y); };
            titleBar.MouseUp   += (_, _) => dragging = false;

            // ── Séparateur ───────────────────────────────────────────────────────
            var sep = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Border };

            // ── Zone de scroll ───────────────────────────────────────────────────
            var scroll = new Panel
            {
                Dock        = DockStyle.Fill,
                AutoScroll  = true,
                BackColor   = BgDark,
                Padding     = new Padding(10, 8, 10, 8)
            };

            _feed = new FlowLayoutPanel
            {
                Dock          = DockStyle.Top,
                AutoSize      = true,
                AutoSizeMode  = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.TopDown,
                WrapContents  = false,
                BackColor     = BgDark,
                Padding       = new Padding(0)
            };

            // Message initial
            AddSystemMessage("En attente de notifications…");

            scroll.Controls.Add(_feed);

            // ── Barre de statut bas ──────────────────────────────────────────────
            var statusBar = new Panel
            {
                Dock      = DockStyle.Bottom,
                Height    = 28,
                BackColor = BgPanel
            };
            var statusBarLabel = new Label
            {
                Text      = "Double-clic sur l'icône tray pour activer/désactiver",
                Font      = new Font("Segoe UI", 7.5f),
                ForeColor = TextSub,
                AutoSize  = false,
                Dock      = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent
            };
            statusBar.Controls.Add(statusBarLabel);

            // ── Assemblage ───────────────────────────────────────────────────────
            Controls.Add(scroll);
            Controls.Add(sep);
            Controls.Add(titleBar);
            Controls.Add(statusBar);

            // Bordure arrondie (Win10+)
            // SetRoundedCorners();

            // Ombre
            TopMost = true;
        }

        // ─── API publique ─────────────────────────────────────────────────────────

        public void AddEntry(NotifEntry entry)
        {
            if (InvokeRequired) { Invoke(() => AddEntry(entry)); return; }

            _count++;
            _countLabel.Text = $"{_count} notif{(_count > 1 ? "s" : "")}";

            // Virer le message initial
            if (_feed.Controls.Count == 1 && _feed.Controls[0].Tag is string s && s == "system")
                _feed.Controls.Clear();

            var card = BuildCard(entry);
            _feed.Controls.Add(card);
            _feed.Width = _feed.Parent?.ClientSize.Width - 20 ?? 480;

            // Auto-scroll bas
            var scroll = _feed.Parent as Panel;
            if (scroll != null)
                scroll.AutoScrollPosition = new Point(0, _feed.Bottom);

            // Flash de la barre de titre
            FlashStatus();
        }

        // ─── Construction d'une carte ─────────────────────────────────────────────

        private Panel BuildCard(NotifEntry entry)
        {
            var card = new Panel
            {
                Width     = _feed.Width == 0 ? 460 : _feed.Width,
                AutoSize  = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = BgCard,
                Margin    = new Padding(0, 0, 0, 6),
                Padding   = new Padding(12, 10, 12, 10)
            };

            // Bande couleur gauche
            card.Paint += (_, e) =>
            {
                var accent = entry.IsExisting ? AccentBlue : AccentGreen;
                e.Graphics.FillRectangle(new SolidBrush(accent), 0, 0, 3, card.Height);
            };

            var inner = new TableLayoutPanel
            {
                ColumnCount = 2,
                RowCount    = 3,
                Dock        = DockStyle.Fill,
                BackColor   = Color.Transparent,
                Margin      = new Padding(0),
                AutoSize    = true
            };
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            // App name
            var appLabel = new Label
            {
                Text      = entry.App.ToUpper(),
                Font      = new Font("Consolas", 7.5f, FontStyle.Bold),
                ForeColor = entry.IsExisting ? AccentBlue : AccentGreen,
                AutoSize  = true,
                BackColor = Color.Transparent,
                Margin    = new Padding(10, 0, 0, 2)
            };

            // Timestamp
            var timeLabel = new Label
            {
                Text      = entry.Timestamp.ToString("HH:mm:ss"),
                Font      = new Font("Consolas", 7.5f),
                ForeColor = TextSub,
                AutoSize  = true,
                BackColor = Color.Transparent,
                Margin    = new Padding(0, 0, 0, 2)
            };

            // Tag "existing"
            if (entry.IsExisting)
            {
                appLabel.Text += "  [déjà présent]";
            }

            // Titre de la notif
            var titleLabel = new Label
            {
                Text      = string.IsNullOrEmpty(entry.Title) ? "(sans titre)" : entry.Title,
                Font      = new Font("Segoe UI", 10f, FontStyle.Bold),
                ForeColor = TextMain,
                AutoSize  = true,
                MaximumSize = new Size(400, 0),
                BackColor = Color.Transparent,
                Margin    = new Padding(10, 2, 0, 1)
            };

            inner.Controls.Add(appLabel,  0, 0);
            inner.Controls.Add(timeLabel, 1, 0);
            inner.Controls.Add(titleLabel, 0, 1);
            inner.SetColumnSpan(titleLabel, 2);

            // Corps si présent
            if (!string.IsNullOrWhiteSpace(entry.Body))
            {
                var bodyLabel = new Label
                {
                    Text      = entry.Body,
                    Font      = new Font("Segoe UI", 9f),
                    ForeColor = TextSub,
                    AutoSize  = true,
                    MaximumSize = new Size(400, 0),
                    BackColor = Color.Transparent,
                    Margin    = new Padding(10, 0, 0, 0)
                };
                inner.RowCount = 4;
                inner.Controls.Add(bodyLabel, 0, 2);
                inner.SetColumnSpan(bodyLabel, 2);
            }

            card.Controls.Add(inner);
            return card;
        }

        // ─── Helpers ─────────────────────────────────────────────────────────────

        public void AddSystemMessage(string msg)
        {
            var lbl = new Label
            {
                Text      = msg,
                Font      = new Font("Consolas", 9f),
                ForeColor = TextSub,
                AutoSize  = true,
                Margin    = new Padding(4, 12, 0, 0),
                Tag       = "system"
            };
            _feed.Controls.Add(lbl);
        }

        private void ClearLog()
        {
            _feed.Controls.Clear();
            _count = 0;
            _countLabel.Text = "0 notifs";
            AddSystemMessage("Journal vidé.");
        }

        private Button MakeIconButton(string text, int x, int y)
        {
            var btn = new Button
            {
                Text      = text,
                Font      = new Font("Segoe UI", 9f),
                ForeColor = TextSub,
                BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat,
                Bounds    = new Rectangle(x, y, 28, 28),
                Cursor    = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize    = 0;
            btn.FlatAppearance.MouseOverBackColor = Border;
            return btn;
        }

        private async void FlashStatus()
        {
            _statusLabel.ForeColor = Color.White;
            await System.Threading.Tasks.Task.Delay(200);
            _statusLabel.ForeColor = AccentGreen;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_feed != null)
                _feed.Width = ClientSize.Width - 20;
        }
    }
}
