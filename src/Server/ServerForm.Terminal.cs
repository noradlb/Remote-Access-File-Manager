using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    internal sealed partial class ServerForm
    {
        private Panel _terminalPage;
        private RichTextBox _terminalOutput;
        private TextBox _terminalInput;
        private DarkButton _btnExec;
        private DarkButton _btnClear;
        private ComboBox _shellCombo;
        private NumericUpDown _timeoutUpDown;
        private Label _terminalStatusLabel;
        private Panel _terminalToolbar;
        private Label _terminalAgentLabel;
        private bool _execBusy;
        private bool _execCapable;

        // Colors for the terminal output
        private static readonly Color TermPromptColor = Color.FromArgb(34, 211, 238);
        private static readonly Color TermOutputColor = Color.FromArgb(226, 232, 240);
        private static readonly Color TermErrorColor = Color.FromArgb(248, 113, 113);
        private static readonly Color TermInfoColor = Color.FromArgb(143, 164, 198);
        private static readonly Color TermSuccessColor = Color.FromArgb(74, 222, 128);
        private static readonly Color TermBgColor = Color.FromArgb(13, 22, 41);

        private void BuildTerminalPage()
        {
            _terminalPage = new Panel();
            _terminalPage.Dock = DockStyle.Fill;
            _terminalPage.BackColor = UiTheme.Background;
            _terminalPage.Margin = new Padding(0);
            _terminalPage.Visible = false;
            _workspace.Controls.Add(_terminalPage);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.RightToLeft = RightToLeft.No;
            layout.ColumnCount = 1;
            layout.RowCount = 4;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));   // header
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));   // output
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));   // input
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));   // status
            layout.BackColor = UiTheme.Background;
            layout.Padding = new Padding(14, 14, 14, 10);
            layout.Margin = new Padding(0);
            _terminalPage.Controls.Add(layout);

            // ---- Toolbar --------------------------------------------------------
            _terminalToolbar = new Panel();
            _terminalToolbar.Dock = DockStyle.Fill;
            _terminalToolbar.BackColor = Color.FromArgb(17, 29, 54);
            _terminalToolbar.Margin = new Padding(0, 0, 0, 8);
            layout.Controls.Add(_terminalToolbar, 0, 0);

            _terminalAgentLabel = UiTheme.RtlLabel("لم يتم اختيار جهاز", 10F, FontStyle.Regular,
                UiTheme.Muted, Color.FromArgb(17, 29, 54), false);
            _terminalAgentLabel.AutoSize = true;
            _terminalAgentLabel.Location = new Point(12, 14);
            _terminalToolbar.Controls.Add(_terminalAgentLabel);

            Label shellLabel = new Label();
            shellLabel.Text = "Shell:";
            shellLabel.ForeColor = UiTheme.Muted;
            shellLabel.Font = new Font("Segoe UI", 9F);
            shellLabel.AutoSize = true;
            shellLabel.BackColor = Color.FromArgb(17, 29, 54);
            _terminalToolbar.Controls.Add(shellLabel);

            _shellCombo = new ComboBox();
            _shellCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _shellCombo.Items.AddRange(new object[] { "PowerShell", "CMD" });
            _shellCombo.SelectedIndex = 0;
            _shellCombo.FlatStyle = FlatStyle.Flat;
            _shellCombo.Font = new Font("Segoe UI", 9F);
            _shellCombo.BackColor = Color.FromArgb(25, 39, 66);
            _shellCombo.ForeColor = UiTheme.Text;
            _shellCombo.Size = new Size(110, 28);
            _terminalToolbar.Controls.Add(_shellCombo);

            Label timeoutLabel = new Label();
            timeoutLabel.Text = "Timeout:";
            timeoutLabel.ForeColor = UiTheme.Muted;
            timeoutLabel.Font = new Font("Segoe UI", 9F);
            timeoutLabel.AutoSize = true;
            timeoutLabel.BackColor = Color.FromArgb(17, 29, 54);
            _terminalToolbar.Controls.Add(timeoutLabel);

            _timeoutUpDown = new NumericUpDown();
            _timeoutUpDown.Minimum = 5;
            _timeoutUpDown.Maximum = 600;
            _timeoutUpDown.Value = 30;
            _timeoutUpDown.Increment = 5;
            _timeoutUpDown.Font = new Font("Segoe UI", 9F);
            _timeoutUpDown.BackColor = Color.FromArgb(25, 39, 66);
            _timeoutUpDown.ForeColor = UiTheme.Text;
            _timeoutUpDown.Size = new Size(70, 28);
            _terminalToolbar.Controls.Add(_timeoutUpDown);

            Label secLabel = new Label();
            secLabel.Text = "ث";
            secLabel.ForeColor = UiTheme.Muted;
            secLabel.Font = new Font("Segoe UI", 9F);
            secLabel.AutoSize = true;
            secLabel.BackColor = Color.FromArgb(17, 29, 54);
            _terminalToolbar.Controls.Add(secLabel);

            _btnClear = UiTheme.CreateGradientButton("مسح", "eraser",
                Color.FromArgb(55, 65, 95), Color.FromArgb(45, 55, 85),
                Color.FromArgb(65, 75, 105), Color.FromArgb(55, 65, 95),
                Color.FromArgb(45, 55, 85), Color.FromArgb(35, 45, 75));
            _btnClear.CornerRadius = 10;
            _btnClear.Size = new Size(80, 32);
            _btnClear.Click += delegate { ClearTerminal(); };
            _terminalToolbar.Controls.Add(_btnClear);

            _terminalToolbar.Resize += delegate { LayoutTerminalToolbar(shellLabel, timeoutLabel, secLabel); };

            // ---- Output area ----------------------------------------------------
            _terminalOutput = new RichTextBox();
            _terminalOutput.Dock = DockStyle.Fill;
            _terminalOutput.ReadOnly = true;
            _terminalOutput.BackColor = TermBgColor;
            _terminalOutput.ForeColor = TermOutputColor;
            _terminalOutput.Font = new Font("Cascadia Code", 10F, FontStyle.Regular, GraphicsUnit.Point);
            if (!IsFontInstalled("Cascadia Code"))
            {
                _terminalOutput.Font = new Font("Consolas", 10F, FontStyle.Regular, GraphicsUnit.Point);
            }
            _terminalOutput.BorderStyle = BorderStyle.None;
            _terminalOutput.Margin = new Padding(0);
            _terminalOutput.Padding = new Padding(12);
            _terminalOutput.ScrollBars = RichTextBoxScrollBars.Vertical;
            _terminalOutput.WordWrap = true;
            _terminalOutput.DetectUrls = false;
            _terminalOutput.RightToLeft = RightToLeft.No;
            layout.Controls.Add(_terminalOutput, 0, 1);

            // ---- Input area -----------------------------------------------------
            Panel inputPanel = new Panel();
            inputPanel.Dock = DockStyle.Fill;
            inputPanel.BackColor = UiTheme.Background;
            inputPanel.Margin = new Padding(0, 8, 0, 4);
            layout.Controls.Add(inputPanel, 0, 2);

            _terminalInput = new TextBox();
            _terminalInput.Dock = DockStyle.Fill;
            _terminalInput.Font = new Font(_terminalOutput.Font.FontFamily, 10.5F);
            _terminalInput.BackColor = Color.FromArgb(17, 29, 54);
            _terminalInput.ForeColor = UiTheme.Text;
            _terminalInput.BorderStyle = BorderStyle.FixedSingle;
            _terminalInput.RightToLeft = RightToLeft.No;
            _terminalInput.Margin = new Padding(0);
            _terminalInput.KeyDown += TerminalInput_KeyDown;
            inputPanel.Controls.Add(_terminalInput);

            _btnExec = UiTheme.CreateGradientButton("تنفيذ", "player-play",
                UiTheme.CyanDeep, UiTheme.BlueDeep,
                Color.FromArgb(34, 211, 238), Color.FromArgb(96, 165, 250),
                Color.FromArgb(8, 145, 178), Color.FromArgb(29, 78, 216));
            _btnExec.CornerRadius = 10;
            _btnExec.Dock = DockStyle.Right;
            _btnExec.Size = new Size(100, 38);
            _btnExec.Margin = new Padding(8, 0, 0, 0);
            _btnExec.Click += delegate { ExecuteCommand(); };
            inputPanel.Controls.Add(_btnExec);

            // ---- Status ---------------------------------------------------------
            _terminalStatusLabel = UiTheme.RtlLabel("اكتب أمراً واضغط Enter أو زر تنفيذ", 9F, FontStyle.Regular,
                UiTheme.Muted, UiTheme.Background, false);
            _terminalStatusLabel.Dock = DockStyle.Fill;
            _terminalStatusLabel.Margin = new Padding(0);
            layout.Controls.Add(_terminalStatusLabel, 0, 3);

            AppendTerminalWelcome();
        }

        private void LayoutTerminalToolbar(Label shellLabel, Label timeoutLabel, Label secLabel)
        {
            if (_terminalToolbar == null) return;
            int y = 10;
            int right = _terminalToolbar.ClientSize.Width;

            _terminalAgentLabel.Location = new Point(right - _terminalAgentLabel.Width - 12, y + 2);
            _btnClear.Location = new Point(12, y);

            int x = _btnClear.Right + 20;
            shellLabel.Location = new Point(x, y + 5);
            x = shellLabel.Right + 6;
            _shellCombo.Location = new Point(x, y);
            x = _shellCombo.Right + 16;
            timeoutLabel.Location = new Point(x, y + 5);
            x = timeoutLabel.Right + 6;
            _timeoutUpDown.Location = new Point(x, y);
            x = _timeoutUpDown.Right + 4;
            secLabel.Location = new Point(x, y + 5);
        }

        private void AppendTerminalWelcome()
        {
            AppendTerminalLine("╔══════════════════════════════════════════════════════╗", TermInfoColor);
            AppendTerminalLine("║   مدير الملفات البعيد — تنفيذ الأوامر عن بُعد       ║", TermInfoColor);
            AppendTerminalLine("║   Remote File Manager — Remote Command Execution     ║", TermInfoColor);
            AppendTerminalLine("╚══════════════════════════════════════════════════════╝", TermInfoColor);
            AppendTerminalLine("", TermInfoColor);
            AppendTerminalLine("⚠ الأوامر تُنفّذ على الجهاز البعيد المتصل.", Color.FromArgb(250, 204, 21));
            AppendTerminalLine("⚠ بعض الأوامر الخطرة محظورة تلقائياً لحماية النظام.", Color.FromArgb(250, 204, 21));
            AppendTerminalLine("", TermInfoColor);
        }

        private void OnTerminalShown()
        {
            if (_current != null && !_current.IsClosed)
            {
                _terminalAgentLabel.Text = "متصل بـ: " + _current.DisplayName;
                _terminalAgentLabel.ForeColor = TermSuccessColor;
                CheckExecCapability();
            }
            else
            {
                _terminalAgentLabel.Text = "لم يتم اختيار جهاز — اختر جهازاً من تاب إدارة الملفات";
                _terminalAgentLabel.ForeColor = TermErrorColor;
                _execCapable = false;
            }
            UpdateTerminalUi();
        }

        private void CheckExecCapability()
        {
            if (_current == null || _current.IsClosed)
            {
                _execCapable = false;
                return;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string[] caps = _current.GetExecCapability();
                    bool enabled = caps.Length >= 1 && caps[0] == "1";
                    bool ps = caps.Length >= 2 && caps[1] == "1";
                    bool cmd = caps.Length >= 3 && caps[2] == "1";
                    int maxTimeout = 120;
                    int defaultTimeout = 30;
                    if (caps.Length >= 4)
                        int.TryParse(caps[3], NumberStyles.None, CultureInfo.InvariantCulture, out maxTimeout);
                    if (caps.Length >= 5)
                        int.TryParse(caps[4], NumberStyles.None, CultureInfo.InvariantCulture, out defaultTimeout);

                    if (!_closing && IsHandleCreated)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _execCapable = enabled;
                            if (enabled)
                            {
                                _timeoutUpDown.Maximum = maxTimeout;
                                _timeoutUpDown.Value = Math.Min(defaultTimeout, maxTimeout);
                                _shellCombo.Items.Clear();
                                if (ps) _shellCombo.Items.Add("PowerShell");
                                if (cmd) _shellCombo.Items.Add("CMD");
                                if (_shellCombo.Items.Count > 0) _shellCombo.SelectedIndex = 0;

                                AppendTerminalLine("✓ الجهاز يدعم التنفيذ عن بُعد." +
                                    (ps ? " [PowerShell]" : "") + (cmd ? " [CMD]" : "") +
                                    " — الحد الأقصى: " + maxTimeout + " ثانية.",
                                    TermSuccessColor);
                            }
                            else
                            {
                                AppendTerminalLine("✗ التنفيذ عن بُعد معطّل على هذا الجهاز.", TermErrorColor);
                                AppendTerminalLine("  لتفعيله، أضف ExecEnabled=true في agent.ini على الجهاز البعيد.", TermInfoColor);
                            }
                            UpdateTerminalUi();
                        }));
                    }
                }
                catch (Exception ex)
                {
                    if (!_closing && IsHandleCreated)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            _execCapable = false;
                            AppendTerminalLine("✗ تعذر التحقق من دعم التنفيذ: " + ex.Message, TermErrorColor);
                            UpdateTerminalUi();
                        }));
                    }
                }
            });
        }

        private void UpdateTerminalUi()
        {
            bool canExec = _current != null && !_current.IsClosed && _execCapable && !_execBusy;
            _terminalInput.Enabled = canExec;
            _btnExec.Enabled = canExec;
            _shellCombo.Enabled = canExec;
            _timeoutUpDown.Enabled = canExec;

            if (_execBusy)
                _terminalStatusLabel.Text = "جاري التنفيذ...";
            else if (!_execCapable && _current != null)
                _terminalStatusLabel.Text = "التنفيذ عن بُعد غير متاح على هذا الجهاز.";
            else if (_current == null)
                _terminalStatusLabel.Text = "اختر جهازاً متصلاً أولاً.";
            else
                _terminalStatusLabel.Text = "اكتب أمراً واضغط Enter أو زر تنفيذ.";
        }

        private void TerminalInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && !_execBusy)
            {
                e.SuppressKeyPress = true;
                ExecuteCommand();
            }
        }

        private void ExecuteCommand()
        {
            if (_execBusy || _current == null || _current.IsClosed || !_execCapable) return;
            string command = _terminalInput.Text.Trim();
            if (command.Length == 0) return;

            string shell = _shellCombo.SelectedItem != null &&
                _shellCombo.SelectedItem.ToString().Equals("CMD", StringComparison.OrdinalIgnoreCase)
                ? "cmd" : "powershell";
            int timeout = (int)_timeoutUpDown.Value;

            string promptPrefix = shell == "cmd" ? "CMD>" : "PS>";
            AppendTerminalLine("", TermOutputColor);
            AppendTerminalLine(promptPrefix + " " + command, TermPromptColor);

            _terminalInput.Text = string.Empty;
            _execBusy = true;
            UpdateTerminalUi();
            SetStatus("جاري تنفيذ الأمر على " + _current.DisplayName + "...");

            ClientSession session = _current;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string[] result = null;
                string errorMsg = null;
                try
                {
                    result = session.RemoteExec(shell, command, timeout);
                }
                catch (RemoteException rex)
                {
                    errorMsg = rex.Message;
                }
                catch (Exception ex)
                {
                    errorMsg = "خطأ في الاتصال: " + ex.Message;
                }

                if (!_closing && IsHandleCreated)
                {
                    BeginInvoke(new Action(delegate
                    {
                        _execBusy = false;

                        if (errorMsg != null)
                        {
                            AppendTerminalLine(errorMsg, TermErrorColor);
                            SetStatus("فشل تنفيذ الأمر.");
                        }
                        else if (result != null && result.Length >= 4)
                        {
                            int exitCode;
                            int.TryParse(result[0], NumberStyles.Any, CultureInfo.InvariantCulture, out exitCode);
                            bool timedOut = result[1] == "1";
                            bool truncated = result[2] == "1";
                            string output = result[3];

                            if (!string.IsNullOrEmpty(output))
                            {
                                string[] lines = output.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);
                                for (int i = 0; i < lines.Length; i++)
                                {
                                    AppendTerminalLine(lines[i], TermOutputColor);
                                }
                            }

                            if (timedOut)
                            {
                                AppendTerminalLine("⚠ تم إيقاف الأمر: تجاوز المهلة المحددة.", Color.FromArgb(250, 204, 21));
                            }

                            if (truncated)
                            {
                                AppendTerminalLine("⚠ تم قطع المخرجات لتجاوزها الحد الأقصى.", Color.FromArgb(250, 204, 21));
                            }

                            Color exitColor = exitCode == 0 ? TermSuccessColor : TermErrorColor;
                            AppendTerminalLine("[Exit: " + exitCode.ToString(CultureInfo.InvariantCulture) + "]", exitColor);
                            SetStatus("تم تنفيذ الأمر — Exit code: " + exitCode.ToString(CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            AppendTerminalLine("استجابة غير متوقعة من الجهاز.", TermErrorColor);
                        }

                        UpdateTerminalUi();
                        _terminalInput.Focus();
                    }));
                }
            });
        }

        private void AppendTerminalLine(string text, Color color)
        {
            if (_terminalOutput == null || _terminalOutput.IsDisposed) return;
            int start = _terminalOutput.TextLength;
            _terminalOutput.AppendText(text + "\n");
            _terminalOutput.Select(start, text.Length + 1);
            _terminalOutput.SelectionColor = color;
            _terminalOutput.SelectionLength = 0;
            _terminalOutput.ScrollToCaret();
        }

        private void ClearTerminal()
        {
            if (_terminalOutput == null) return;
            _terminalOutput.Clear();
            AppendTerminalWelcome();
            if (_current != null && _execCapable)
            {
                AppendTerminalLine("✓ متصل بـ: " + _current.DisplayName, TermSuccessColor);
            }
        }

        private static bool IsFontInstalled(string fontName)
        {
            try
            {
                using (Font test = new Font(fontName, 10F))
                {
                    return test.Name.Equals(fontName, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
