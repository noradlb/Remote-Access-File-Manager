using System;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    /// <summary>
    /// Main server window. The dark chrome, tabs, footer and shared session state live
    /// here; the files page and the builder page live in the partial files.
    /// All custom controls are implemented in this project (no third-party UI runtime).
    /// </summary>
    internal sealed partial class ServerForm : Form
    {
        private const int HeaderHeight = 84;
        private const int FooterHeight = 42;
        private const int BorderFrame = 5;

        private readonly ServerEngine _engine;
        private readonly System.Windows.Forms.Timer _pingTimer = new System.Windows.Forms.Timer();

        private Panel _header;
        private PictureBox _logoBox;
        private Label _titleLabel;
        private Label _subtitleLabel;
        private Panel _tabsHost;
        private DarkButton _tabFiles;
        private DarkButton _tabBuilder;
        private DarkButton _tabTerminal;
        private WindowControlBox _windowBox;
        private GradientStrip _headerAccent;
        private Panel _workspace;
        private Panel _statusBar;
        private TableLayoutPanel _statusLayout;
        private SlimProgressBar _statusProgress;
        private Label _statusLabel;
        private PictureBox _statusIcon;

        private ClientSession _current;
        private string _currentPath = string.Empty;
        private bool _busy;
        private bool _closing;
        private bool _suppressSelection;
        private bool _showingBuilder;
        private int _activePage; // 0=Files, 1=Builder, 2=Terminal

        public ServerForm(ServerEngine engine)
        {
            _engine = engine;
            IconFactory.Initialize();

            InitializeChrome();
            BuildFilesPage();
            BuildBuilderPage();
            BuildTerminalPage();
            ShowPage(false);

            _engine.ClientConnected += Engine_ClientConnected;
            _engine.ClientDisconnected += Engine_ClientDisconnected;
            _pingTimer.Interval = 15000;
            _pingTimer.Tick += PingTimer_Tick;

            Shown += ServerForm_Shown;
            FormClosing += ServerForm_FormClosing;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.TryEnableRoundedCorners(Handle);
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x0084;
            if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
            {
                base.WndProc(ref m);
                if (m.Result.ToInt32() == 1) // HTCLIENT
                {
                    long lp = m.LParam.ToInt64();
                    int screenX = (short)(lp & 0xFFFF);
                    int screenY = (short)((lp >> 16) & 0xFFFF);
                    Point p = PointToClient(new Point(screenX, screenY));
                    int grip = 6;
                    bool left = p.X < grip;
                    bool right = p.X >= ClientSize.Width - grip;
                    bool top = p.Y < grip;
                    bool bottom = p.Y >= ClientSize.Height - grip;
                    int hit = 0;
                    if (top && left) hit = 13;          // HTTOPLEFT
                    else if (top && right) hit = 14;    // HTTOPRIGHT
                    else if (bottom && left) hit = 16;  // HTBOTTOMLEFT
                    else if (bottom && right) hit = 17; // HTBOTTOMRIGHT
                    else if (left) hit = 10;            // HTLEFT
                    else if (right) hit = 11;           // HTRIGHT
                    else if (top) hit = 12;             // HTTOP
                    else if (bottom) hit = 15;          // HTBOTTOM
                    if (hit != 0) m.Result = (IntPtr)hit;
                }
                return;
            }
            base.WndProc(ref m);
        }

        private void InitializeChrome()
        {
            Text = "مدير الملفات البعيد - الخادم";
            Font = new Font("Segoe UI", 10F);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1240, 820);
            MinimumSize = new Size(1090, 730);
            BackColor = Color.FromArgb(25, 39, 66);
            Padding = new Padding(BorderFrame);
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = false;
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.RightToLeft = RightToLeft.No;
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, HeaderHeight));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, FooterHeight));
            root.BackColor = UiTheme.Background;
            root.Margin = new Padding(0);
            root.Padding = new Padding(0);
            Controls.Add(root);

            // ---- Header ---------------------------------------------------------
            _header = new Panel();
            _header.Dock = DockStyle.Fill;
            _header.BackColor = UiTheme.Header;
            _header.Margin = new Padding(0);
            root.Controls.Add(_header, 0, 0);

            _logoBox = new PictureBox();
            _logoBox.Image = IconFactory.LogoImage;
            _logoBox.SizeMode = PictureBoxSizeMode.Zoom;
            _logoBox.BackColor = UiTheme.Header;
            _logoBox.TabStop = false;
            _header.Controls.Add(_logoBox);

            _titleLabel = UiTheme.RtlLabel("مدير الملفات البعيد", 15.5F, FontStyle.Bold, UiTheme.Text, UiTheme.Header, false);
            _header.Controls.Add(_titleLabel);

            _subtitleLabel = UiTheme.RtlLabel("إدارة آمنة للملفات • Builder مدمج • اتصال TLS 1.2", 9.25F, FontStyle.Regular,
                Color.FromArgb(143, 164, 198), UiTheme.Header, false);
            _header.Controls.Add(_subtitleLabel);

            _tabsHost = new Panel();
            _tabsHost.BackColor = UiTheme.Header;
            _tabsHost.RightToLeft = RightToLeft.No;
            _tabsHost.Size = new Size(390, 40);
            _header.Controls.Add(_tabsHost);

            _tabFiles = UiTheme.CreateGradientButton("إدارة الملفات", "folder",
                UiTheme.CyanDeep, UiTheme.BlueDeep, Color.FromArgb(34, 211, 238), Color.FromArgb(96, 165, 250),
                Color.FromArgb(8, 145, 178), Color.FromArgb(29, 78, 216));
            _tabFiles.CornerRadius = 12;
            _tabFiles.Size = new Size(140, 40);
            _tabFiles.Location = new Point(0, 0);
            _tabFiles.Click += delegate { ShowPage(false); };
            _tabsHost.Controls.Add(_tabFiles);

            _tabBuilder = UiTheme.CreateGradientButton("Builder", "build",
                UiTheme.CyanDeep, UiTheme.BlueDeep, Color.FromArgb(34, 211, 238), Color.FromArgb(96, 165, 250),
                Color.FromArgb(8, 145, 178), Color.FromArgb(29, 78, 216));
            _tabBuilder.CornerRadius = 12;
            _tabBuilder.Size = new Size(112, 40);
            _tabBuilder.Location = new Point(150, 0);
            _tabBuilder.Click += delegate { ShowPage(true); };
            _tabsHost.Controls.Add(_tabBuilder);

            _tabTerminal = UiTheme.CreateGradientButton("Terminal", "terminal",
                Color.FromArgb(17, 29, 54), Color.FromArgb(17, 29, 54),
                Color.FromArgb(27, 44, 79), Color.FromArgb(27, 44, 79),
                Color.FromArgb(36, 56, 95), Color.FromArgb(36, 56, 95));
            _tabTerminal.CornerRadius = 12;
            _tabTerminal.Size = new Size(112, 40);
            _tabTerminal.Location = new Point(272, 0);
            _tabTerminal.Click += delegate { ShowTerminalPage(); };
            _tabsHost.Controls.Add(_tabTerminal);

            _windowBox = new WindowControlBox();
            _windowBox.BackColor = UiTheme.Header;
            _windowBox.Size = new Size(76, 34);
            _windowBox.MinimizeClicked += delegate { WindowState = FormWindowState.Minimized; };
            _windowBox.MaximizeClicked += delegate { ToggleMaximize(); };
            _windowBox.CloseClicked += delegate { Close(); };
            _header.Controls.Add(_windowBox);

            _headerAccent = new GradientStrip();
            _headerAccent.Dock = DockStyle.Bottom;
            _headerAccent.Height = 3;
            _headerAccent.StartColor = UiTheme.CyanDeep;
            _headerAccent.EndColor = UiTheme.Indigo;
            _headerAccent.Angle = 0F;
            _headerAccent.Margin = new Padding(0);
            _header.Controls.Add(_headerAccent);

            MouseEventHandler beginDrag = delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                if (WindowState == FormWindowState.Maximized) return;
                NativeMethods.BeginWindowDrag(Handle);
            };
            EventHandler toggleMaximize = delegate { ToggleMaximize(); };
            Control[] dragTargets = new Control[] { _header, _logoBox, _titleLabel, _subtitleLabel, _tabsHost };
            for (int i = 0; i < dragTargets.Length; i++)
            {
                dragTargets[i].MouseDown += beginDrag;
                dragTargets[i].DoubleClick += toggleMaximize;
            }

            _header.Resize += delegate { LayoutHeader(); };

            // ---- Workspace ------------------------------------------------------
            _workspace = new Panel();
            _workspace.Dock = DockStyle.Fill;
            _workspace.BackColor = UiTheme.Background;
            _workspace.Margin = new Padding(0);
            root.Controls.Add(_workspace, 0, 1);

            // ---- Footer / status bar -------------------------------------------
            _statusBar = new Panel();
            _statusBar.Dock = DockStyle.Fill;
            _statusBar.BackColor = UiTheme.Footer;
            _statusBar.Margin = new Padding(0);
            root.Controls.Add(_statusBar, 0, 2);

            _statusLayout = new TableLayoutPanel();
            _statusLayout.Dock = DockStyle.Fill;
            _statusLayout.RightToLeft = RightToLeft.No;
            _statusLayout.ColumnCount = 3;
            _statusLayout.RowCount = 1;
            _statusLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250F));
            _statusLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _statusLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28F));
            _statusLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _statusLayout.BackColor = UiTheme.Footer;
            _statusLayout.Padding = new Padding(14, 0, 14, 0);
            _statusLayout.Margin = new Padding(0);
            _statusBar.Controls.Add(_statusLayout);

            _statusProgress = new SlimProgressBar();
            _statusProgress.Dock = DockStyle.Fill;
            _statusProgress.Margin = new Padding(0, 15, 0, 15);
            _statusProgress.BarColor = UiTheme.Cyan;
            _statusProgress.BarGradientColor = UiTheme.Indigo;
            _statusProgress.TrackColor = Color.FromArgb(22, 35, 63);
            _statusProgress.CornerRadius = 6;
            _statusProgress.Visible = false;
            _statusLayout.Controls.Add(_statusProgress, 0, 0);

            _statusLabel = UiTheme.RtlLabel("جاهز", 9.5F, FontStyle.Regular, UiTheme.Muted, UiTheme.Footer, false);
            _statusLabel.Dock = DockStyle.Fill;
            _statusLabel.AutoEllipsis = true;
            _statusLabel.Margin = new Padding(0, 0, 8, 0);
            _statusLayout.Controls.Add(_statusLabel, 1, 0);

            _statusIcon = new PictureBox();
            _statusIcon.Image = IconFactory.GetToolIcon("shield");
            _statusIcon.SizeMode = PictureBoxSizeMode.CenterImage;
            _statusIcon.BackColor = UiTheme.Footer;
            _statusIcon.Dock = DockStyle.Fill;
            _statusIcon.Margin = new Padding(0);
            _statusIcon.TabStop = false;
            _statusLayout.Controls.Add(_statusIcon, 2, 0);

            LayoutHeader();
        }

        private void ToggleMaximize()
        {
            if (WindowState == FormWindowState.Normal)
            {
                MaximizedBounds = Screen.FromControl(this).WorkingArea;
                Padding = new Padding(0);
                WindowState = FormWindowState.Maximized;
                _windowBox.Maximized = true;
            }
            else if (WindowState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Normal;
                Padding = new Padding(BorderFrame);
                _windowBox.Maximized = false;
            }
        }

        private void LayoutHeader()
        {
            if (_header == null) return;
            int right = _header.ClientSize.Width;
            _logoBox.SetBounds(right - 64, 17, 46, 46);
            int textRight = _logoBox.Left - 12;
            _titleLabel.SetBounds(textRight - 320, 13, 320, 32);
            _subtitleLabel.SetBounds(textRight - 420, 44, 420, 24);
            _tabsHost.SetBounds(Math.Max(140, _subtitleLabel.Left - 28 - _tabsHost.Width), 22, _tabsHost.Width, _tabsHost.Height);
            _windowBox.Location = new Point(16, 25);
            _windowBox.BringToFront();
        }

        private void ShowPage(bool builder)
        {
            _showingBuilder = builder;
            _activePage = builder ? 1 : 0;
            _filesPage.Visible = (_activePage == 0);
            _builderPage.Visible = (_activePage == 1);
            if (_terminalPage != null) _terminalPage.Visible = false;
            if (builder)
            {
                _builderPage.BringToFront();
                OnBuilderShown();
            }
            else
            {
                _filesPage.BringToFront();
                OnFilesShown();
            }
            UpdateTabStyles();
        }

        private void ShowTerminalPage()
        {
            _showingBuilder = false;
            _activePage = 2;
            _filesPage.Visible = false;
            _builderPage.Visible = false;
            if (_terminalPage != null)
            {
                _terminalPage.Visible = true;
                _terminalPage.BringToFront();
                OnTerminalShown();
            }
            UpdateTabStyles();
        }

        private void UpdateTabStyles()
        {
            StyleTab(_tabFiles, _activePage == 0);
            StyleTab(_tabBuilder, _activePage == 1);
            StyleTab(_tabTerminal, _activePage == 2);
        }

        private static void StyleTab(DarkButton tab, bool active)
        {
            if (active)
            {
                tab.NormalBack = UiTheme.CyanDeep;
                tab.NormalBack2 = UiTheme.BlueDeep;
                tab.HoverBack = Color.FromArgb(34, 211, 238);
                tab.HoverBack2 = Color.FromArgb(96, 165, 250);
                tab.PressedBack = Color.FromArgb(8, 145, 178);
                tab.PressedBack2 = Color.FromArgb(29, 78, 216);
                tab.ForeColor = Color.White;
                tab.BorderThickness = 0;
            }
            else
            {
                tab.NormalBack = Color.FromArgb(17, 29, 54);
                tab.NormalBack2 = Color.FromArgb(17, 29, 54);
                tab.HoverBack = Color.FromArgb(27, 44, 79);
                tab.HoverBack2 = Color.FromArgb(27, 44, 79);
                tab.PressedBack = Color.FromArgb(36, 56, 95);
                tab.PressedBack2 = Color.FromArgb(36, 56, 95);
                tab.ForeColor = Color.FromArgb(203, 213, 225);
                tab.BorderThickness = 1;
                tab.BorderColor = Color.FromArgb(35, 52, 88);
            }
            tab.Invalidate();
        }

        private void ServerForm_Shown(object sender, EventArgs e)
        {
            try
            {
                _engine.Start();
                _statusLabel.Text = "الخادم يعمل على " + FormatListenAddress() + " — TLS 1.2. اختر جهازًا متصلًا لإدارة ملفاته.";
                _pingTimer.Start();
                UpdateBuilderInfo();
            }
            catch (Exception ex)
            {
                ServerLog.Write("Unable to start listener: " + ex);
                UiDialogs.ShowError(this,
                    "تعذر بدء الاستماع:\n" + ex.Message + "\n\nتحقق من المنفذ في server.ini ومن أن المنفذ غير مستخدم.");
                _closing = true;
                Close();
            }
        }

        private string FormatListenAddress()
        {
            string address = _engine.Address.ToString();
            if (_engine.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            {
                address = "[" + address + "]";
            }
            return address + ":" + _engine.Port.ToString(CultureInfo.InvariantCulture);
        }

        private void ServerForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            _closing = true;
            _pingTimer.Stop();
            _engine.ClientConnected -= Engine_ClientConnected;
            _engine.ClientDisconnected -= Engine_ClientDisconnected;
            _engine.Dispose();
        }

        private void SetStatus(string text)
        {
            if (!_closing) _statusLabel.Text = text ?? string.Empty;
        }

        private void Engine_ClientConnected(ClientSession session)
        {
            if (_closing || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action<ClientSession>(OnClientConnected), session);
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void Engine_ClientDisconnected(ClientSession session)
        {
            if (_closing || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action<ClientSession>(OnClientDisconnected), session);
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void OnClientConnected(ClientSession session)
        {
            if (_closing) return;
            _suppressSelection = true;
            _agentList.Items.Add(session);
            _suppressSelection = false;
            UpdateAgentsHeader();

            if (!_showingBuilder && _current == null && !_busy)
            {
                _agentList.SelectedItem = session;
            }
            else if (!_busy)
            {
                SetStatus("تم اتصال جهاز: " + session.DisplayName);
            }
        }

        private void OnClientDisconnected(ClientSession session)
        {
            if (_closing) return;
            RemoveSession(session);
        }

        private void RemoveSession(ClientSession session)
        {
            if (_closing || session == null) return;
            bool wasCurrent = ReferenceEquals(_current, session);
            _suppressSelection = true;
            bool hadSession = _agentList.Items.Contains(session);
            if (hadSession) _agentList.Items.Remove(session);
            if (wasCurrent)
            {
                _current = null;
                _currentPath = string.Empty;
                _agentList.ClearSelected();
                ClearFiles();
            }
            _suppressSelection = false;
            if (!hadSession && !wasCurrent) return;

            UpdateAgentsHeader();
            if (wasCurrent && !_busy)
            {
                SetStatus("انقطع الاتصال بالجهاز: " + session.DisplayName +
                    (_agentList.Items.Count > 0 ? " — اختر جهازًا آخر من القائمة." : string.Empty));
                UpdateFilesUi();
            }
        }

        private void UpdateAgentsHeader()
        {
            _agentsHeaderLabel.Text = "الأجهزة المتصلة (" + _agentList.Items.Count.ToString(CultureInfo.InvariantCulture) + ")";
        }

        private void PingTimer_Tick(object sender, EventArgs e)
        {
            for (int i = 0; i < _agentList.Items.Count; i++)
            {
                ClientSession session = _agentList.Items[i] as ClientSession;
                if (session == null || session.IsClosed) continue;
                ThreadPool.QueueUserWorkItem(delegate(object state)
                {
                    ClientSession target = (ClientSession)state;
                    try { target.Ping(); } catch { }
                }, session);
            }
        }

        private void BeginBusy(bool indeterminate)
        {
            _busy = true;
            _statusProgress.Indeterminate = indeterminate;
            _statusProgress.Value = 0F;
            _statusProgress.Visible = true;
            UpdateFilesUi();
        }

        private void SetBusyProgress(int percent)
        {
            if (!_busy) return;
            if (_statusProgress.Indeterminate) _statusProgress.Indeterminate = false;
            _statusProgress.Value = Math.Max(0, Math.Min(100, percent));
        }

        private void EndBusy()
        {
            _busy = false;
            _statusProgress.Visible = false;
            _statusProgress.Indeterminate = false;
            UpdateFilesUi();
        }
    }
}
