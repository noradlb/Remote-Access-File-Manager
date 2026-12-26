using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    internal sealed partial class ServerForm
    {
        private const string DefaultSharedFolder = @"%USERPROFILE%\RemoteFileManagerShared";

        private TableLayoutPanel _builderPage;
        private DarkTextBox _bHost;
        private DarkTextBox _bPort;
        private DarkTextBox _bDisplayName;
        private DarkTextBox _bSharedFolder;
        private DarkTextBox _bOutputRoot;
        private DarkCheckBox _bZip;
        private DarkButton _bBuildButton;
        private DarkButton _bResetButton;
        private DarkButton _bBrowseButton;
        private DarkButton _bOpenOutputButton;
        private DarkButton _bCopyPathButton;
        private FlowLayoutPanel _bIpChips;
        private Label _bErrorLabel;
        private Label _bInfoAddress;
        private Label _bInfoFingerprint;
        private Label _bInfoToken;
        private Label _bInfoPortState;
        private Label _bResultStatus;
        private Label _bResultMessage;
        private DarkTextBox _bResultPathValue;
        private DarkTextBox _bResultZipValue;
        private string _lastBuildDirectory = string.Empty;
        private string _lastBuildZip = string.Empty;
        private string _lastListenInfo;
        private byte[] _agentTemplate;

        private void BuildBuilderPage()
        {
            _builderPage = new TableLayoutPanel();
            _builderPage.Dock = DockStyle.Fill;
            _builderPage.RightToLeft = RightToLeft.No;
            _builderPage.ColumnCount = 2;
            _builderPage.RowCount = 1;
            _builderPage.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 356F));
            _builderPage.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _builderPage.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _builderPage.BackColor = UiTheme.Background;
            _builderPage.Padding = new Padding(14, 14, 14, 14);
            _builderPage.Margin = new Padding(0);
            _workspace.Controls.Add(_builderPage);

            // ---- Left column: connection info + build result --------------------
            TableLayoutPanel sideStack = new TableLayoutPanel();
            sideStack.Dock = DockStyle.Fill;
            sideStack.RightToLeft = RightToLeft.No;
            sideStack.ColumnCount = 1;
            sideStack.RowCount = 2;
            sideStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            sideStack.RowStyles.Add(new RowStyle(SizeType.Absolute, 272F));
            sideStack.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            sideStack.BackColor = UiTheme.Background;
            sideStack.Margin = new Padding(0, 0, 14, 0);
            sideStack.Padding = new Padding(0);
            _builderPage.Controls.Add(sideStack, 0, 0);

            DarkCardPanel infoCard = new DarkCardPanel();
            infoCard.Dock = DockStyle.Fill;
            infoCard.Margin = new Padding(0);
            infoCard.Padding = new Padding(14, 10, 14, 10);
            infoCard.FillColor = UiTheme.Card;
            infoCard.FillGradientColor = UiTheme.Card;
            infoCard.BorderColor = UiTheme.Border;
            infoCard.BorderThickness = 1;
            infoCard.BorderRadius = 18;
            infoCard.ShowShadow = true;
            infoCard.ShadowSize = 14;
            infoCard.ShadowOffsetY = 3;
            infoCard.ShadowColor = Color.FromArgb(80, 0, 0, 0);
            infoCard.RightToLeft = RightToLeft.No;
            sideStack.Controls.Add(infoCard, 0, 0);

            TableLayoutPanel infoLayout = new TableLayoutPanel();
            infoLayout.Dock = DockStyle.Fill;
            infoLayout.RightToLeft = RightToLeft.No;
            infoLayout.ColumnCount = 1;
            infoLayout.RowCount = 6;
            infoLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            infoLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            infoLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            infoLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            infoLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            infoLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            infoLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            infoLayout.BackColor = UiTheme.Card;
            infoLayout.Margin = new Padding(0);
            infoLayout.Padding = new Padding(0);
            infoCard.Controls.Add(infoLayout);

            TableLayoutPanel infoHeaderLayout = new TableLayoutPanel();
            infoHeaderLayout.Dock = DockStyle.Fill;
            infoHeaderLayout.RightToLeft = RightToLeft.No;
            infoHeaderLayout.ColumnCount = 2;
            infoHeaderLayout.RowCount = 1;
            infoHeaderLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            infoHeaderLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 142F));
            infoHeaderLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            infoHeaderLayout.BackColor = UiTheme.Card;
            infoHeaderLayout.Margin = new Padding(0);
            infoHeaderLayout.Padding = new Padding(0);

            Label infoHeader = UiTheme.RtlLabel("معلومات الاتصال", 11.5F, FontStyle.Bold, UiTheme.Text, UiTheme.Card, false);
            infoHeader.Dock = DockStyle.Fill;
            infoHeader.Margin = new Padding(2, 0, 2, 0);
            infoHeaderLayout.Controls.Add(infoHeader, 0, 0);

            DarkButton listenSettingsButton = UiTheme.CreateDarkButton("إعدادات الاستماع", "refresh", Color.FromArgb(125, 211, 252));
            listenSettingsButton.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            listenSettingsButton.CornerRadius = 9;
            listenSettingsButton.Dock = DockStyle.Fill;
            listenSettingsButton.Margin = new Padding(6, 3, 0, 3);
            listenSettingsButton.Click += delegate { OpenListenSettings(); };
            infoHeaderLayout.Controls.Add(listenSettingsButton, 1, 0);
            infoLayout.Controls.Add(infoHeaderLayout, 0, 0);

            Label addressValue;
            TableLayoutPanel addressBlock = CreateInfoBlock("الخادم يستمع على", out addressValue);
            _bInfoAddress = addressValue;
            infoLayout.Controls.Add(addressBlock, 0, 1);

            Label fingerprintValue;
            TableLayoutPanel fingerprintBlock = CreateInfoBlock("بصمة الشهادة (SHA-256)", out fingerprintValue);
            _bInfoFingerprint = fingerprintValue;
            infoLayout.Controls.Add(fingerprintBlock, 0, 2);

            Label tokenValue;
            TableLayoutPanel tokenBlock = CreateInfoBlock("المفتاح المشترك", out tokenValue);
            _bInfoToken = tokenValue;
            infoLayout.Controls.Add(tokenBlock, 0, 3);

            _bInfoPortState = UiTheme.RtlLabel(string.Empty, 9F, FontStyle.Bold, UiTheme.Success, UiTheme.Card, false);
            _bInfoPortState.Dock = DockStyle.Fill;
            _bInfoPortState.AutoEllipsis = true;
            _bInfoPortState.Margin = new Padding(2, 2, 2, 0);
            infoLayout.Controls.Add(_bInfoPortState, 0, 4);

            Label infoNote = UiTheme.RtlLabel(
                "غيّر منفذ أو عنوان استماع الخادم من زر «إعدادات الاستماع» أعلاه. أو أدخل منفذًا مختلفًا هنا عند استخدام NAT أو VPN.",
                8.5F, FontStyle.Regular, UiTheme.Muted, UiTheme.Card, false);
            infoNote.Dock = DockStyle.Fill;
            infoNote.Margin = new Padding(2, 2, 2, 0);
            infoLayout.Controls.Add(infoNote, 0, 5);

            // Result card.
            DarkCardPanel resultCard = new DarkCardPanel();
            resultCard.Dock = DockStyle.Fill;
            resultCard.Margin = new Padding(0, 14, 0, 0);
            resultCard.Padding = new Padding(14, 10, 14, 12);
            resultCard.FillColor = UiTheme.Card;
            resultCard.FillGradientColor = UiTheme.Card;
            resultCard.BorderColor = UiTheme.Border;
            resultCard.BorderThickness = 1;
            resultCard.BorderRadius = 18;
            resultCard.ShowShadow = true;
            resultCard.ShadowSize = 14;
            resultCard.ShadowOffsetY = 3;
            resultCard.ShadowColor = Color.FromArgb(80, 0, 0, 0);
            resultCard.RightToLeft = RightToLeft.No;
            sideStack.Controls.Add(resultCard, 0, 1);

            TableLayoutPanel resultLayout = new TableLayoutPanel();
            resultLayout.Dock = DockStyle.Fill;
            resultLayout.RightToLeft = RightToLeft.No;
            resultLayout.ColumnCount = 1;
            resultLayout.RowCount = 8;
            resultLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            resultLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            resultLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            resultLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            resultLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20F));
            resultLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            resultLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20F));
            resultLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            resultLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            resultLayout.BackColor = UiTheme.Card;
            resultLayout.Margin = new Padding(0);
            resultLayout.Padding = new Padding(0);
            resultCard.Controls.Add(resultLayout);

            Label resultHeader = UiTheme.RtlLabel("الحزمة الناتجة", 11.5F, FontStyle.Bold, UiTheme.Text, UiTheme.Card, false);
            resultHeader.Dock = DockStyle.Fill;
            resultLayout.Controls.Add(resultHeader, 0, 0);

            _bResultStatus = UiTheme.RtlLabel("لم يتم الإنشاء بعد", 10.5F, FontStyle.Bold, UiTheme.TextSoft, UiTheme.Card, false);
            _bResultStatus.Dock = DockStyle.Fill;
            _bResultStatus.AutoEllipsis = true;
            resultLayout.Controls.Add(_bResultStatus, 0, 1);

            _bResultMessage = UiTheme.RtlLabel("اضبط عنوان الخادم والمنفذ ثم اضغط «إنشاء حزمة الوكيل».", 9F, FontStyle.Regular, UiTheme.Muted, UiTheme.Card, false);
            _bResultMessage.Dock = DockStyle.Fill;
            _bResultMessage.Margin = new Padding(0, 2, 0, 4);
            resultLayout.Controls.Add(_bResultMessage, 0, 2);

            Label pathCaption = UiTheme.RtlLabel("مجلد الحزمة", 8.5F, FontStyle.Regular, UiTheme.Dim, UiTheme.Card, false);
            pathCaption.Dock = DockStyle.Fill;
            resultLayout.Controls.Add(pathCaption, 0, 3);

            _bResultPathValue = CreateValueBox();
            resultLayout.Controls.Add(_bResultPathValue, 0, 4);

            Label zipCaption = UiTheme.RtlLabel("ملف ZIP (اختياري)", 8.5F, FontStyle.Regular, UiTheme.Dim, UiTheme.Card, false);
            zipCaption.Dock = DockStyle.Fill;
            resultLayout.Controls.Add(zipCaption, 0, 5);

            _bResultZipValue = CreateValueBox();
            resultLayout.Controls.Add(_bResultZipValue, 0, 6);

            TableLayoutPanel resultButtons = new TableLayoutPanel();
            resultButtons.Dock = DockStyle.Fill;
            resultButtons.RightToLeft = RightToLeft.No;
            resultButtons.ColumnCount = 2;
            resultButtons.RowCount = 1;
            resultButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            resultButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            resultButtons.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            resultButtons.BackColor = UiTheme.Card;
            resultButtons.Margin = new Padding(0);
            resultButtons.Padding = new Padding(0);

            _bOpenOutputButton = UiTheme.CreateGradientButton("فتح المجلد", "openfolder",
                UiTheme.EmeraldDeep, UiTheme.TealDeep, Color.FromArgb(52, 211, 153), Color.FromArgb(16, 185, 129),
                Color.FromArgb(5, 150, 105), Color.FromArgb(4, 120, 87));
            _bOpenOutputButton.Dock = DockStyle.Fill;
            _bOpenOutputButton.Margin = new Padding(0, 8, 5, 2);
            _bOpenOutputButton.Enabled = false;
            _bOpenOutputButton.Click += delegate { OpenLastBuildFolder(); };

            _bCopyPathButton = UiTheme.CreateDarkButton("نسخ المسار", "copy", Color.FromArgb(203, 213, 225));
            _bCopyPathButton.Dock = DockStyle.Fill;
            _bCopyPathButton.Margin = new Padding(5, 8, 0, 2);
            _bCopyPathButton.Enabled = false;
            _bCopyPathButton.Click += delegate { CopyLastBuildPath(); };

            resultButtons.Controls.Add(_bOpenOutputButton, 0, 0);
            resultButtons.Controls.Add(_bCopyPathButton, 1, 0);
            resultLayout.Controls.Add(resultButtons, 0, 7);

            // ---- Right column: builder form ------------------------------------
            DarkCardPanel formCard = new DarkCardPanel();
            formCard.Dock = DockStyle.Fill;
            formCard.Margin = new Padding(0);
            formCard.Padding = new Padding(20, 14, 20, 14);
            formCard.FillColor = UiTheme.Card;
            formCard.FillGradientColor = UiTheme.Card;
            formCard.BorderColor = UiTheme.Border;
            formCard.BorderThickness = 1;
            formCard.BorderRadius = 18;
            formCard.ShowShadow = true;
            formCard.ShadowSize = 16;
            formCard.ShadowOffsetY = 4;
            formCard.ShadowColor = Color.FromArgb(90, 0, 0, 0);
            formCard.RightToLeft = RightToLeft.No;
            _builderPage.Controls.Add(formCard, 1, 0);

            Panel formScroll = new Panel();
            formScroll.Dock = DockStyle.Fill;
            formScroll.AutoScroll = true;
            formScroll.BackColor = UiTheme.Card;
            formScroll.RightToLeft = RightToLeft.No;
            formScroll.Margin = new Padding(0);
            formCard.Controls.Add(formScroll);

            TableLayoutPanel formLayout = new TableLayoutPanel();
            formLayout.Dock = DockStyle.Top;
            formLayout.Height = 580;
            formLayout.RightToLeft = RightToLeft.No;
            formLayout.ColumnCount = 1;
            formLayout.RowCount = 10;
            formLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            formLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62F));
            formLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 80F));
            formLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            formLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 80F));
            formLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 80F));
            formLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 80F));
            formLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            formLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            formLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
            formLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            formLayout.BackColor = UiTheme.Card;
            formLayout.Margin = new Padding(0);
            formLayout.Padding = new Padding(0);
            formScroll.Controls.Add(formLayout);

            // Header.
            TableLayoutPanel formHeader = new TableLayoutPanel();
            formHeader.Dock = DockStyle.Fill;
            formHeader.RightToLeft = RightToLeft.No;
            formHeader.ColumnCount = 1;
            formHeader.RowCount = 2;
            formHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            formHeader.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            formHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            formHeader.BackColor = UiTheme.Card;
            formHeader.Margin = new Padding(0);
            Label builderTitle = UiTheme.RtlLabel("Builder — إنشاء وكيل جاهز", 15F, FontStyle.Bold, UiTheme.Text, UiTheme.Card, false);
            builderTitle.Dock = DockStyle.Fill;
            formHeader.Controls.Add(builderTitle, 0, 0);
            Label builderSubtitle = UiTheme.RtlLabel(
                "اضبط عنوان الخادم والمنفذ ثم أنشئ حزمة وكيل متكاملة مع ملفات التشغيل والإعدادات.",
                9.25F, FontStyle.Regular, UiTheme.Muted, UiTheme.Card, false);
            builderSubtitle.Dock = DockStyle.Fill;
            formHeader.Controls.Add(builderSubtitle, 0, 1);
            formLayout.Controls.Add(formHeader, 0, 0);

            // Host.
            _bHost = CreateBuilderInput();
            _bHost.MaxLength = 255;
            _bHost.TextChanged += delegate { UpdateBuilderInfo(); };
            formLayout.Controls.Add(CreateFieldBlock("عنوان الخادم (IP أو Host)", _bHost), 0, 1);

            // Local IP chips.
            _bIpChips = new FlowLayoutPanel();
            _bIpChips.Dock = DockStyle.Fill;
            _bIpChips.RightToLeft = RightToLeft.No;
            _bIpChips.FlowDirection = FlowDirection.RightToLeft;
            _bIpChips.WrapContents = true;
            _bIpChips.BackColor = UiTheme.Card;
            _bIpChips.Margin = new Padding(0);
            _bIpChips.Padding = new Padding(0);
            formLayout.Controls.Add(_bIpChips, 0, 2);

            // Port + display name.
            TableLayoutPanel pairLayout = new TableLayoutPanel();
            pairLayout.Dock = DockStyle.Fill;
            pairLayout.RightToLeft = RightToLeft.No;
            pairLayout.ColumnCount = 2;
            pairLayout.RowCount = 1;
            pairLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200F));
            pairLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            pairLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            pairLayout.BackColor = UiTheme.Card;
            pairLayout.Margin = new Padding(0);
            pairLayout.Padding = new Padding(0);

            _bPort = CreateBuilderInput();
            _bPort.InputMode = DarkInputMode.Digits;
            _bPort.MaxLength = 5;
            _bPort.TextChanged += delegate { UpdateBuilderInfo(); };
            TableLayoutPanel portBlock = CreateFieldBlock("منفذ الاتصال (Port)", _bPort);
            portBlock.Margin = new Padding(0, 0, 10, 0);
            pairLayout.Controls.Add(portBlock, 0, 0);

            _bDisplayName = CreateBuilderInput();
            _bDisplayName.MaxLength = 80;
            pairLayout.Controls.Add(CreateFieldBlock("اسم الجهاز (اختياري)", _bDisplayName), 1, 0);
            formLayout.Controls.Add(pairLayout, 0, 3);

            // Shared folder.
            _bSharedFolder = CreateBuilderInput();
            _bSharedFolder.MaxLength = 512;
            formLayout.Controls.Add(CreateFieldBlock("المجلد المشترك على الجهاز المُدار", _bSharedFolder), 0, 4);

            // Output folder + browse.
            TableLayoutPanel outputLayout = new TableLayoutPanel();
            outputLayout.Dock = DockStyle.Fill;
            outputLayout.RightToLeft = RightToLeft.No;
            outputLayout.ColumnCount = 2;
            outputLayout.RowCount = 1;
            outputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            outputLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118F));
            outputLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            outputLayout.BackColor = UiTheme.Card;
            outputLayout.Margin = new Padding(0);
            outputLayout.Padding = new Padding(0);

            _bOutputRoot = CreateBuilderInput();
            _bOutputRoot.MaxLength = 512;
            TableLayoutPanel outputBlock = CreateFieldBlock("مجلد حفظ الحزم", _bOutputRoot);
            outputBlock.Margin = new Padding(0, 0, 10, 0);
            outputLayout.Controls.Add(outputBlock, 0, 0);

            _bBrowseButton = UiTheme.CreateDarkButton("استعراض...", "folder", Color.FromArgb(252, 211, 77));
            _bBrowseButton.Dock = DockStyle.Fill;
            _bBrowseButton.Margin = new Padding(0, 26, 0, 8);
            _bBrowseButton.Click += delegate { BrowseOutputRoot(); };
            outputLayout.Controls.Add(_bBrowseButton, 1, 0);
            formLayout.Controls.Add(outputLayout, 0, 5);

            // Options row.
            TableLayoutPanel optionsLayout = new TableLayoutPanel();
            optionsLayout.Dock = DockStyle.Fill;
            optionsLayout.RightToLeft = RightToLeft.No;
            optionsLayout.ColumnCount = 2;
            optionsLayout.RowCount = 1;
            optionsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 270F));
            optionsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            optionsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            optionsLayout.BackColor = UiTheme.Card;
            optionsLayout.Margin = new Padding(0);
            optionsLayout.Padding = new Padding(0);

            _bZip = new DarkCheckBox();
            _bZip.Text = "إنشاء ملف ZIP مضغوط";
            _bZip.Checked = true;
            _bZip.Font = new Font("Segoe UI", 9.5F, FontStyle.Regular);
            _bZip.ForeColor = UiTheme.TextSoft;
            _bZip.BackColor = UiTheme.Card;
            _bZip.RightToLeft = RightToLeft.Yes;
            _bZip.CheckedColor = UiTheme.BlueDeep;
            _bZip.BoxBackColor = UiTheme.Field;
            _bZip.BorderColor = Color.FromArgb(71, 85, 105);
            _bZip.CheckMarkColor = Color.White;
            _bZip.Dock = DockStyle.Fill;
            _bZip.Margin = new Padding(0);
            optionsLayout.Controls.Add(_bZip, 0, 0);

            Label optionsNote = UiTheme.RtlLabel("المفتاح المشترك وبصمة الشهادة يُضافان تلقائيًا.", 8.75F, FontStyle.Regular,
                UiTheme.Dim, UiTheme.Card, true);
            optionsNote.Anchor = AnchorStyles.None;
            optionsLayout.Controls.Add(optionsNote, 1, 0);
            formLayout.Controls.Add(optionsLayout, 0, 6);

            // Inline error label.
            _bErrorLabel = UiTheme.RtlLabel(string.Empty, 9.25F, FontStyle.Regular, UiTheme.Red, UiTheme.Card, false);
            _bErrorLabel.Dock = DockStyle.Fill;
            _bErrorLabel.AutoEllipsis = true;
            _bErrorLabel.Margin = new Padding(2, 0, 0, 0);
            formLayout.Controls.Add(_bErrorLabel, 0, 7);

            // Actions.
            TableLayoutPanel actions = new TableLayoutPanel();
            actions.Dock = DockStyle.Fill;
            actions.RightToLeft = RightToLeft.No;
            actions.ColumnCount = 2;
            actions.RowCount = 1;
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 136F));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            actions.BackColor = UiTheme.Card;
            actions.Margin = new Padding(0);
            actions.Padding = new Padding(0);

            _bResetButton = UiTheme.CreateDarkButton("إعادة تعيين", "reset", Color.FromArgb(203, 213, 225));
            _bResetButton.Dock = DockStyle.Fill;
            _bResetButton.Margin = new Padding(0, 8, 8, 4);
            _bResetButton.Click += delegate { ResetBuilder(true); };
            actions.Controls.Add(_bResetButton, 0, 0);

            _bBuildButton = UiTheme.CreateGradientButton("إنشاء حزمة الوكيل", "build",
                UiTheme.CyanDeep, UiTheme.BlueDeep, Color.FromArgb(34, 211, 238), Color.FromArgb(96, 165, 250),
                Color.FromArgb(8, 145, 178), Color.FromArgb(29, 78, 216));
            _bBuildButton.Font = new Font("Segoe UI", 10.25F, FontStyle.Bold);
            _bBuildButton.CornerRadius = 13;
            _bBuildButton.Dock = DockStyle.Fill;
            _bBuildButton.Margin = new Padding(0, 5, 0, 3);
            _bBuildButton.Click += delegate { RunBuild(); };
            actions.Controls.Add(_bBuildButton, 1, 0);
            formLayout.Controls.Add(actions, 0, 8);

            // Footnote.
            Label footnote = UiTheme.RtlLabel(
                "تتضمن الحزمة ملف الوكيل وإعداداته وملفات التشغيل وملف README.txt.",
                8.5F, FontStyle.Regular, UiTheme.Dim, UiTheme.Card, false);
            footnote.Dock = DockStyle.Fill;
            footnote.AutoEllipsis = true;
            footnote.Margin = new Padding(2, 4, 0, 0);
            formLayout.Controls.Add(footnote, 0, 9);

            ResetBuilder(true);
            PopulateLocalIps();
        }

        private static TableLayoutPanel CreateInfoBlock(string caption, out Label valueLabel)
        {
            TableLayoutPanel block = new TableLayoutPanel();
            block.Dock = DockStyle.Fill;
            block.RightToLeft = RightToLeft.No;
            block.ColumnCount = 1;
            block.RowCount = 2;
            block.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            block.RowStyles.Add(new RowStyle(SizeType.Absolute, 18F));
            block.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            block.BackColor = UiTheme.Card;
            block.Margin = new Padding(0);
            block.Padding = new Padding(0);

            Label captionLabel = UiTheme.RtlLabel(caption, 8.5F, FontStyle.Regular, UiTheme.Dim, UiTheme.Card, false);
            captionLabel.Dock = DockStyle.Fill;
            captionLabel.AutoEllipsis = true;
            block.Controls.Add(captionLabel, 0, 0);

            valueLabel = UiTheme.RtlLabel(string.Empty, 10F, FontStyle.Bold, UiTheme.TextSoft, UiTheme.Card, false);
            valueLabel.Dock = DockStyle.Fill;
            valueLabel.AutoEllipsis = true;
            block.Controls.Add(valueLabel, 0, 1);
            return block;
        }

        private static TableLayoutPanel CreateFieldBlock(string caption, DarkTextBox box)
        {
            TableLayoutPanel block = new TableLayoutPanel();
            block.Dock = DockStyle.Fill;
            block.RightToLeft = RightToLeft.No;
            block.ColumnCount = 1;
            block.RowCount = 2;
            block.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            block.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
            block.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            block.BackColor = UiTheme.Card;
            block.Margin = new Padding(0);
            block.Padding = new Padding(0);

            Label captionLabel = UiTheme.RtlLabel(caption, 9F, FontStyle.Regular, Color.FromArgb(165, 180, 205), UiTheme.Card, false);
            captionLabel.Dock = DockStyle.Fill;
            captionLabel.Margin = new Padding(2, 0, 2, 2);
            block.Controls.Add(captionLabel, 0, 0);

            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(0, 0, 0, 2);
            block.Controls.Add(box, 0, 1);
            return block;
        }

        private static DarkTextBox CreateBuilderInput()
        {
            DarkTextBox box = new DarkTextBox();
            box.BackColor = UiTheme.Card;
            box.CornerRadius = 10;
            box.Font = new Font("Segoe UI", 10.25F);
            box.SetRtlInput(false);
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(0, 0, 0, 2);
            return box;
        }

        private static DarkTextBox CreateValueBox()
        {
            DarkTextBox box = CreateBuilderInput();
            box.ReadOnly = true;
            box.InputForeColor = UiTheme.TextSoft;
            box.CornerRadius = 9;
            box.Font = new Font("Segoe UI", 9F);
            box.Margin = new Padding(0, 1, 0, 3);
            box.TabStop = false;
            box.Text = "—";
            return box;
        }

        private void OnBuilderShown()
        {
            UpdateBuilderInfo();
        }

        private void ResetBuilder(bool clearResult)
        {
            if (_bHost == null) return;
            _bHost.Text = GetSuggestedHost();
            _bPort.Text = _engine.Port.ToString(CultureInfo.InvariantCulture);
            _bDisplayName.Text = string.Empty;
            _bSharedFolder.Text = DefaultSharedFolder;
            _bOutputRoot.Text = AgentBuilder.GetDefaultOutputRoot();
            _bZip.Checked = true;
            _bErrorLabel.Text = string.Empty;
            if (clearResult)
            {
                _lastBuildDirectory = string.Empty;
                _lastBuildZip = string.Empty;
                _bResultStatus.Text = "لم يتم الإنشاء بعد";
                _bResultStatus.ForeColor = UiTheme.TextSoft;
                _bResultMessage.Text = "اضبط عنوان الخادم والمنفذ ثم اضغط «إنشاء حزمة الوكيل».";
                _bResultPathValue.Text = "—";
                _bResultZipValue.Text = "—";
                if (_bOpenOutputButton != null) _bOpenOutputButton.Enabled = false;
                if (_bCopyPathButton != null) _bCopyPathButton.Enabled = false;
            }
            UpdateBuilderInfo();
        }

        private string GetSuggestedHost()
        {
            try
            {
                if (!_engine.Address.Equals(IPAddress.Any) && !_engine.Address.Equals(IPAddress.IPv6Any))
                {
                    return _engine.Address.ToString();
                }
                string local = GetLocalIPv4Addresses()[0];
                if (!string.IsNullOrEmpty(local)) return local;
            }
            catch
            {
                // Fall through to loopback.
            }
            return "127.0.0.1";
        }

        private static string[] GetLocalIPv4Addresses()
        {
            System.Collections.Generic.List<string> addresses = new System.Collections.Generic.List<string>();
            try
            {
                NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < interfaces.Length; i++)
                {
                    NetworkInterface ni = interfaces[i];
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    UnicastIPAddressInformationCollection unicast = ni.GetIPProperties().UnicastAddresses;
                    for (int j = 0; j < unicast.Count; j++)
                    {
                        IPAddress address = unicast[j].Address;
                        if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(address)) continue;
                        string text = address.ToString();
                        if (!addresses.Contains(text)) addresses.Add(text);
                    }
                }
            }
            catch
            {
                // Network information is optional; fall back to loopback below.
            }
            if (addresses.Count == 0) addresses.Add("127.0.0.1");
            else addresses.Add("127.0.0.1");
            return addresses.ToArray();
        }

        private void PopulateLocalIps()
        {
            if (_bIpChips == null) return;
            _bIpChips.Controls.Clear();
            Label caption = UiTheme.RtlLabel("عناوين IP المحلية:", 9F, FontStyle.Regular, UiTheme.Muted, UiTheme.Card, true);
            caption.Margin = new Padding(0, 9, 4, 0);
            _bIpChips.Controls.Add(caption);

            string[] addresses = GetLocalIPv4Addresses();
            int added = 0;
            for (int i = 0; i < addresses.Length && added < 5; i++)
            {
                string ip = addresses[i];
                if (i == addresses.Length - 1 && added > 0)
                {
                    // Keep loopback as a convenient local-test shortcut.
                }
                DarkButton chip = UiTheme.CreateTintedButton(ip, null,
                    Color.FromArgb(19, 38, 77), Color.FromArgb(27, 53, 104), Color.FromArgb(36, 69, 133),
                    Color.FromArgb(47, 79, 143), Color.FromArgb(191, 219, 254), Color.White);
                chip.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
                chip.CornerRadius = 14;
                chip.Height = 30;
                int textWidth = TextRenderer.MeasureText(ip, chip.Font).Width;
                chip.Width = Math.Max(112, Math.Min(230, textWidth + 30));
                chip.Margin = new Padding(3, 5, 3, 5);
                string chosen = ip;
                chip.Click += delegate
                {
                    _bHost.Text = chosen;
                    UpdateBuilderInfo();
                    _bErrorLabel.Text = string.Empty;
                };
                _bIpChips.Controls.Add(chip);
                added++;
            }
        }

        private void UpdateBuilderInfo()
        {
            if (_bInfoAddress == null) return;
            _bInfoAddress.Text = FormatListenAddress();
            string fingerprint = _engine.CertificateFingerprint ?? string.Empty;
            _bInfoFingerprint.Text = fingerprint.Length == 64
                ? fingerprint.Substring(0, 16) + "..." + fingerprint.Substring(48, 16)
                : fingerprint;
            _bInfoToken.Text = "••••••••••••••••  (محفوظ في server.ini)";

            int port;
            bool valid = int.TryParse((_bPort.Text ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port)
                && port >= 1 && port <= 65535;
            if (!valid)
            {
                _bInfoPortState.Text = "المنفذ غير صالح — أدخل رقمًا بين 1 و 65535.";
                _bInfoPortState.ForeColor = UiTheme.Red;
            }
            else if (port == _engine.Port)
            {
                _bInfoPortState.Text = "المنفذ يطابق منفذ الخادم الحالي (" + _engine.Port.ToString(CultureInfo.InvariantCulture) + ").";
                _bInfoPortState.ForeColor = UiTheme.Success;
            }
            else
            {
                _bInfoPortState.Text = "تنبيه: المنفذ مختلف عن منفذ استماع الخادم الحالي (" + _engine.Port.ToString(CultureInfo.InvariantCulture) +
                    "). استخدم «إعدادات الاستماع» لتغييره أو وجّه المنفذ إليه.";
                _bInfoPortState.ForeColor = UiTheme.Amber;
            }
        }

        private void OpenListenSettings()
        {
            if (_closing) return;
            _lastListenInfo = null;
            string[] addresses = GetLocalIPv4Addresses();
            bool syncBuilderPort;
            bool applied = ListenSettingsDialog.Show(this, _engine.Address.ToString(), _engine.Port, addresses,
                ApplyListenEndpoint, out syncBuilderPort);
            if (!applied) return;

            if (syncBuilderPort)
            {
                _bPort.Text = _engine.Port.ToString(CultureInfo.InvariantCulture);
            }
            _bErrorLabel.Text = string.Empty;
            UpdateBuilderInfo();
            if (!string.IsNullOrEmpty(_lastListenInfo))
            {
                SetStatus(_lastListenInfo);
                UiDialogs.ShowInfo(this, _lastListenInfo, "عنوان IP العام");
            }
            else
            {
                SetStatus("الخادم يستمع الآن على " + FormatListenAddress() +
                    ". أنشئ حزمة وكيل جديدة بالمنفذ الجديد ووزّعها على الأجهزة المُدارة.");
            }
        }

        private string ApplyListenEndpoint(string addressText, int port)
        {
            ListenAddressResolution resolution = ListenAddressPolicy.Resolve(addressText);
            if (resolution.Action == ListenAddressAction.Invalid)
            {
                return resolution.Error;
            }

            IPAddress bindAddress = resolution.BindAddress;
            string bindText = bindAddress.ToString();
            string mappedHost = resolution.Action == ListenAddressAction.BindAnyAndMapHost ? resolution.MappedHost : null;

            bool sameEndpoint = bindAddress.Equals(_engine.Address) && port == _engine.Port;
            if (!sameEndpoint)
            {
                try
                {
                    _engine.Restart(bindText, port);
                }
                catch (Exception ex)
                {
                    ServerLog.Write("Listener change failed: " + ex.Message);
                    return "تعذر تغيير الاستماع: " + DescribeListenError(ex, port, addressText);
                }
                try
                {
                    _engine.PersistListenEndpoint();
                }
                catch (Exception ex)
                {
                    ServerLog.Write("Listener changed but server.ini could not be saved: " + ex.Message);
                }
            }

            if (mappedHost != null)
            {
                _bHost.Text = mappedHost;
                string portText = port.ToString(CultureInfo.InvariantCulture);
                _lastListenInfo = "تم تعيين " + mappedHost + " كعنوان اتصال في Builder، والخادم يستمع على 0.0.0.0:" +
                    portText + "." + Environment.NewLine +
                    "إذا كنت خلف راوتر أو NAT فوجّه المنفذ TCP " + portText +
                    " من الراوتر إلى عنوان هذا الجهاز المحلي، واسمح به في جدار الحماية.";
            }
            else
            {
                _lastListenInfo = null;
            }

            UpdateBuilderInfo();
            return null;
        }

        private static string DescribeListenError(Exception ex, int port, string addressText)
        {
            SocketException socket = ex as SocketException;
            if (socket == null && ex.InnerException != null) socket = ex.InnerException as SocketException;
            if (socket != null)
            {
                string portText = port.ToString(CultureInfo.InvariantCulture);
                if (socket.SocketErrorCode == SocketError.AddressAlreadyInUse)
                {
                    return "المنفذ " + portText + " مستخدم بالفعل من برنامج آخر على هذا الجهاز.";
                }
                if (socket.SocketErrorCode == SocketError.AccessDenied)
                {
                    return "لا توجد صلاحية لاستخدام العنوان " + addressText + " أو المنفذ " + portText + ".";
                }
                if (socket.SocketErrorCode == SocketError.AddressNotAvailable)
                {
                    return "العنوان " + addressText + " غير متاح على هذا الجهاز. استخدم 0.0.0.0 أو عنوانًا محليًا.";
                }
            }
            return ex.Message;
        }

        private void BrowseOutputRoot()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "اختر مجلد حفظ حزم الوكيل";
                dialog.ShowNewFolderButton = true;
                string current = (_bOutputRoot.Text ?? string.Empty).Trim();
                try
                {
                    string expanded = Environment.ExpandEnvironmentVariables(current);
                    if (expanded.Length > 0)
                    {
                        if (!Directory.Exists(expanded))
                        {
                            string parent = Path.GetDirectoryName(expanded);
                            if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent)) expanded = parent;
                        }
                        if (Directory.Exists(expanded)) dialog.SelectedPath = expanded;
                    }
                }
                catch
                {
                    // Keep the default selection if the current text is not a valid path.
                }
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    _bOutputRoot.Text = dialog.SelectedPath;
                    _bErrorLabel.Text = string.Empty;
                }
            }
        }

        private void RunBuild()
        {
            if (_closing) return;
            _bErrorLabel.Text = string.Empty;

            int port;
            if (!int.TryParse((_bPort.Text ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port))
            {
                ShowBuilderError("المنفذ يجب أن يكون رقمًا بين 1 و 65535.", _bPort);
                return;
            }

            AgentBuildRequest request = new AgentBuildRequest();
            request.Host = (_bHost.Text ?? string.Empty).Trim();
            request.Port = port;
            request.DisplayName = _bDisplayName.Text ?? string.Empty;
            request.SharedFolder = _bSharedFolder.Text ?? string.Empty;
            request.OutputRoot = _bOutputRoot.Text ?? string.Empty;
            request.CreateZip = _bZip.Checked;

            try
            {
                if (_agentTemplate == null)
                {
                    _agentTemplate = AgentBuilder.LoadEmbeddedAgentExecutable();
                }
                AgentBuildResult result = AgentBuilder.Build(request, _agentTemplate, _engine.Token, _engine.CertificateFingerprint);
                _lastBuildDirectory = result.OutputDirectory;
                _lastBuildZip = result.ZipPath ?? string.Empty;

                _bResultStatus.Text = "تم إنشاء الحزمة بنجاح";
                _bResultStatus.ForeColor = UiTheme.Success;
                _bResultMessage.Text = "جاهزة للنسخ إلى الجهاز المُدار للاتصال بـ " + result.Host + ":" +
                    result.Port.ToString(CultureInfo.InvariantCulture) +
                    (string.IsNullOrEmpty(result.ZipPath) ? "." : "، مع ملف ZIP مضغوط بجانب المجلد.");
                _bResultPathValue.Text = result.OutputDirectory;
                _bResultZipValue.Text = string.IsNullOrEmpty(result.ZipPath) ? "لم يتم إنشاء ZIP" : result.ZipPath;
                _bOpenOutputButton.Enabled = true;
                _bCopyPathButton.Enabled = true;
                SetStatus("تم إنشاء حزمة الوكيل: " + result.OutputDirectory);
                UpdateBuilderInfo();
            }
            catch (Exception ex)
            {
                ShowBuilderError(ex.Message, null);
                SetStatus("تعذر إنشاء الحزمة: " + ex.Message);
            }
        }

        private void ShowBuilderError(string message, DarkTextBox focus)
        {
            _bErrorLabel.Text = "تعذر الإنشاء: " + message;
            if (focus != null)
            {
                try { focus.FocusInput(); } catch { }
            }
        }

        private void OpenLastBuildFolder()
        {
            if (string.IsNullOrEmpty(_lastBuildDirectory) || !Directory.Exists(_lastBuildDirectory))
            {
                UiDialogs.ShowError(this, "مجلد الحزمة لم يعد موجودًا.");
                return;
            }
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = "explorer.exe";
                info.Arguments = "\"" + _lastBuildDirectory + "\"";
                info.UseShellExecute = true;
                Process.Start(info);
            }
            catch (Exception ex)
            {
                UiDialogs.ShowError(this, "تعذر فتح المجلد:\n" + ex.Message);
            }
        }

        private void CopyLastBuildPath()
        {
            if (string.IsNullOrEmpty(_lastBuildDirectory)) return;
            try
            {
                Clipboard.SetText(_lastBuildDirectory);
                SetStatus("تم نسخ مسار الحزمة إلى الحافظة.");
            }
            catch (Exception ex)
            {
                UiDialogs.ShowError(this, "تعذر النسخ إلى الحافظة:\n" + ex.Message);
            }
        }
    }
}
