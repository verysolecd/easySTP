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

        // 顶部工具栏
        private System.Windows.Forms.Panel pnlTop;
        private System.Windows.Forms.Button btnSettings;
        private System.Windows.Forms.Label lblEnvInfo;

        // 列表辅助按钮
        private System.Windows.Forms.Button btnSelectAll;
        private System.Windows.Forms.Button btnUncheckAll;
        private System.Windows.Forms.Button btnClear;

        // 文件列表（复选框 + 文件名 / 所在目录 / 转换状态）
        private System.Windows.Forms.ListView lvFiles;

        // 底部控制与进度日志
        private System.Windows.Forms.CheckBox chk3dxml;
        private System.Windows.Forms.CheckBox chkOverwrite;
        private System.Windows.Forms.Button btnStart;
        private System.Windows.Forms.Button btnCancel;
        private System.Windows.Forms.Label lblStatus;
        private System.Windows.Forms.ProgressBar pbProgress;
        private System.Windows.Forms.TextBox txtLog;

        private void InitializeComponent()
        {
            this.Text = "StpBatchConverter —— CATIA 静默批量转换";
            this.Width = 900;
            this.Height = 720;
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Font = new System.Drawing.Font("Segoe UI", 9F);
            this.MinimumSize = new System.Drawing.Size(720, 620);
            this.AllowDrop = true;

            // ---------- 顶部工具栏 ----------
            pnlTop = new System.Windows.Forms.Panel
            {
                Location = new System.Drawing.Point(0, 0),
                Width = 884,
                Height = 36,
                BackColor = System.Drawing.Color.FromArgb(238, 241, 245)
            };
            btnSettings = new System.Windows.Forms.Button
            {
                Text = "⚙ 环境设置",
                Location = new System.Drawing.Point(8, 4),
                Width = 100,
                Height = 28
            };
            lblEnvInfo = new System.Windows.Forms.Label
            {
                Text = "环境：未配置",
                AutoSize = false,
                Width = 420,
                Location = new System.Drawing.Point(120, 8),
                ForeColor = System.Drawing.Color.FromArgb(0, 100, 0)
            };
            Label lblDragTip = new Label
            {
                Text = "可直接拖入 .stp/.step 文件或文件夹",
                AutoSize = true,
                Location = new System.Drawing.Point(620, 8),
                ForeColor = System.Drawing.Color.DimGray
            };
            pnlTop.Controls.AddRange(new System.Windows.Forms.Control[]
            {
                btnSettings, lblEnvInfo, lblDragTip
            });

            // ---------- 列表辅助按钮 ----------
            btnSelectAll = new System.Windows.Forms.Button
            {
                Text = "全选",
                Location = new System.Drawing.Point(12, 44),
                Width = 70,
                Height = 26
            };
            btnUncheckAll = new System.Windows.Forms.Button
            {
                Text = "取消全选",
                Location = new System.Drawing.Point(88, 44),
                Width = 84,
                Height = 26
            };
            btnClear = new System.Windows.Forms.Button
            {
                Text = "清空列表",
                Location = new System.Drawing.Point(178, 44),
                Width = 84,
                Height = 26
            };

            // ---------- 文件列表 ----------
            lvFiles = new System.Windows.Forms.ListView
            {
                Location = new System.Drawing.Point(12, 76),
                Width = 860,
                Height = 220,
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
            lvFiles.Columns.Add("文件名", 230);
            lvFiles.Columns.Add("所在目录", 370);
            lvFiles.Columns.Add("类型", 70);
            lvFiles.Columns.Add("转换状态", 120);

            // ---------- 底部控制行 ----------
            chk3dxml = new System.Windows.Forms.CheckBox
            {
                Text = "生成 3DXML",
                Location = new System.Drawing.Point(12, 306),
                AutoSize = true,
                Checked = true
            };
            chkOverwrite = new System.Windows.Forms.CheckBox
            {
                Text = "覆盖同名产物（默认备份）",
                Location = new System.Drawing.Point(130, 306),
                AutoSize = true
            };
            btnStart = new System.Windows.Forms.Button
            {
                Text = "▶ 开始转换",
                Location = new System.Drawing.Point(640, 300),
                Width = 116,
                Height = 34,
                BackColor = System.Drawing.Color.FromArgb(0, 120, 215),
                ForeColor = System.Drawing.Color.White,
                FlatStyle = System.Windows.Forms.FlatStyle.Flat,
                Font = new System.Drawing.Font("Segoe UI", 10F, System.Drawing.FontStyle.Bold),
                Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right
            };
            btnCancel = new System.Windows.Forms.Button
            {
                Text = "取消",
                Location = new System.Drawing.Point(764, 300),
                Width = 76,
                Height = 34,
                Enabled = false,
                Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right
            };

            // ---------- 进度 & 日志 ----------
            lblStatus = new System.Windows.Forms.Label { Text = "就绪。", AutoSize = true, Location = new System.Drawing.Point(12, 344) };
            pbProgress = new System.Windows.Forms.ProgressBar
            {
                Location = new System.Drawing.Point(12, 362),
                Width = 860,
                Height = 22,
                Style = System.Windows.Forms.ProgressBarStyle.Continuous
            };
            txtLog = new System.Windows.Forms.TextBox
            {
                Location = new System.Drawing.Point(12, 392),
                Width = 860,
                Height = 250,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = System.Windows.Forms.ScrollBars.Vertical,
                BackColor = System.Drawing.Color.Black,
                ForeColor = System.Drawing.Color.Lime,
                Font = new System.Drawing.Font("Consolas", 9F),
                Anchor = System.Windows.Forms.AnchorStyles.Top
                         | System.Windows.Forms.AnchorStyles.Bottom
                         | System.Windows.Forms.AnchorStyles.Left
                         | System.Windows.Forms.AnchorStyles.Right
            };

            this.Controls.AddRange(new System.Windows.Forms.Control[]
            {
                pnlTop, btnSelectAll, btnUncheckAll, btnClear, lvFiles,
                chk3dxml, chkOverwrite, btnStart, btnCancel,
                lblStatus, pbProgress, txtLog
            });

            // ---------- 事件绑定 ----------
            btnSettings.Click += BtnSettings_Click;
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
