using System;
using System.Windows.Forms;

namespace StpBatchConverter
{
    partial class MainForm
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null)) components.Dispose();
            base.Dispose(disposing);
        }

        // 菜单栏
        private System.Windows.Forms.MenuStrip mnuMain;
        private System.Windows.Forms.ToolStripMenuItem mnuFile;
        private System.Windows.Forms.ToolStripMenuItem mnuExit;
        private System.Windows.Forms.ToolStripMenuItem mnuSettings;
        private System.Windows.Forms.ToolStripMenuItem tsmiSettings;
        private System.Windows.Forms.ToolStripMenuItem tsmiCtxMenu;
        private System.Windows.Forms.ToolStripMenuItem mnuHelp;
        private System.Windows.Forms.ToolStripMenuItem mnuAbout;

        // 顶部信息（环境摘要标签已移除，保留字段避免动 UpdateEnvInfo）
        private System.Windows.Forms.Label lblEnvInfo;

        // 选项行
        private System.Windows.Forms.CheckBox chk3dxml;
        private System.Windows.Forms.CheckBox chkOverwrite;

        // 底部按钮区
        private System.Windows.Forms.Button btnSelectAll;
        private System.Windows.Forms.Button btnUncheckAll;
        private System.Windows.Forms.Button btnClear;
        private System.Windows.Forms.Button btnStart;
        private System.Windows.Forms.Button btnCancel;

        // 文件列表
        private System.Windows.Forms.ListView lvFiles;

        // 状态与进度
        private System.Windows.Forms.Label lblStatus;
        private System.Windows.Forms.ProgressBar pbProgress;

        // 日志（隐藏，保留代码以便快速恢复）
        private System.Windows.Forms.TextBox txtLog;
        private const bool ShowLog = false;

        private void InitializeComponent()
        {
            // 窗体图标：从嵌入资源 easySTP.ico 加载
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (System.IO.Stream st = asm.GetManifestResourceStream("StpBatchConverter.easySTP.ico"))
                {
                    if (st != null) this.Icon = new System.Drawing.Icon(st);
                }
            }
            catch { /* 资源缺失时用默认图标 */ }

            this.Text = "easySTP";
            this.Width = 250;
            this.Height = 680;
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.MinimumSize = new System.Drawing.Size(240, 600);
            this.AllowDrop = true;

            // ---------- 菜单栏 ----------
            mnuMain = new System.Windows.Forms.MenuStrip();
            mnuFile = new System.Windows.Forms.ToolStripMenuItem { Text = "文件(&F)" };
            mnuExit = new System.Windows.Forms.ToolStripMenuItem { Text = "退出(&X)" };
            mnuFile.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { mnuExit });

            mnuSettings = new System.Windows.Forms.ToolStripMenuItem { Text = "设置(&S)" };
            tsmiSettings = new System.Windows.Forms.ToolStripMenuItem
            {
                Text = "CATIA 设置",
                ShowShortcutKeys = false,
                ShortcutKeys = Keys.Control | Keys.Oemcomma
            };
            tsmiCtxMenu = new System.Windows.Forms.ToolStripMenuItem
            {
                Text = "集成到 STP 右键菜单",
                CheckOnClick = true
            };
            mnuSettings.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[]
            {
                tsmiSettings, new System.Windows.Forms.ToolStripSeparator(), tsmiCtxMenu
            });

            mnuHelp = new System.Windows.Forms.ToolStripMenuItem { Text = "帮助(&H)" };
            mnuAbout = new System.Windows.Forms.ToolStripMenuItem { Text = "关于(&A)" };
            mnuHelp.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { mnuAbout });

            mnuMain.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { mnuFile, mnuSettings, mnuHelp });
            this.MainMenuStrip = mnuMain;

            // ---------- 顶部：菜单栏（环境摘要标签已移除） ----------
            lblEnvInfo = new System.Windows.Forms.Label
            {
                Name = "lblEnvInfo",
                Text = "",
                Location = new System.Drawing.Point(0, 0),
                Size = new System.Drawing.Size(0, 0),
                Visible = false
            };

            // ---------- 选项行 ----------
            chk3dxml = new System.Windows.Forms.CheckBox
            {
                Text = "生成 3DXML",
                Location = new System.Drawing.Point(8, 30),
                AutoSize = true,
                Checked = true
            };
            chkOverwrite = new System.Windows.Forms.CheckBox
            {
                Text = "覆盖同名产物",
                Location = new System.Drawing.Point(8, 52),
                AutoSize = true
            };
            Label lblDragTip = new Label
            {
                Text = "拖入 .stp/文件夹",
                Name = "lblDragTip",
                AutoSize = false,
                Location = new System.Drawing.Point(8, 74),
                Height = 16,
                ForeColor = System.Drawing.Color.DimGray,
                Anchor = System.Windows.Forms.AnchorStyles.Top
                         | System.Windows.Forms.AnchorStyles.Left
                         | System.Windows.Forms.AnchorStyles.Right
            };

            // ---------- 文件列表 ----------
            lvFiles = new System.Windows.Forms.ListView
            {
                Location = new System.Drawing.Point(8, 94),
                Width = 218,
                Height = 380,
                View = System.Windows.Forms.View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                GridLines = true,
                HideSelection = false,
                MultiSelect = true,
                AllowDrop = true,
                Anchor = System.Windows.Forms.AnchorStyles.Top
                         | System.Windows.Forms.AnchorStyles.Bottom
                         | System.Windows.Forms.AnchorStyles.Left
                         | System.Windows.Forms.AnchorStyles.Right
            };
            lvFiles.Columns.Add("文件名", 110);
            lvFiles.Columns.Add("所在目录", 130);
            lvFiles.Columns.Add("类型", 50);
            lvFiles.Columns.Add("转换状态", 70);

            // ---------- 状态与进度 ----------
            lblStatus = new System.Windows.Forms.Label
            {
                Text = "就绪。",
                AutoSize = false,
                Location = new System.Drawing.Point(8, 506),
                Height = 16,
                Anchor = System.Windows.Forms.AnchorStyles.Bottom
                         | System.Windows.Forms.AnchorStyles.Left
                         | System.Windows.Forms.AnchorStyles.Right
            };
            pbProgress = new System.Windows.Forms.ProgressBar
            {
                Location = new System.Drawing.Point(8, 526),
                Width = 218,
                Height = 12,
                Style = System.Windows.Forms.ProgressBarStyle.Continuous,
                Anchor = System.Windows.Forms.AnchorStyles.Bottom
                         | System.Windows.Forms.AnchorStyles.Left
                         | System.Windows.Forms.AnchorStyles.Right
            };

            // ---------- 底部按钮区 ----------
            btnSelectAll = new System.Windows.Forms.Button
            {
                Text = "全选",
                Location = new System.Drawing.Point(8, 546),
                Width = 106,
                Height = 28,
                Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left
            };
            btnUncheckAll = new System.Windows.Forms.Button
            {
                Text = "取消全选",
                Location = new System.Drawing.Point(120, 546),
                Width = 106,
                Height = 28,
                Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right
            };
            btnClear = new System.Windows.Forms.Button
            {
                Text = "清空列表",
                Location = new System.Drawing.Point(8, 578),
                Width = 106,
                Height = 28,
                Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left
            };
            btnCancel = new System.Windows.Forms.Button
            {
                Text = "取消",
                Location = new System.Drawing.Point(120, 578),
                Width = 106,
                Height = 28,
                Enabled = false,
                Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right
            };
            btnStart = new System.Windows.Forms.Button
            {
                Text = "▶ 开始转换",
                Location = new System.Drawing.Point(8, 610),
                Width = 218,
                Height = 32,
                BackColor = System.Drawing.Color.FromArgb(0, 120, 215),
                ForeColor = System.Drawing.Color.White,
                FlatStyle = System.Windows.Forms.FlatStyle.Flat,
                Font = new System.Drawing.Font("Segoe UI", 10F, System.Drawing.FontStyle.Bold),
                Anchor = System.Windows.Forms.AnchorStyles.Bottom
                         | System.Windows.Forms.AnchorStyles.Left
                         | System.Windows.Forms.AnchorStyles.Right
            };

            // ---------- 日志（隐藏，Ctrl+Shift+L 切换） ----------
            txtLog = new System.Windows.Forms.TextBox
            {
                Location = new System.Drawing.Point(8, 646),
                Width = 218,
                Height = 120,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = System.Windows.Forms.ScrollBars.Vertical,
                BackColor = System.Drawing.Color.Black,
                ForeColor = System.Drawing.Color.Lime,
                Font = new System.Drawing.Font("Consolas", 8F),
                Visible = ShowLog,
                Anchor = System.Windows.Forms.AnchorStyles.Bottom
                         | System.Windows.Forms.AnchorStyles.Left
                         | System.Windows.Forms.AnchorStyles.Right
            };

            this.Controls.AddRange(new System.Windows.Forms.Control[]
            {
                mnuMain, lblEnvInfo,
                chk3dxml, chkOverwrite, lblDragTip,
                lvFiles,
                lblStatus, pbProgress,
                btnSelectAll, btnUncheckAll, btnClear, btnCancel, btnStart,
                txtLog
            });

            // ---------- 事件绑定 ----------
            mnuExit.Click += (s, e) => this.Close();
            tsmiSettings.Click += OpenSettings;
            tsmiCtxMenu.Click += TsmiCtxMenu_Click;
            mnuAbout.Click += MnuAbout_Click;

            btnSelectAll.Click += BtnSelectAll_Click;
            btnUncheckAll.Click += BtnUncheckAll_Click;
            btnClear.Click += BtnClear_Click;
            btnStart.Click += BtnStart_Click;
            btnCancel.Click += BtnCancel_Click;

            this.DragEnter += MainForm_DragEnter;
            this.DragDrop += MainForm_DragDrop;
            lvFiles.DragEnter += MainForm_DragEnter;
            lvFiles.DragDrop += MainForm_DragDrop;

            this.FormClosing += MainForm_FormClosing;
            this.Resize += MainForm_Resize;

            MainForm_Resize(null, EventArgs.Empty);
        }
    }
}
