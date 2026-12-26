using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    internal sealed partial class ServerForm
    {
        private TableLayoutPanel _filesPage;
        private Label _agentsHeaderLabel;
        private Label _agentsFootnote;
        private AgentListBox _agentList;
        private FileListView _fileList;
        private DarkPathBar _pathBar;
        private DarkButton _btnRefresh;
        private DarkButton _btnUp;
        private DarkButton _btnDownload;
        private DarkButton _btnUpload;
        private DarkButton _btnNewFolder;
        private DarkButton _btnRename;
        private DarkButton _btnDelete;
        private DarkButton _btnOpenLocal;
        private DarkButton _btnPreview;
        private FlowLayoutPanel _quickPathsPanel;
        private Label _quickHintLabel;
        private readonly ToolTip _quickTip = new ToolTip();
        private readonly List<RemoteLocation> _locations = new List<RemoteLocation>();
        private string _currentLocationId = "shared";
        private string _currentRootPath = string.Empty;

        private void BuildFilesPage()
        {
            _filesPage = new TableLayoutPanel();
            _filesPage.Dock = DockStyle.Fill;
            _filesPage.RightToLeft = RightToLeft.No;
            _filesPage.ColumnCount = 2;
            _filesPage.RowCount = 1;
            _filesPage.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _filesPage.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 364F));
            _filesPage.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _filesPage.BackColor = UiTheme.Background;
            _filesPage.Padding = new Padding(14, 14, 14, 14);
            _filesPage.Margin = new Padding(0);
            _workspace.Controls.Add(_filesPage);

            // ---- Right column: quick paths + connected devices -----------------
            TableLayoutPanel sideStack = new TableLayoutPanel();
            sideStack.Dock = DockStyle.Fill;
            sideStack.RightToLeft = RightToLeft.No;
            sideStack.ColumnCount = 1;
            sideStack.RowCount = 2;
            sideStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            sideStack.RowStyles.Add(new RowStyle(SizeType.Absolute, 288F));
            sideStack.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            sideStack.BackColor = UiTheme.Background;
            sideStack.Margin = new Padding(14, 0, 0, 0);
            sideStack.Padding = new Padding(0);
            _filesPage.Controls.Add(sideStack, 1, 0);

            DarkCardPanel quickCard = UiTheme.CreateCard(UiTheme.Card, UiTheme.Card, UiTheme.Border, 18, 1);
            quickCard.Dock = DockStyle.Fill;
            quickCard.Margin = new Padding(0);
            quickCard.Padding = new Padding(10, 8, 10, 10);
            sideStack.Controls.Add(quickCard, 0, 0);

            TableLayoutPanel quickLayout = new TableLayoutPanel();
            quickLayout.Dock = DockStyle.Fill;
            quickLayout.RightToLeft = RightToLeft.No;
            quickLayout.ColumnCount = 1;
            quickLayout.RowCount = 2;
            quickLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            quickLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            quickLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            quickLayout.BackColor = UiTheme.Card;
            quickLayout.Margin = new Padding(0);
            quickLayout.Padding = new Padding(0);
            quickCard.Controls.Add(quickLayout);

            Label quickHeader = UiTheme.RtlLabel("مسارات سريعة", 11.5F, FontStyle.Bold, UiTheme.Text, UiTheme.Card, false);
            quickHeader.Dock = DockStyle.Fill;
            quickHeader.Margin = new Padding(4, 0, 4, 0);
            quickLayout.Controls.Add(quickHeader, 0, 0);

            Panel quickHost = new Panel();
            quickHost.Dock = DockStyle.Fill;
            quickHost.BackColor = UiTheme.Card;
            quickHost.Margin = new Padding(0);

            _quickPathsPanel = new FlowLayoutPanel();
            _quickPathsPanel.Dock = DockStyle.Fill;
            _quickPathsPanel.RightToLeft = RightToLeft.No;
            _quickPathsPanel.FlowDirection = FlowDirection.RightToLeft;
            _quickPathsPanel.WrapContents = true;
            _quickPathsPanel.AutoScroll = true;
            _quickPathsPanel.BackColor = UiTheme.Card;
            _quickPathsPanel.Margin = new Padding(0);
            _quickPathsPanel.Padding = new Padding(0);

            _quickHintLabel = UiTheme.CenteredLabel("اختر جهازًا متصلًا لعرض مساراته السريعة.", 9F, FontStyle.Regular,
                UiTheme.Dim, UiTheme.Card, false);
            _quickHintLabel.Dock = DockStyle.Fill;
            _quickHintLabel.TextAlign = ContentAlignment.MiddleCenter;
            _quickHintLabel.Padding = new Padding(12, 0, 12, 0);
            _quickHintLabel.Visible = false;

            quickHost.Controls.Add(_quickPathsPanel);
            quickHost.Controls.Add(_quickHintLabel);
            quickLayout.Controls.Add(quickHost, 0, 1);

            // Connected devices card.
            DarkCardPanel sideCard = UiTheme.CreateCard(UiTheme.Card, UiTheme.Card, UiTheme.Border, 18, 1);
            sideCard.Dock = DockStyle.Fill;
            sideCard.Margin = new Padding(0, 14, 0, 0);
            sideCard.Padding = new Padding(10, 8, 10, 8);
            sideStack.Controls.Add(sideCard, 0, 1);

            TableLayoutPanel sideLayout = new TableLayoutPanel();
            sideLayout.Dock = DockStyle.Fill;
            sideLayout.RightToLeft = RightToLeft.No;
            sideLayout.ColumnCount = 1;
            sideLayout.RowCount = 3;
            sideLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            sideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            sideLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            sideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            sideLayout.BackColor = UiTheme.Card;
            sideLayout.Margin = new Padding(0);
            sideLayout.Padding = new Padding(0);
            sideCard.Controls.Add(sideLayout);

            _agentsHeaderLabel = UiTheme.RtlLabel("الأجهزة المتصلة (0)", 11.5F, FontStyle.Bold, UiTheme.Text, UiTheme.Card, false);
            _agentsHeaderLabel.Dock = DockStyle.Fill;
            _agentsHeaderLabel.Margin = new Padding(4, 0, 4, 0);
            sideLayout.Controls.Add(_agentsHeaderLabel, 0, 0);

            _agentList = new AgentListBox();
            _agentList.Dock = DockStyle.Fill;
            _agentList.Margin = new Padding(0, 2, 0, 2);
            _agentList.SelectedIndexChanged += AgentList_SelectedIndexChanged;
            sideLayout.Controls.Add(_agentList, 0, 1);

            _agentsFootnote = UiTheme.CenteredLabel("اتصال مشفّر TLS 1.2 • مصادقة بمفتاح 256 بت", 8.5F, FontStyle.Regular,
                UiTheme.Dim, UiTheme.Card, false);
            _agentsFootnote.Dock = DockStyle.Fill;
            _agentsFootnote.Margin = new Padding(0);
            sideLayout.Controls.Add(_agentsFootnote, 0, 2);

            // ---- Main files area (left column) ---------------------------------
            TableLayoutPanel mainLayout = new TableLayoutPanel();
            mainLayout.Dock = DockStyle.Fill;
            mainLayout.RightToLeft = RightToLeft.No;
            mainLayout.ColumnCount = 1;
            mainLayout.RowCount = 2;
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 118F));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            mainLayout.BackColor = UiTheme.Background;
            mainLayout.Margin = new Padding(0);
            mainLayout.Padding = new Padding(0);
            _filesPage.Controls.Add(mainLayout, 0, 0);

            DarkCardPanel toolbarCard = UiTheme.CreateCard(UiTheme.Card, UiTheme.Card, UiTheme.Border, 16, 1);
            toolbarCard.Dock = DockStyle.Fill;
            toolbarCard.Margin = new Padding(0);
            toolbarCard.Padding = new Padding(8, 6, 8, 6);
            mainLayout.Controls.Add(toolbarCard, 0, 0);

            TableLayoutPanel toolbarLayout = new TableLayoutPanel();
            toolbarLayout.Dock = DockStyle.Fill;
            toolbarLayout.RightToLeft = RightToLeft.No;
            toolbarLayout.ColumnCount = 1;
            toolbarLayout.RowCount = 2;
            toolbarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            toolbarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
            toolbarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            toolbarLayout.BackColor = UiTheme.Card;
            toolbarLayout.Margin = new Padding(0);
            toolbarLayout.Padding = new Padding(0);
            toolbarCard.Controls.Add(toolbarLayout);

            TableLayoutPanel navLayout = new TableLayoutPanel();
            navLayout.Dock = DockStyle.Fill;
            navLayout.RightToLeft = RightToLeft.No;
            navLayout.ColumnCount = 5;
            navLayout.RowCount = 1;
            navLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 134F));
            navLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104F));
            navLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90F));
            navLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            navLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            navLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            navLayout.BackColor = UiTheme.Card;
            navLayout.Margin = new Padding(0);
            navLayout.Padding = new Padding(0);

            _btnOpenLocal = UiTheme.CreateTintedButton("فتح محليًا", "play",
                Color.FromArgb(14, 48, 62), Color.FromArgb(19, 64, 83), Color.FromArgb(24, 80, 104),
                Color.FromArgb(21, 94, 117), Color.FromArgb(165, 243, 252), Color.FromArgb(103, 232, 249));
            _btnOpenLocal.Font = new Font("Segoe UI", 9.25F, FontStyle.Bold);
            _btnOpenLocal.IconSize = 18;
            _btnOpenLocal.IconSpacing = 6;
            _btnOpenLocal.Dock = DockStyle.Fill;
            _btnOpenLocal.Margin = new Padding(2, 4, 4, 4);
            _btnOpenLocal.Click += BtnOpenLocal_Click;
            _quickTip.SetToolTip(_btnOpenLocal, "تنزيل الملف المحدد وفتحه على جهاز الخادم المحلي فقط");
            navLayout.Controls.Add(_btnOpenLocal, 0, 0);

            _btnRefresh = UiTheme.CreateDarkButton("تحديث", "refresh", Color.FromArgb(125, 211, 252));
            _btnRefresh.Dock = DockStyle.Fill;
            _btnRefresh.Margin = new Padding(2, 4, 4, 4);
            _btnRefresh.Click += BtnRefresh_Click;
            navLayout.Controls.Add(_btnRefresh, 1, 0);

            _btnUp = UiTheme.CreateDarkButton("أعلى", "up", Color.FromArgb(203, 213, 225));
            _btnUp.Dock = DockStyle.Fill;
            _btnUp.Margin = new Padding(4, 4, 4, 4);
            _btnUp.Click += BtnUp_Click;
            navLayout.Controls.Add(_btnUp, 2, 0);

            _pathBar = new DarkPathBar();
            _pathBar.Dock = DockStyle.Fill;
            _pathBar.Margin = new Padding(8, 5, 8, 5);
            navLayout.Controls.Add(_pathBar, 3, 0);

            Label pathLabel = UiTheme.RtlLabel("المسار الحالي:", 9.25F, FontStyle.Bold, UiTheme.Muted, UiTheme.Card, true);
            pathLabel.Anchor = AnchorStyles.None;
            pathLabel.Margin = new Padding(4, 0, 6, 0);
            navLayout.Controls.Add(pathLabel, 4, 0);

            TableLayoutPanel actions = new TableLayoutPanel();
            actions.Dock = DockStyle.Fill;
            actions.RightToLeft = RightToLeft.No;
            actions.ColumnCount = 6;
            actions.RowCount = 1;
            for (int i = 0; i < 6; i++)
            {
                actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16.6667F));
            }
            actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            actions.BackColor = UiTheme.Card;
            actions.Margin = new Padding(0);
            actions.Padding = new Padding(0);

            _btnDelete = UiTheme.CreateTintedButton("حذف", "delete",
                Color.FromArgb(58, 22, 32), Color.FromArgb(78, 30, 43), Color.FromArgb(98, 38, 54),
                Color.FromArgb(127, 29, 46), Color.FromArgb(253, 164, 175), Color.FromArgb(253, 164, 175));
            _btnRename = UiTheme.CreateTintedButton("إعادة تسمية", "rename",
                Color.FromArgb(35, 27, 61), Color.FromArgb(47, 36, 82), Color.FromArgb(59, 45, 104),
                Color.FromArgb(76, 58, 138), Color.FromArgb(196, 181, 253), Color.FromArgb(196, 181, 253));
            _btnNewFolder = UiTheme.CreateTintedButton("مجلد جديد", "newfolder",
                Color.FromArgb(58, 42, 18), Color.FromArgb(76, 55, 24), Color.FromArgb(94, 68, 29),
                Color.FromArgb(133, 77, 14), Color.FromArgb(253, 230, 138), Color.FromArgb(253, 230, 138));
            _btnDownload = UiTheme.CreateGradientButton("تنزيل", "download",
                UiTheme.EmeraldDeep, UiTheme.TealDeep, Color.FromArgb(52, 211, 153), Color.FromArgb(16, 185, 129),
                Color.FromArgb(5, 150, 105), Color.FromArgb(4, 120, 87));
            _btnUpload = UiTheme.CreateGradientButton("رفع ملفات", "upload",
                UiTheme.CyanDeep, UiTheme.Blue, Color.FromArgb(34, 211, 238), Color.FromArgb(96, 165, 250),
                Color.FromArgb(8, 145, 178), UiTheme.BlueDeep);
            _btnPreview = UiTheme.CreateTintedButton("معاينة", "eye",
                Color.FromArgb(14, 34, 66), Color.FromArgb(20, 48, 92), Color.FromArgb(28, 64, 120),
                Color.FromArgb(42, 86, 150), Color.FromArgb(165, 243, 252), Color.FromArgb(165, 243, 252));
            _quickTip.SetToolTip(_btnPreview, "معاينة آمنة للنصوص والصور وملفات PDF دون تشغيل أو فتح خارجي");

            StyleActionButton(_btnDelete);
            StyleActionButton(_btnRename);
            StyleActionButton(_btnNewFolder);
            StyleActionButton(_btnDownload);
            StyleActionButton(_btnPreview);
            StyleActionButton(_btnUpload);

            _btnDelete.Click += BtnDelete_Click;
            _btnRename.Click += BtnRename_Click;
            _btnNewFolder.Click += BtnNewFolder_Click;
            _btnDownload.Click += BtnDownload_Click;
            _btnPreview.Click += BtnPreview_Click;
            _btnUpload.Click += BtnUpload_Click;

            // Visual left-to-right: Delete, Rename, New Folder, Download, Preview, Upload.
            actions.Controls.Add(_btnDelete, 0, 0);
            actions.Controls.Add(_btnRename, 1, 0);
            actions.Controls.Add(_btnNewFolder, 2, 0);
            actions.Controls.Add(_btnDownload, 3, 0);
            actions.Controls.Add(_btnPreview, 4, 0);
            actions.Controls.Add(_btnUpload, 5, 0);

            toolbarLayout.Controls.Add(navLayout, 0, 0);
            toolbarLayout.Controls.Add(actions, 0, 1);

            _fileList = new FileListView();
            _fileList.Dock = DockStyle.Fill;
            _fileList.Margin = new Padding(0, 12, 0, 0);
            _fileList.EmptyText = "لا توجد أجهزة متصلة حاليًا.";
            _fileList.SelectedIndexChanged += FileList_SelectedIndexChanged;
            _fileList.ItemDoubleClick += FileList_ItemDoubleClick;
            _fileList.ItemRightClick += FileList_ItemRightClick;
            mainLayout.Controls.Add(_fileList, 0, 1);

            UpdateEmptyText();
            UpdateFilesUi();
        }

        private static void StyleActionButton(Control button)
        {
            button.Dock = DockStyle.Fill;
            button.Margin = new Padding(4, 6, 4, 6);
        }

        private void OnFilesShown()
        {
            if (_current == null && _agentList != null && _agentList.Items.Count > 0 && !_busy)
            {
                _agentList.SelectedIndex = 0;
            }
            else
            {
                UpdateFilesUi();
            }
        }

        private async void AgentList_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_suppressSelection || _busy || _closing) return;
            ClientSession selected = _agentList.SelectedItem as ClientSession;
            if (ReferenceEquals(selected, _current)) return;

            _current = selected;
            _currentPath = string.Empty;
            _currentLocationId = "shared";
            _currentRootPath = string.Empty;
            _locations.Clear();
            ClearFiles();
            UpdateQuickPaths();
            UpdateFilesUi();
            if (_current == null)
            {
                SetStatus("جاهز");
                return;
            }
            await LoadLocationsAsync(_current, false);
        }

        private RemoteLocation FindLocation(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < _locations.Count; i++)
            {
                if (string.Equals(_locations[i].Id, id, StringComparison.OrdinalIgnoreCase)) return _locations[i];
            }
            return null;
        }

        private async Task<bool> LoadLocationsAsync(ClientSession session, bool showErrorDialog)
        {
            if (_busy || _closing || !ReferenceEquals(session, _current)) return false;
            BeginBusy(true);
            SetStatus("جارٍ تحميل المسارات السريعة...");
            bool ok = false;
            try
            {
                List<RemoteLocation> locations = await Task.Run(delegate { return session.GetLocations(); });
                if (_closing || !ReferenceEquals(session, _current)) return false;
                _locations.Clear();
                _locations.AddRange(locations);
                ok = true;
            }
            catch (RemoteException ex)
            {
                SetStatus("تعذر تحميل المسارات السريعة: " + ex.Message);
                if (showErrorDialog) UiDialogs.ShowError(this, "تعذر تحميل المسارات السريعة:\n" + ex.Message);
            }
            catch (Exception ex)
            {
                SetStatus("انقطع الاتصال: " + ex.Message);
                HandleTransportError(session, ex);
                if (showErrorDialog) UiDialogs.ShowError(this, "انقطع الاتصال بالجهاز:\n" + ex.Message);
            }
            finally
            {
                if (!_closing) EndBusy();
            }

            UpdateQuickPaths();
            if (_closing || !ReferenceEquals(session, _current)) return ok;
            if (!ok || _locations.Count == 0)
            {
                ShowQuickHint("لا توجد مسارات سريعة متاحة على هذا الجهاز.");
                return ok;
            }

            RemoteLocation initial = FindLocation("shared");
            if (initial == null) initial = _locations[0];
            return await SelectLocationAsync(initial.Id, showErrorDialog) && ok;
        }

        private async Task<bool> SelectLocationAsync(string locationId, bool showErrorDialog)
        {
            ClientSession session = _current;
            if (_busy || session == null || _closing) return false;
            RemoteLocation location = FindLocation(locationId);
            if (location == null)
            {
                SetStatus("المسار السريع غير متاح على هذا الجهاز: " + locationId);
                if (showErrorDialog) UiDialogs.ShowError(this, "المسار السريع غير متاح على هذا الجهاز:\n" + locationId);
                return false;
            }

            _currentLocationId = location.Id;
            _currentRootPath = location.Path;
            _currentPath = string.Empty;
            UpdateQuickPaths();
            _pathBar.PathText = DisplayFullPath();
            return await LoadDirectoryAsync(string.Empty, showErrorDialog);
        }

        private async Task<bool> LoadDirectoryAsync(string path, bool showErrorDialog)
        {
            ClientSession session = _current;
            if (session == null || _busy || _closing) return false;

            string target = path ?? string.Empty;
            string locationId = _currentLocationId;
            BeginBusy(true);
            SetStatus("جارٍ تحميل المجلد...");
            if (_fileList.ItemsCount == 0)
            {
                _fileList.EmptyText = "جارٍ تحميل الملفات...";
            }
            bool loaded = false;
            try
            {
                RemoteListing listing = await Task.Run(delegate { return session.List(locationId, target); });
                if (_closing || !ReferenceEquals(session, _current)) return false;

                _currentPath = target;
                PopulateFiles(listing);
                SetStatus(listing.Truncated
                    ? "تم عرض أول " + ProtocolConstants.MaxListEntries.ToString("N0", CultureInfo.InvariantCulture) + " عنصر فقط من هذا المجلد."
                    : "جاهز");
                loaded = true;
            }
            catch (RemoteException ex)
            {
                SetStatus("تعذر فتح المجلد: " + ex.Message);
                if (showErrorDialog) UiDialogs.ShowError(this, "تعذر فتح المجلد:\n" + ex.Message);
                if (_currentPath.Length == 0 && target.Length == 0) ClearFiles();
                else UpdateEmptyText();
            }
            catch (Exception ex)
            {
                SetStatus("انقطع الاتصال: " + ex.Message);
                HandleTransportError(session, ex);
                if (showErrorDialog) UiDialogs.ShowError(this, "انقطع الاتصال بالجهاز:\n" + ex.Message);
            }
            finally
            {
                if (!_closing) EndBusy();
            }
            return loaded;
        }

        private void PopulateFiles(RemoteListing listing)
        {
            List<FileListItem> items = new List<FileListItem>(listing.Entries.Count);
            for (int i = 0; i < listing.Entries.Count; i++)
            {
                RemoteEntry entry = listing.Entries[i];
                FileIconKind iconKind = IconFactory.GetFileKind(entry.Name, entry.IsDirectory);
                string modified = string.Empty;
                try
                {
                    modified = new DateTime(entry.LastWriteUtcTicks, DateTimeKind.Utc)
                        .ToLocalTime()
                        .ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                }
                catch
                {
                    // Leave the date blank if a timestamp is out of range.
                }
                FileListItem item = new FileListItem();
                item.Name = entry.Name;
                item.TypeText = IconFactory.GetFileKindLabel(iconKind);
                item.SizeText = entry.IsDirectory ? string.Empty : FormatSize(entry.Size);
                item.DateText = modified;
                item.IconIndex = (int)iconKind;
                item.Tag = entry;
                items.Add(item);
            }
            _fileList.SetItems(items);
            _pathBar.PathText = DisplayFullPath();
            UpdateEmptyText();
            UpdateFilesUi();
        }

        private void ClearFiles()
        {
            _fileList.ClearItems();
            _pathBar.PathText = DisplayFullPath();
            UpdateEmptyText();
            UpdateFilesUi();
        }

        private void UpdateQuickPaths()
        {
            if (_quickPathsPanel == null) return;
            _quickPathsPanel.SuspendLayout();
            try
            {
                while (_quickPathsPanel.Controls.Count > 0)
                {
                    Control old = _quickPathsPanel.Controls[0];
                    _quickPathsPanel.Controls.RemoveAt(0);
                    old.Dispose();
                }

                if (_current == null)
                {
                    ShowQuickHint("اختر جهازًا متصلًا لعرض مساراته السريعة.");
                    return;
                }
                if (_locations.Count == 0)
                {
                    ShowQuickHint("جارٍ تحميل المسارات السريعة...");
                    return;
                }

                _quickHintLabel.Visible = false;
                for (int i = 0; i < _locations.Count; i++)
                {
                    RemoteLocation loc = _locations[i];
                    string label = GetLocationLabel(loc);
                    string iconKey = GetLocationIcon(loc.Id);
                    bool active = string.Equals(loc.Id, _currentLocationId, StringComparison.OrdinalIgnoreCase);
                    DarkButton button;
                    if (active)
                    {
                        button = UiTheme.CreateGradientButton(label, iconKey,
                            UiTheme.CyanDeep, UiTheme.Blue, Color.FromArgb(34, 211, 238), Color.FromArgb(96, 165, 250),
                            Color.FromArgb(8, 145, 178), UiTheme.BlueDeep);
                    }
                    else
                    {
                        button = UiTheme.CreateTintedButton(label, iconKey,
                            Color.FromArgb(17, 31, 59), Color.FromArgb(26, 45, 86), Color.FromArgb(34, 59, 111),
                            Color.FromArgb(40, 62, 110), Color.FromArgb(203, 213, 225), Color.FromArgb(147, 197, 253));
                    }
                    button.Font = new Font("Segoe UI", 8.75F, FontStyle.Bold);
                    button.CornerRadius = 10;
                    button.IconSize = 16;
                    button.IconSpacing = 6;
                    button.Size = new Size(158, 32);
                    button.Margin = new Padding(2, 2, 2, 2);
                    string chosen = loc.Id;
                    button.Click += async delegate(object sender, EventArgs e)
                    {
                        await SelectLocationAsync(chosen, true);
                    };
                    _quickTip.SetToolTip(button, loc.Path);
                    _quickPathsPanel.Controls.Add(button);
                }
                _quickPathsPanel.Enabled = !_busy && !_closing;
            }
            finally
            {
                _quickPathsPanel.ResumeLayout();
            }
        }

        private void ShowQuickHint(string text)
        {
            _quickHintLabel.Text = text;
            _quickHintLabel.Visible = true;
            _quickHintLabel.BringToFront();
        }

        private static string GetLocationLabel(RemoteLocation loc)
        {
            string id = (loc.Id ?? string.Empty).ToLowerInvariant();
            switch (id)
            {
                case "shared": return "المجلد المشترك";
                case "desktop": return "سطح المكتب";
                case "documents": return "المستندات";
                case "downloads": return "التنزيلات";
                case "temp": return "الملفات المؤقتة";
                case "userprofile": return "مجلد المستخدم";
                case "appdata": return "بيانات التطبيقات";
                case "windows": return "مجلد Windows";
                case "programfiles": return "Program Files";
                case "programfilesx86": return "Program Files (x86)";
            }
            if (id.StartsWith("drive:", StringComparison.Ordinal) && id.Length >= 7)
            {
                return "القرص " + id.Substring(6, 1).ToUpperInvariant() + ":\\";
            }
            return loc.Id;
        }

        private static string GetLocationIcon(string id)
        {
            string key = (id ?? string.Empty).ToLowerInvariant();
            switch (key)
            {
                case "shared": return "folder";
                case "desktop": return "desktop";
                case "documents": return "document";
                case "downloads": return "download";
                case "temp": return "temp";
                case "userprofile": return "person";
                case "appdata": return "settings";
                case "windows": return "window";
                case "programfiles": return "apps";
                case "programfilesx86": return "apps";
            }
            if (key.StartsWith("drive:", StringComparison.Ordinal)) return "drive";
            return "folder";
        }

        private string DisplayFullPath()
        {
            if (string.IsNullOrEmpty(_currentRootPath)) return "\\";
            if (string.IsNullOrEmpty(_currentPath)) return _currentRootPath;
            return _currentRootPath.TrimEnd('\\') + "\\" + _currentPath;
        }

        private void UpdateEmptyText()
        {
            if (_closing) return;
            string text;
            if (_fileList.ItemsCount > 0)
            {
                text = string.Empty;
            }
            else if (_current == null)
            {
                text = _agentList != null && _agentList.Items.Count == 0
                    ? "لا توجد أجهزة متصلة حاليًا.\nشغّل الوكيل (FileManagerAgent.exe) بجوار ملف agent.ini وسيظهر هنا تلقائيًا."
                    : "لا يوجد جهاز محدد.\nاختر جهازًا متصلًا من القائمة لعرض ملفاته.";
            }
            else
            {
                text = "هذا المجلد فارغ.";
            }
            _fileList.EmptyText = text;
        }

        private RemoteEntry SelectedEntry
        {
            get
            {
                FileListItem item = _fileList != null ? _fileList.SelectedItem : null;
                return item != null ? item.Tag as RemoteEntry : null;
            }
        }

        private void UpdateFilesUi()
        {
            if (_closing || _btnDownload == null) return;
            bool connected = _current != null;
            RemoteEntry selected = SelectedEntry;
            _agentList.Enabled = !_busy && !_closing;
            if (_quickPathsPanel != null) _quickPathsPanel.Enabled = !_busy && !_closing && connected;
            if (_quickHintLabel != null) _quickHintLabel.Enabled = !_closing;
            _btnUp.Enabled = !_busy && connected && _currentPath.Length > 0;
            _btnRefresh.Enabled = !_busy && connected;
            _btnOpenLocal.Enabled = !_busy && connected && selected != null && !selected.IsDirectory;
            _btnDownload.Enabled = !_busy && connected && selected != null && !selected.IsDirectory;
            _btnPreview.Enabled = !_busy && connected && selected != null && !selected.IsDirectory;
            _btnUpload.Enabled = !_busy && connected;
            _btnNewFolder.Enabled = !_busy && connected;
            _btnRename.Enabled = !_busy && connected && selected != null;
            _btnDelete.Enabled = !_busy && connected && selected != null;
        }

        private void HandleTransportError(ClientSession session, Exception ex)
        {
            try
            {
                if (!session.IsClosed) session.Close("Connection error: " + ex.Message);
            }
            catch
            {
                // Ignore errors while closing an already broken connection.
            }
            RemoveSession(session);
        }

        private void FileList_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateFilesUi();
        }

        private async void FileList_ItemDoubleClick(object sender, FileListItemEventArgs e)
        {
            RemoteEntry entry = e.Item != null ? e.Item.Tag as RemoteEntry : SelectedEntry;
            if (_busy || _current == null || entry == null) return;
            if (entry.IsDirectory)
            {
                await LoadDirectoryAsync(CombineRelative(_currentPath, entry.Name), true);
            }
            else
            {
                await DownloadSelectedAsync();
            }
        }

        private async void BtnUp_Click(object sender, EventArgs e)
        {
            if (_busy || _current == null || _currentPath.Length == 0) return;
            await LoadDirectoryAsync(ParentRelative(_currentPath), true);
        }

        private async void BtnRefresh_Click(object sender, EventArgs e)
        {
            if (_busy || _current == null) return;
            await LoadDirectoryAsync(_currentPath, true);
        }

        private async void BtnDownload_Click(object sender, EventArgs e)
        {
            await DownloadSelectedAsync();
        }

        private async void BtnPreview_Click(object sender, EventArgs e)
        {
            await PreviewSelectedAsync();
        }

        /// <summary>
        /// Fetches a bounded, read-only preview of the selected file into memory and
        /// shows it in the dark preview dialog. Nothing is executed or opened externally.
        /// </summary>
        private async Task PreviewSelectedAsync()
        {
            ClientSession session = _current;
            RemoteEntry entry = SelectedEntry;
            if (_busy || session == null || entry == null || entry.IsDirectory) return;

            string locationId = _currentLocationId;
            string fileName = entry.Name;
            string remoteRelative = CombineRelative(_currentPath, entry.Name);
            string directoryPath = DisplayFullPath();
            string fullFilePath = directoryPath.EndsWith("\\", StringComparison.Ordinal)
                ? directoryPath + fileName
                : directoryPath + "\\" + fileName;
            PreviewKind kind = PreviewLoader.Classify(fileName);
            int maxBytes = PreviewLoader.MaxBytesFor(kind);
            long sizeHint = entry.Size;

            BeginBusy(true);
            SetStatus("جارٍ تحميل المعاينة: " + fileName);
            FilePreviewContent content = null;
            string error = null;
            try
            {
                content = await Task.Run(delegate
                {
                    if ((kind == PreviewKind.Image || kind == PreviewKind.Pdf) && sizeHint > maxBytes)
                    {
                        return PreviewLoader.BuildLimitMessage(kind, sizeHint, maxBytes);
                    }
                    RemotePreview preview = session.Preview(locationId, remoteRelative, maxBytes);
                    return PreviewLoader.BuildContent(fileName, kind, preview);
                });
            }
            catch (RemoteException ex)
            {
                error = ex.Message;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                HandleTransportError(session, ex);
            }
            finally
            {
                if (_busy) EndBusy();
            }

            if (_closing) return;
            if (error != null)
            {
                SetStatus("تعذر تحميل المعاينة: " + error);
                UiDialogs.ShowError(this, "تعذر تحميل المعاينة:\n" + error);
                return;
            }
            if (content == null) return;
            if (!ReferenceEquals(session, _current) || session.IsClosed)
            {
                if (content.Image != null) content.Image.Dispose();
                return;
            }

            SetStatus("جاهز");
            try
            {
                FilePreviewDialog.ShowPreview(this, content, fileName, fullFilePath);
            }
            finally
            {
                if (content.Image != null)
                {
                    content.Image.Dispose();
                    content.Image = null;
                }
            }
        }

        private async Task DownloadSelectedAsync()
        {
            ClientSession session = _current;
            RemoteEntry entry = SelectedEntry;
            if (_busy || session == null || entry == null || entry.IsDirectory) return;

            string localPath;
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "حفظ الملف في الجهاز المحلي";
                dialog.FileName = entry.Name;
                dialog.Filter = "كل الملفات (*.*)|*.*";
                dialog.OverwritePrompt = true;
                dialog.AddExtension = false;
                dialog.RestoreDirectory = true;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                localPath = dialog.FileName;
            }

            string remoteRelative = CombineRelative(_currentPath, entry.Name);
            string fileName = entry.Name;
            string locationId = _currentLocationId;
            IProgress<TransferProgress> progress = new Progress<TransferProgress>(delegate(TransferProgress p)
            {
                UpdateTransferDisplay(false, p);
            });

            BeginBusy(false);
            SetStatus("تنزيل: " + fileName);
            try
            {
                await Task.Run(delegate
                {
                    session.Download(locationId, remoteRelative, localPath, delegate(long done, long total)
                    {
                        progress.Report(new TransferProgress(fileName, done, total, 1, 1));
                    });
                });
                SetStatus("تم تنزيل الملف: " + fileName + "  ←  " + localPath);
            }
            catch (RemoteException ex)
            {
                SetStatus("تعذر تنزيل الملف: " + ex.Message);
                EndBusy();
                UiDialogs.ShowError(this, "تعذر تنزيل الملف:\n" + ex.Message);
                return;
            }
            catch (Exception ex)
            {
                SetStatus("فشل تنزيل الملف: " + ex.Message);
                HandleTransportError(session, ex);
                EndBusy();
                UiDialogs.ShowError(this, "فشل تنزيل الملف:\n" + ex.Message);
                return;
            }
            finally
            {
                if (_busy) EndBusy();
            }
        }

        private static readonly HashSet<string> RiskyLocalOpenExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".com", ".bat", ".cmd", ".scr", ".pif", ".msi", ".msp", ".ps1", ".psm1", ".psd1",
            ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta", ".lnk", ".reg", ".cpl", ".jar",
            ".msc", ".gadget", ".application", ".appref-ms", ".docm", ".dotm", ".xlsm", ".xltm", ".xlsb",
            ".pptm", ".potm", ".ppsm", ".ade", ".adp", ".chm", ".url", ".scf", ".inf", ".settingcontent-ms",
            ".library-ms", ".wsc", ".sct", ".shb", ".shs", ".vb", ".ws", ".vsmacros"
        };

        private async void BtnOpenLocal_Click(object sender, EventArgs e)
        {
            await OpenSelectedLocallyAsync();
        }

        /// <summary>
        /// Downloads the selected remote file into a per-open folder under the local
        /// Temp directory and opens it with this computer's default application.
        /// Nothing is executed on the remote device.
        /// </summary>
        private async Task OpenSelectedLocallyAsync()
        {
            ClientSession session = _current;
            RemoteEntry entry = SelectedEntry;
            if (_busy || session == null || entry == null || entry.IsDirectory) return;

            string extension = Path.GetExtension(entry.Name) ?? string.Empty;
            if (RiskyLocalOpenExtensions.Contains(extension))
            {
                if (!UiDialogs.ConfirmLocalOpen(this, entry.Name)) return;
            }

            string locationId = _currentLocationId;
            string remoteRelative = CombineRelative(_currentPath, entry.Name);
            string fileName = entry.Name;
            string localFile;
            try
            {
                string openRoot = Path.Combine(Path.GetTempPath(), "RemoteFileManager", "LocalOpen");
                Directory.CreateDirectory(openRoot);
                CleanupOldLocalOpenFolders(openRoot);
                string openDir = Path.Combine(openRoot, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(openDir);
                localFile = BuildLocalOpenPath(openDir, fileName);
            }
            catch (Exception ex)
            {
                SetStatus("تعذر تجهيز مجلد الفتح المحلي: " + ex.Message);
                UiDialogs.ShowError(this, "تعذر تجهيز مجلد الفتح المحلي:\n" + ex.Message);
                return;
            }

            IProgress<TransferProgress> progress = new Progress<TransferProgress>(delegate(TransferProgress p)
            {
                UpdateTransferDisplay(false, p);
            });
            string errorMessage = null;
            BeginBusy(false);
            SetStatus("تنزيل لفتحه محليًا: " + fileName);
            try
            {
                await Task.Run(delegate
                {
                    session.Download(locationId, remoteRelative, localFile, delegate(long done, long total)
                    {
                        progress.Report(new TransferProgress(fileName, done, total, 1, 1));
                    });
                });

                SetStatus("جارٍ فتح الملف على جهاز الخادم: " + fileName);
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = localFile;
                info.WorkingDirectory = Path.GetDirectoryName(localFile);
                info.UseShellExecute = true;
                Process.Start(info);
                SetStatus("تم فتح الملف محليًا على جهاز الخادم: " + localFile);
            }
            catch (RemoteException ex)
            {
                errorMessage = "تعذر تنزيل الملف:\n" + ex.Message;
                SetStatus("تعذر تنزيل الملف: " + ex.Message);
            }
            catch (Exception ex)
            {
                errorMessage = "تعذر فتح الملف محليًا:\n" + ex.Message;
                SetStatus("تعذر الفتح المحلي: " + ex.Message);
                if (session.IsClosed) HandleTransportError(session, ex);
            }
            finally
            {
                if (_busy) EndBusy();
            }

            if (errorMessage != null) UiDialogs.ShowError(this, errorMessage);
        }

        private static string BuildLocalOpenPath(string openDirectory, string remoteFileName)
        {
            string safeName = Path.GetFileName(remoteFileName ?? string.Empty);
            if (string.IsNullOrEmpty(safeName)) safeName = "file";
            string path = Path.Combine(openDirectory, safeName);
            if (path.Length <= 250) return path;

            string extension = Path.GetExtension(safeName);
            string baseName = Path.GetFileNameWithoutExtension(safeName);
            int maxBase = 240 - openDirectory.Length - 1 - extension.Length;
            if (maxBase < 1) maxBase = 1;
            if (baseName.Length > maxBase) baseName = baseName.Substring(0, maxBase);
            return Path.Combine(openDirectory, baseName + extension);
        }

        private static void CleanupOldLocalOpenFolders(string openRoot)
        {
            try
            {
                DateTime cutoff = DateTime.UtcNow.AddDays(-1);
                string[] directories = Directory.GetDirectories(openRoot);
                for (int i = 0; i < directories.Length; i++)
                {
                    try
                    {
                        DirectoryInfo info = new DirectoryInfo(directories[i]);
                        if (info.LastWriteTimeUtc >= cutoff) continue;
                        if ((info.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        info.Delete(true);
                    }
                    catch
                    {
                        // Best-effort cleanup of an old staging folder.
                    }
                }
            }
            catch
            {
                // Cleanup is best-effort.
            }
        }

        private async void BtnUpload_Click(object sender, EventArgs e)
        {
            ClientSession session = _current;
            if (_busy || session == null) return;

            string[] files;
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "اختر الملفات التي تريد رفعها";
                dialog.Multiselect = true;
                dialog.CheckFileExists = true;
                dialog.Filter = "كل الملفات (*.*)|*.*";
                dialog.RestoreDirectory = true;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                files = dialog.FileNames;
            }

            string targetDir = _currentPath;
            string locationId = _currentLocationId;
            int uploaded = 0;
            string errorMessage = null;
            BeginBusy(false);
            try
            {
                for (int i = 0; i < files.Length; i++)
                {
                    string localFile = files[i];
                    string fileName = Path.GetFileName(localFile);
                    string remoteRelative = CombineRelative(targetDir, fileName);
                    int index = i + 1;
                    int count = files.Length;
                    string progressName = fileName;
                    IProgress<TransferProgress> progress = new Progress<TransferProgress>(delegate(TransferProgress p)
                    {
                        UpdateTransferDisplay(true, p);
                    });

                    SetStatus("رفع (" + index.ToString(CultureInfo.InvariantCulture) + "/" +
                        count.ToString(CultureInfo.InvariantCulture) + "): " + fileName);
                    await Task.Run(delegate
                    {
                        session.Upload(localFile, locationId, remoteRelative, delegate(long done, long total)
                        {
                            progress.Report(new TransferProgress(progressName, done, total, index, count));
                        });
                    });
                    uploaded++;
                }
                SetStatus("تم رفع " + uploaded.ToString(CultureInfo.InvariantCulture) + " ملف بنجاح.");
            }
            catch (RemoteException ex)
            {
                errorMessage = ex.Message;
                SetStatus("تعذر رفع الملفات: " + ex.Message);
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                SetStatus("فشل رفع الملفات: " + ex.Message);
                HandleTransportError(session, ex);
            }
            finally
            {
                if (_busy) EndBusy();
            }

            if (errorMessage != null) UiDialogs.ShowError(this, "تعذر رفع الملفات:\n" + errorMessage);

            if (!_closing && ReferenceEquals(session, _current) && !session.IsClosed)
            {
                bool reloaded = await LoadDirectoryAsync(targetDir, false);
                if (reloaded)
                {
                    SetStatus(errorMessage == null
                        ? "تم رفع " + uploaded.ToString(CultureInfo.InvariantCulture) + " ملف بنجاح."
                        : "تعذر رفع الملفات: " + errorMessage);
                }
            }
        }

        private async void BtnNewFolder_Click(object sender, EventArgs e)
        {
            ClientSession session = _current;
            if (_busy || session == null) return;

            string name = PromptDialog.Show(this, "مجلد جديد", "اسم المجلد الجديد:", "مجلد جديد");
            if (name == null) return;

            string targetDir = _currentPath;
            string relative = CombineRelative(targetDir, name);
            string locationId = _currentLocationId;
            string error = null;
            BeginBusy(true);
            SetStatus("جارٍ إنشاء المجلد...");
            try
            {
                await Task.Run(delegate { session.MakeDirectory(locationId, relative); });
            }
            catch (RemoteException ex)
            {
                error = ex.Message;
            }
            catch (Exception ex)
            {
                error = "انقطع الاتصال: " + ex.Message;
                HandleTransportError(session, ex);
            }
            finally
            {
                if (_busy) EndBusy();
            }

            if (error != null)
            {
                SetStatus("تعذر إنشاء المجلد: " + error);
                UiDialogs.ShowError(this, "تعذر إنشاء المجلد:\n" + error);
                return;
            }
            if (await LoadDirectoryAsync(targetDir, false))
            {
                SetStatus("تم إنشاء المجلد: " + name);
            }
        }

        private async void BtnRename_Click(object sender, EventArgs e)
        {
            ClientSession session = _current;
            RemoteEntry entry = SelectedEntry;
            if (_busy || session == null || entry == null) return;

            string newName = PromptDialog.Show(this, "إعادة تسمية", "الاسم الجديد:", entry.Name);
            if (newName == null || string.Equals(newName, entry.Name, StringComparison.Ordinal)) return;

            string targetDir = _currentPath;
            string relative = CombineRelative(targetDir, entry.Name);
            string locationId = _currentLocationId;
            string error = null;
            BeginBusy(true);
            SetStatus("جارٍ إعادة التسمية...");
            try
            {
                await Task.Run(delegate { session.Rename(locationId, relative, newName); });
            }
            catch (RemoteException ex)
            {
                error = ex.Message;
            }
            catch (Exception ex)
            {
                error = "انقطع الاتصال: " + ex.Message;
                HandleTransportError(session, ex);
            }
            finally
            {
                if (_busy) EndBusy();
            }

            if (error != null)
            {
                SetStatus("تعذر إعادة التسمية: " + error);
                UiDialogs.ShowError(this, "تعذر إعادة التسمية:\n" + error);
                return;
            }
            if (await LoadDirectoryAsync(targetDir, false))
            {
                SetStatus("تمت إعادة التسمية إلى: " + newName);
                SelectFileByName(newName);
            }
        }

        private async void BtnDelete_Click(object sender, EventArgs e)
        {
            ClientSession session = _current;
            RemoteEntry entry = SelectedEntry;
            if (_busy || session == null || entry == null) return;

            string confirmText = entry.IsDirectory
                ? "سيتم حذف المجلد وكل ما بداخله نهائيًا:\n\n" + entry.Name + "\n\nهل أنت متأكد؟"
                : "سيتم حذف الملف نهائيًا:\n\n" + entry.Name + "\n\nهل أنت متأكد؟";
            if (!UiDialogs.ConfirmDelete(this, confirmText)) return;

            string targetDir = _currentPath;
            string relative = CombineRelative(targetDir, entry.Name);
            bool recursive = entry.IsDirectory;
            string locationId = _currentLocationId;
            string error = null;
            BeginBusy(true);
            SetStatus("جارٍ الحذف...");
            try
            {
                await Task.Run(delegate { session.Delete(locationId, relative, recursive); });
            }
            catch (RemoteException ex)
            {
                error = ex.Message;
            }
            catch (Exception ex)
            {
                error = "انقطع الاتصال: " + ex.Message;
                HandleTransportError(session, ex);
            }
            finally
            {
                if (_busy) EndBusy();
            }

            if (error != null)
            {
                SetStatus("تعذر الحذف: " + error);
                UiDialogs.ShowError(this, "تعذر الحذف:\n" + error);
                return;
            }
            if (await LoadDirectoryAsync(targetDir, false))
            {
                SetStatus("تم الحذف: " + entry.Name);
            }
        }

        private void SelectFileByName(string name)
        {
            _fileList.SelectByName(name);
            UpdateFilesUi();
        }

        private void UpdateTransferDisplay(bool upload, TransferProgress p)
        {
            if (_closing || !_busy || _statusProgress.Indeterminate) return;
            int percent;
            if (p.Total > 0)
            {
                long raw = (p.Done * 100L) / p.Total;
                percent = (int)Math.Max(0L, Math.Min(100L, raw));
            }
            else
            {
                percent = 100;
            }
            SetBusyProgress(percent);
            string action = upload ? "رفع" : "تنزيل";
            string counter = p.Count > 1
                ? " (" + p.Index.ToString(CultureInfo.InvariantCulture) + "/" + p.Count.ToString(CultureInfo.InvariantCulture) + ")"
                : string.Empty;
            SetStatus(action + counter + ": " + p.FileName + " — " +
                percent.ToString(CultureInfo.InvariantCulture) + "% (" +
                FormatSize(p.Done) + " / " + FormatSize(p.Total) + ")");
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 0) bytes = 0;
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            double value = bytes / 1024.0;
            string[] units = new string[] { "KB", "MB", "GB", "TB" };
            int unit = 0;
            while (value >= 1024.0 && unit < units.Length - 1)
            {
                value /= 1024.0;
                unit++;
            }
            string format = value >= 100.0 ? "0" : "0.0";
            return value.ToString(format, CultureInfo.InvariantCulture) + " " + units[unit];
        }

        private static string CombineRelative(string directory, string name)
        {
            return string.IsNullOrEmpty(directory) ? name : directory + "\\" + name;
        }

        private static string ParentRelative(string directory)
        {
            if (string.IsNullOrEmpty(directory)) return string.Empty;
            int index = directory.LastIndexOf('\\');
            return index < 0 ? string.Empty : directory.Substring(0, index);
        }

        private static string DisplayPath(string relative)
        {
            return "\\" + (relative ?? string.Empty);
        }

        // ---- Right-click context menu ----------------------------------------

        private void FileList_ItemRightClick(object sender, FileListItemEventArgs e)
        {
            RemoteEntry entry = e.Item != null ? e.Item.Tag as RemoteEntry : null;
            if (entry == null) return;

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.BackColor = Color.FromArgb(17, 29, 54);
            menu.ForeColor = UiTheme.Text;
            menu.Font = new Font("Segoe UI", 9.5F);
            menu.Renderer = new DarkMenuRenderer();
            menu.RightToLeft = RightToLeft.Yes;
            menu.ShowImageMargin = true;

            if (!entry.IsDirectory)
            {
                ToolStripMenuItem previewItem = new ToolStripMenuItem("معاينة");
                previewItem.Image = IconFactory.GetMenuIcon("eye", Color.FromArgb(165, 243, 252));
                previewItem.Click += delegate { BtnPreview_Click(null, EventArgs.Empty); };
                menu.Items.Add(previewItem);

                ToolStripMenuItem runItem = new ToolStripMenuItem("تشغيل الملف");
                runItem.ForeColor = Color.FromArgb(34, 211, 238);
                runItem.Image = IconFactory.GetMenuIcon("player-play", Color.FromArgb(34, 211, 238));
                runItem.Click += delegate { RunRemoteFile(entry); };
                menu.Items.Add(runItem);

                menu.Items.Add(new ToolStripSeparator());
            }

            if (!entry.IsDirectory)
            {
                ToolStripMenuItem downloadItem = new ToolStripMenuItem("تنزيل");
                downloadItem.Image = IconFactory.GetMenuIcon("download", UiTheme.Cyan);
                downloadItem.Click += delegate { BtnDownload_Click(null, EventArgs.Empty); };
                menu.Items.Add(downloadItem);

                ToolStripMenuItem openItem = new ToolStripMenuItem("فتح محليًا");
                openItem.Image = IconFactory.GetMenuIcon("play", UiTheme.Cyan);
                openItem.Click += delegate { BtnOpenLocal_Click(null, EventArgs.Empty); };
                menu.Items.Add(openItem);

                menu.Items.Add(new ToolStripSeparator());
            }

            ToolStripMenuItem renameItem = new ToolStripMenuItem("إعادة تسمية");
            renameItem.Image = IconFactory.GetMenuIcon("pencil", UiTheme.Text);
            renameItem.Click += delegate { BtnRename_Click(null, EventArgs.Empty); };
            menu.Items.Add(renameItem);

            ToolStripMenuItem deleteItem = new ToolStripMenuItem("حذف");
            deleteItem.ForeColor = Color.FromArgb(248, 113, 113);
            deleteItem.Image = IconFactory.GetMenuIcon("trash", Color.FromArgb(248, 113, 113));
            deleteItem.Click += delegate { BtnDelete_Click(null, EventArgs.Empty); };
            menu.Items.Add(deleteItem);

            Point screenPt = _fileList.PointToScreen(new Point(
                _fileList.Width / 2,
                _fileList.PointToClient(Cursor.Position).Y));
            menu.Show(screenPt);
        }

        private void RunRemoteFile(RemoteEntry entry)
        {
            if (_busy || entry == null || entry.IsDirectory) return;
            ClientSession session = _current;
            if (session == null || session.IsClosed) return;

            string fullPath = string.IsNullOrEmpty(_currentPath)
                ? entry.Name
                : _currentPath + "\\" + entry.Name;

            string ext = System.IO.Path.GetExtension(entry.Name).ToLowerInvariant();

            // Determine the shell and command based on file extension
            string shell;
            string command;
            if (ext == ".ps1")
            {
                shell = "powershell";
                command = "& \"" + fullPath.Replace("\"", "`\"") + "\"";
            }
            else if (ext == ".bat" || ext == ".cmd")
            {
                shell = "cmd";
                command = "\"" + fullPath + "\"";
            }
            else if (ext == ".exe" || ext == ".com")
            {
                shell = "cmd";
                command = "\"" + fullPath + "\"";
            }
            else if (ext == ".py")
            {
                shell = "cmd";
                command = "python \"" + fullPath + "\"";
            }
            else if (ext == ".js")
            {
                shell = "cmd";
                command = "node \"" + fullPath + "\"";
            }
            else if (ext == ".vbs")
            {
                shell = "cmd";
                command = "cscript //nologo \"" + fullPath + "\"";
            }
            else
            {
                shell = "cmd";
                command = "\"" + fullPath + "\"";
            }

            string msg = "هل تريد تشغيل هذا الملف على الجهاز البعيد؟\n\n" +
                entry.Name + "\n\nShell: " + shell + "\nCommand: " + command;

            DialogResult dr = MessageBox.Show(this, msg, "تشغيل ملف عن بُعد",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);

            if (dr != DialogResult.Yes) return;

            _busy = true;
            SetStatus("جاري تشغيل " + entry.Name + " ...");
            UpdateFilesUi();

            ThreadPool.QueueUserWorkItem(delegate
            {
                string[] result = null;
                string errorMsg = null;
                try
                {
                    result = session.RemoteExec(shell, command, 30);
                }
                catch (RemoteException rex)
                {
                    errorMsg = rex.Message;
                }
                catch (Exception ex)
                {
                    errorMsg = "خطأ: " + ex.Message;
                }

                if (!_closing && IsHandleCreated)
                {
                    BeginInvoke(new Action(delegate
                    {
                        _busy = false;
                        UpdateFilesUi();

                        if (errorMsg != null)
                        {
                            SetStatus("فشل تشغيل الملف.");
                            MessageBox.Show(this, errorMsg, "خطأ", MessageBoxButtons.OK, MessageBoxIcon.Error,
                                MessageBoxDefaultButton.Button1,
                                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                        }
                        else if (result != null && result.Length >= 4)
                        {
                            int exitCode;
                            int.TryParse(result[0], System.Globalization.NumberStyles.Any,
                                System.Globalization.CultureInfo.InvariantCulture, out exitCode);
                            bool timedOut = result[1] == "1";
                            bool truncated = result[2] == "1";
                            string output = result[3];

                            StringBuilder sb = new StringBuilder();
                            sb.AppendLine("نتيجة تشغيل: " + entry.Name);
                            sb.AppendLine("Exit Code: " + exitCode);
                            if (timedOut) sb.AppendLine("⚠ تم إيقاف التنفيذ: تجاوز المهلة.");
                            if (truncated) sb.AppendLine("⚠ تم قطع المخرجات.");
                            sb.AppendLine();
                            if (!string.IsNullOrEmpty(output))
                            {
                                if (output.Length > 2000) output = output.Substring(0, 2000) + "\n... (truncated)";
                                sb.Append(output);
                            }
                            else
                            {
                                sb.Append("(لا توجد مخرجات)");
                            }

                            SetStatus(exitCode == 0 ? "تم تشغيل الملف بنجاح." : "فشل تشغيل الملف — Exit: " + exitCode);
                            MessageBox.Show(this, sb.ToString(), "نتيجة التشغيل — " + entry.Name,
                                MessageBoxButtons.OK,
                                exitCode == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning,
                                MessageBoxDefaultButton.Button1,
                                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                        }
                    }));
                }
            });
        }
    }
}

