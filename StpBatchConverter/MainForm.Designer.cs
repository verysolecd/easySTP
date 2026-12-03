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

        private System.Windows.Forms.GroupBox grpEnv;
        private System.Windows.Forms.Label lblCatStart;
        private System.Windows.Forms.Label lblCatEnv;
        private System.Windows.Forms.ComboBox cboCatStart;
        private System.Windows.Forms.ComboBox cboCatEnv;
        private System.Windows.Forms.Button btnBrowseCatStart;
        private System.Windows.Forms.Button btnBrowseCatEnv;
        private System.Windows.Forms.Button btnRescan;
        private System.Windows.Forms.Label lblBatch;
        private System.Windows.Forms.TextBox txtBatch;

        private System.Windows.Forms.TabControl tabControl;
        private System.Windows.Forms.TabPage tabFast;
        private System.Windows.Forms.TabPage tabBatch;

        private System.Windows.Forms.Panel pnlFastDrop;
        private System.Windows.Forms.Label lblFastHint;
        private System.Windows.Forms.Label lblFastFile;

        private System.Windows.Forms.Panel pnlBatchDrop;
        private System.Windows.Forms.Label lblBatchHint;
        private System.Windows.Forms.ListBox lstBatchFiles;

        private System.Windows.Forms.GroupBox grpOptions;
        private System.Windows.Forms.CheckBox chk3dxml;
        private System.Windows.Forms.CheckBox chkOverwrite;
        private System.Windows.Forms.Label lblConcurrency;
        private System.Windows.Forms.NumericUpDown numConcurrency;

        private System.Windows.Forms.Button btnStart;
        private System.Windows.Forms.Button btnCancel;

        private System.Windows.Forms.ProgressBar pbProgress;
        private System.Windows.Forms.TextBox txtLog;
        private System.Windows.Forms.Label lblStatus;

        private void InitializeComponent()
        {
            this.Text = "StpBatchConverter —— CATIA 静默批量转换器";
            this.Width = 900;
            this.Height = 720;
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.MinimumSize = new System.Drawing.Size(760, 620);

            // ---------- 顶部环境配置 ----------
            grpEnv = new System.Windows.Forms.GroupBox
            {
                Text = "① CATIA 环境配置",
                AutoSize = false,
                Location = new System.Drawing.Point(12, 12),
                Width = 860,
                Height = 88
            };

            lblCatStart = new System.Windows.Forms.Label { Text = "CATSTART.exe：", AutoSize = true, Location = new System.Drawing.Point(10, 28) };
            cboCatStart = new System.Windows.Forms.ComboBox { Location = new System.Drawing.Point(100, 24), Width = 560, DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList };
            btnBrowseCatStart = new System.Windows.Forms.Button { Text = "浏览…", Location = new System.Drawing.Point(670, 22), Width = 72 };
            btnRescan = new System.Windows.Forms.Button { Text = "重新探测", Location = new System.Drawing.Point(750, 22), Width = 90 };

            lblCatEnv = new System.Windows.Forms.Label { Text = "CATEnv 环境：", AutoSize = true, Location = new System.Drawing.Point(10, 56) };
            cboCatEnv = new System.Windows.Forms.ComboBox { Location = new System.Drawing.Point(100, 52), Width = 300, DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList };
            btnBrowseCatEnv = new System.Windows.Forms.Button { Text = "浏览…", Location = new System.Drawing.Point(410, 50), Width = 72 };

            lblBatch = new System.Windows.Forms.Label { Text = "批处理名：", AutoSize = true, Location = new System.Drawing.Point(500, 56) };
            txtBatch = new System.Windows.Forms.TextBox { Location = new System.Drawing.Point(570, 52), Width = 270, Text = "Batch-DXF-IGES-STEP" };

            grpEnv.Controls.AddRange(new System.Windows.Forms.Control[]
            {
                lblCatStart, cboCatStart, btnBrowseCatStart, btnRescan,
                lblCatEnv, cboCatEnv, btnBrowseCatEnv,
                lblBatch, txtBatch
            });
            this.Controls.Add(grpEnv);

            // ---------- 中部 TabControl（双标签页） ----------
            tabControl = new System.Windows.Forms.TabControl
            {
                Location = new System.Drawing.Point(12, 112),
                Width = 860,
                Height = 252
            };

            // ===== Tab1：极速单件转换 =====
            tabFast = new System.Windows.Forms.TabPage { Text = "① 极速单件转换" };

            pnlFastDrop = new System.Windows.Forms.Panel
            {
                Location = new System.Drawing.Point(8, 8),
                Width = 828,
                Height = 170,
                BorderStyle = System.Windows.Forms.BorderStyle.None,
                BackColor = System.Drawing.Color.FromArgb(245, 247, 250),
                AllowDrop = true,
                Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom
                         | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right
            };
            pnlFastDrop.Paint += PnlDrop_Paint;
            pnlFastDrop.DragEnter += PnlFastDrop_DragEnter;
            pnlFastDrop.DragOver += PnlDrop_DragOver;
            pnlFastDrop.DragDrop += PnlFastDrop_DragDrop;

            lblFastHint = new System.Windows.Forms.Label
            {
                Text = "请将【单个】 .stp / .step 文件拖拽至此\n后台一步直转：CATDMUUtility -f xx.stp -part xx.CATPart -3dxml xx.3dxml\n（拖入多个文件或文件夹将提示切换到批量页）",
                AutoSize = false,
                Dock = System.Windows.Forms.DockStyle.Fill,
                TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
                ForeColor = System.Drawing.Color.DimGray,
                Font = new System.Drawing.Font("Segoe UI", 10.5F, System.Drawing.FontStyle.Regular)
            };
            pnlFastDrop.Controls.Add(lblFastHint);

            lblFastFile = new System.Windows.Forms.Label
            {
                Text = "未选择文件",
                AutoSize = false,
                Location = new System.Drawing.Point(10, 184),
                Width = 826,
                Height = 22,
                TextAlign = System.Drawing.ContentAlignment.MiddleLeft,
                ForeColor = System.Drawing.Color.FromArgb(0, 100, 0),
                Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left
                         | System.Windows.Forms.AnchorStyles.Right
            };

            tabFast.Controls.AddRange(new System.Windows.Forms.Control[] { pnlFastDrop, lblFastFile });

            // ===== Tab2：标准批量 / 总成转换 =====
            tabBatch = new System.Windows.Forms.TabPage { Text = "② 标准批量 / 总成转换" };

            pnlBatchDrop = new System.Windows.Forms.Panel
            {
                Location = new System.Drawing.Point(8, 8),
                Width = 828,
                Height = 96,
                BorderStyle = System.Windows.Forms.BorderStyle.None,
                BackColor = System.Drawing.Color.FromArgb(245, 247, 250),
                AllowDrop = true,
                Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left
                         | System.Windows.Forms.AnchorStyles.Right
            };
            pnlBatchDrop.Paint += PnlDrop_Paint;
            pnlBatchDrop.DragEnter += PnlBatchDrop_DragEnter;
            pnlBatchDrop.DragOver += PnlDrop_DragOver;
            pnlBatchDrop.DragDrop += PnlBatchDrop_DragDrop;

            lblBatchHint = new System.Windows.Forms.Label
            {
                Text = "请将多个 .stp / .step 文件或整个文件夹拖拽至此\n" +
                       "第一步：CATUTIL -Name BatchDataExchange 一次调用批量导出 .CATPart / .CATProduct\n" +
                       "第二步：CATDMUUtility 批量导出对应 .3dxml",
                AutoSize = false,
                Dock = System.Windows.Forms.DockStyle.Fill,
                TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
                ForeColor = System.Drawing.Color.DimGray,
                Font = new System.Drawing.Font("Segoe UI", 10.5F, System.Drawing.FontStyle.Regular)
            };
            pnlBatchDrop.Controls.Add(lblBatchHint);

            lstBatchFiles = new System.Windows.Forms.ListBox
            {
                Location = new System.Drawing.Point(8, 110),
                Width = 828,
                Height = 96,
                HorizontalScrollbar = true,
                IntegralHeight = false,
                Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom
                         | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right
            };

            tabBatch.Controls.AddRange(new System.Windows.Forms.Control[] { pnlBatchDrop, lstBatchFiles });

            tabControl.TabPages.Add(tabFast);
            tabControl.TabPages.Add(tabBatch);
            this.Controls.Add(tabControl);

            // ---------- 公共选项 + 操作 ----------
            grpOptions = new System.Windows.Forms.GroupBox
            {
                Text = "③ 转换选项",
                Location = new System.Drawing.Point(12, 372),
                Width = 860,
                Height = 62
            };

            chk3dxml = new System.Windows.Forms.CheckBox
            {
                Text = "生成 3DXML 轻量化格式 (.3dxml)",
                Location = new System.Drawing.Point(16, 26),
                AutoSize = true,
                Checked = true
            };
            chkOverwrite = new System.Windows.Forms.CheckBox
            {
                Text = "已存在同名产物时直接覆盖（默认：备份加时间戳）",
                Location = new System.Drawing.Point(280, 26),
                AutoSize = true
            };
            lblConcurrency = new System.Windows.Forms.Label
            {
                Text = "并发数：",
                AutoSize = true,
                Location = new System.Drawing.Point(560, 28)
            };
            numConcurrency = new System.Windows.Forms.NumericUpDown
            {
                Location = new System.Drawing.Point(612, 24),
                Width = 48,
                Minimum = 1,
                Maximum = 4,
                Value = 2,
                TextAlign = System.Windows.Forms.HorizontalAlignment.Center
            };

            btnStart = new System.Windows.Forms.Button
            {
                Text = "▶ 开始转换",
                Location = new System.Drawing.Point(690, 18),
                Width = 110,
                Height = 32,
                BackColor = System.Drawing.Color.FromArgb(0, 120, 215),
                ForeColor = System.Drawing.Color.White,
                FlatStyle = System.Windows.Forms.FlatStyle.Flat,
                Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold),
                Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right
            };
            btnCancel = new System.Windows.Forms.Button
            {
                Text = "取消",
                Location = new System.Drawing.Point(806, 18),
                Width = 70,
                Height = 32,
                Enabled = false,
                Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right
            };

            grpOptions.Controls.AddRange(new System.Windows.Forms.Control[]
            {
                chk3dxml, chkOverwrite, lblConcurrency, numConcurrency,
                btnStart, btnCancel
            });
            this.Controls.Add(grpOptions);

            // ---------- 底部共用进度 & 日志 ----------
            lblStatus = new System.Windows.Forms.Label { Text = "就绪。", AutoSize = true, Location = new System.Drawing.Point(12, 444) };
            pbProgress = new System.Windows.Forms.ProgressBar
            {
                Location = new System.Drawing.Point(12, 462),
                Width = 860,
                Height = 22,
                Style = System.Windows.Forms.ProgressBarStyle.Continuous
            };
            txtLog = new System.Windows.Forms.TextBox
            {
                Location = new System.Drawing.Point(12, 492),
                Width = 860,
                Height = 150,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = System.Windows.Forms.ScrollBars.Vertical,
                BackColor = System.Drawing.Color.Black,
                ForeColor = System.Drawing.Color.Lime,
                Font = new System.Drawing.Font("Consolas", 9F)
            };

            this.Controls.AddRange(new System.Windows.Forms.Control[] { lblStatus, pbProgress, txtLog });

            // ---------- 事件绑定 ----------
            btnBrowseCatStart.Click += BtnBrowseCatStart_Click;
            btnBrowseCatEnv.Click += BtnBrowseCatEnv_Click;
            btnRescan.Click += BtnRescan_Click;
            btnStart.Click += BtnStart_Click;
            btnCancel.Click += BtnCancel_Click;

            this.FormClosing += MainForm_FormClosing;
            this.Resize += MainForm_Resize;

            // 调整控件随窗口缩放
            MainForm_Resize(null, EventArgs.Empty);
        }
    }
}
