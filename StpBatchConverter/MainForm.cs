using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace StpBatchConverter
{
    public partial class MainForm : Form
    {
        private ConfigModel _cfg;
        private HeadlessConversionService _service;
        private CancellationTokenSource _cts;
        private bool _isRunning;

        public MainForm()
        {
            InitializeComponent();
            _cfg = ConfigModel.Load();
            SyncUiFromCfg();
            EnsureConfig();
            UpdateEnvInfo();
            tsmiCtxMenu.Checked = ContextMenuExists();
        }

        // =============================================================
        // STP 右键菜单注册（HKCU，免管理员；菜单名"使用easySTP转换"）
        // =============================================================
        private const string CtxMenuText = "使用easySTP转换";
        private static readonly string[] CtxExts = { ".stp", ".step" };

        [System.Runtime.InteropServices.DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
        private const int SHCNE_ASSOCCHANGED = 0x08000000;

        private static string CtxKeyPath(string ext)
        {
            return @"Software\Classes\" + ext + @"\shell\easySTPConvert";
        }

        private static bool ContextMenuExists()
        {
            foreach (string ext in CtxExts)
            {
                try
                {
                    using (Microsoft.Win32.RegistryKey k =
                        Microsoft.Win32.Registry.CurrentUser.OpenSubKey(CtxKeyPath(ext)))
                    {
                        if (k != null) return true;
                    }
                }
                catch { }
            }
            return false;
        }

        private static void SetContextMenu(bool install)
        {
            string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            foreach (string ext in CtxExts)
            {
                if (install)
                {
                    using (Microsoft.Win32.RegistryKey shell =
                        Microsoft.Win32.Registry.CurrentUser.CreateSubKey(CtxKeyPath(ext)))
                    {
                        shell.SetValue("", CtxMenuText);
                        shell.SetValue("Icon", "\"" + exe + "\",0");
                        using (Microsoft.Win32.RegistryKey cmd = shell.CreateSubKey("command"))
                        {
                            cmd.SetValue("", "\"" + exe + "\" \"%1\"");
                        }
                    }
                }
                else
                {
                    try
                    {
                        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(CtxKeyPath(ext), false);
                    }
                    catch { }
                }
            }
            SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
        }

        private void TsmiCtxMenu_Click(object sender, EventArgs e)
        {
            bool install = tsmiCtxMenu.Checked;
            try
            {
                SetContextMenu(install);
            }
            catch (Exception ex)
            {
                tsmiCtxMenu.Checked = !install;
                MessageBox.Show(this, "注册表写入失败：" + ex.Message, "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            AppendLog(install
                ? "已集成到 STP/STEP 右键菜单：使用easySTP转换"
                : "已移除 STP/STEP 右键菜单项");
        }

        private void SyncUiFromCfg()
        {
            chk3dxml.Checked = _cfg.Gen3dxml;
            chkOverwrite.Checked = _cfg.OverwriteExisting;
        }

        private void RefreshControls()
        {
            // 原生格式流水线必出（CATDMUUtility -part），UI 不提供勾选
            _cfg.GenNative = true;
            _cfg.Gen3dxml = chk3dxml.Checked;
            _cfg.OverwriteExisting = chkOverwrite.Checked;
        }

        // =============================================================
        // 首次启动：自动探测；仅当配置无效时弹出设置窗口
        // =============================================================
        private void EnsureConfig()
        {
            if (IsConfigValid()) return;

            // 自动扫描本机 CATIA（B30/B28...）与 CATEnv，能补齐则直接保存
            try
            {
                CatiaEnvDetector d = new CatiaEnvDetector();
                d.ScanAll();
                if (string.IsNullOrWhiteSpace(_cfg.CatStartExe) || !File.Exists(_cfg.CatStartExe))
                {
                    string pref = d.GetPreferredCatStart();
                    if (pref != "") _cfg.CatStartExe = pref;
                }
                if (string.IsNullOrWhiteSpace(_cfg.CatEnvDir) && !string.IsNullOrWhiteSpace(d.DetectedEnvDir))
                    _cfg.CatEnvDir = d.DetectedEnvDir;
                if (string.IsNullOrWhiteSpace(_cfg.CatEnvName) && d.EnvFileNames.Count > 0)
                    _cfg.CatEnvName = d.GetPreferredEnvName();
                _cfg.Save();
            }
            catch { }

            if (!IsConfigValid())
            {
                AppendLog("本机 CATIA 环境未能自动确认，请在设置窗口中确认配置。");
                OpenSettings(this, EventArgs.Empty);
            }
        }

        private bool IsConfigValid()
        {
            if (string.IsNullOrWhiteSpace(_cfg.CatStartExe) || !File.Exists(_cfg.CatStartExe)) return false;
            if (string.IsNullOrWhiteSpace(_cfg.CatEnvName)) return false;
            if (!string.IsNullOrWhiteSpace(_cfg.CatEnvDir))
            {
                string envFile = Path.Combine(_cfg.CatEnvDir, _cfg.CatEnvName + ".txt");
                if (!File.Exists(envFile)) return false;
            }
            return true;
        }

        private void UpdateEnvInfo()
        {
            bool ok = IsConfigValid();
            if (ok)
                lblEnvInfo.Text = string.Format("环境：{0}  |  {1}", _cfg.CatEnvName, _cfg.CatStartExe);
            else
                lblEnvInfo.Text = "环境：未配置（设置 → CATIA 环境设置）";
            lblEnvInfo.ForeColor = ok ? Color.FromArgb(0, 100, 0) : Color.Firebrick;
        }

        // =============================================================
        // 拖拽（主窗体全局接收，列表区亦可）
        // =============================================================
        private void MainForm_DragEnter(object sender, DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop)
                ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private void MainForm_DragDrop(object sender, DragEventArgs e)
        {
            if (_isRunning) return;
            string[] items = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (items == null) return;
            AddFiles(items);
        }

        private void AddFiles(string[] items)
        {
            List<string> files = CollectStpFiles(items);
            if (files.Count == 0)
            {
                AppendLog("拖入内容中未发现 .stp / .step 文件。");
                return;
            }

            int added = 0;
            foreach (string f in files)
            {
                if (FindItemByPath(f) != null) continue;
                ListViewItem it = new ListViewItem(Path.GetFileName(f));
                it.SubItems.Add(Path.GetDirectoryName(f));
                it.SubItems.Add(HeadlessConversionService.IsAssemblyStepFile(f) ? "装配体" : "单件");
                it.SubItems.Add("待转换");
                it.Checked = true;
                it.Tag = f;
                lvFiles.Items.Add(it);
                added++;
            }

            AppendLog(string.Format("新增 {0} 个文件，列表共 {1} 个。", added, lvFiles.Items.Count));
            UpdateListStatus();
        }

        private ListViewItem FindItemByPath(string path)
        {
            foreach (ListViewItem it in lvFiles.Items)
            {
                string s = it.Tag as string;
                if (s != null && string.Equals(s, path, StringComparison.OrdinalIgnoreCase)) return it;
            }
            return null;
        }

        private void UpdateListStatus()
        {
            if (_isRunning) return;
            lblStatus.Text = string.Format("列表 {0} 个文件，已勾选 {1} 个。",
                lvFiles.Items.Count, lvFiles.CheckedItems.Count);
        }

        /// <summary>递归扫描：支持文件直接拖入，也支持文件夹拖入（HeadlessRunner 共用）</summary>
        internal static List<string> CollectStpFiles(IEnumerable<string> items)
        {
            List<string> result = new List<string>();
            foreach (string item in items)
            {
                if (Directory.Exists(item))
                {
                    try
                    {
                        result.AddRange(Directory
                            .EnumerateFiles(item, "*", SearchOption.AllDirectories)
                            .Where(IsStpFile));
                    }
                    catch { }
                }
                else if (File.Exists(item) && IsStpFile(item))
                {
                    result.Add(item);
                }
            }
            return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static bool IsStpFile(string path)
        {
            // C# 5：不用 ?. 空条件
            string ext = Path.GetExtension(path);
            if (ext == null) return false;
            ext = ext.ToLowerInvariant();
            return ext == ".stp" || ext == ".step";
        }

        // =============================================================
        // 按钮
        // =============================================================
        private void OpenSettings(object sender, EventArgs e)
        {
            using (SettingsForm f = new SettingsForm(_cfg))
            {
                f.ShowDialog(this);
            }
            UpdateEnvInfo();
        }

        private void MnuAbout_Click(object sender, EventArgs e)
        {
            using (AboutForm f = new AboutForm())
            {
                f.ShowDialog(this);
            }
        }

        private void BtnSelectAll_Click(object sender, EventArgs e)
        {
            foreach (ListViewItem it in lvFiles.Items) it.Checked = true;
            UpdateListStatus();
        }

        private void BtnUncheckAll_Click(object sender, EventArgs e)
        {
            foreach (ListViewItem it in lvFiles.Items) it.Checked = false;
            UpdateListStatus();
        }

        private void BtnClear_Click(object sender, EventArgs e)
        {
            if (_isRunning) return;
            lvFiles.Items.Clear();
            lblStatus.Text = "列表已清空。";
        }

        private async void BtnStart_Click(object sender, EventArgs e)
        {
            RefreshControls();

            List<string> files = new List<string>();
            foreach (ListViewItem it in lvFiles.CheckedItems)
            {
                string s = it.Tag as string;
                if (!string.IsNullOrWhiteSpace(s)) files.Add(s);
            }
            if (files.Count == 0)
            {
                MessageBox.Show(this, "请先拖入 .stp / .step 文件，并勾选要转换的条目。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (!IsConfigValid())
            {
                DialogResult dr = MessageBox.Show(this,
                    "CATIA 环境配置无效。\n\n现在打开 CATIA 设置？",
                    "错误", MessageBoxButtons.YesNo, MessageBoxIcon.Error);
                if (dr == DialogResult.Yes) OpenSettings(this, EventArgs.Empty);
                return;
            }

            _cfg.Save();

            // 重置所有行状态（类型列保持拖入时的预判结果）
            foreach (ListViewItem it in lvFiles.Items)
                it.SubItems[3].Text = "待转换";

            _isRunning = true;
            _cts = new CancellationTokenSource();
            SetUiRunning(true);
            pbProgress.Value = 0;
            pbProgress.Maximum = files.Count;

            _service = new HeadlessConversionService(_cfg);
            _service.Log += s => BeginInvoke((Action)(() => AppendLog(s)));
            _service.Progress += (cur, total) => BeginInvoke((Action)(() =>
            {
                pbProgress.Maximum = Math.Max(pbProgress.Maximum, total);
                pbProgress.Value = Math.Min(pbProgress.Maximum, cur);
                lblStatus.Text = string.Format("转换中 {0}/{1}", cur, total);
            }));
            _service.FileStatus += (path, status) => BeginInvoke((Action)(() =>
            {
                ListViewItem it = FindItemByPath(path);
                if (it != null) it.SubItems[3].Text = status;
            }));
            _service.Completed += () => BeginInvoke((Action)(() =>
            {
                _isRunning = false;
                SetUiRunning(false);
                AppendLog("========== 本轮结束 ==========");
                // 打开输出所在文件夹
                HeadlessConversionService.OpenOutputFolder(files);
            }));

            try
            {
                await _service.RunBatchAsync(files);
            }
            catch (Exception ex)
            {
                AppendLog(string.Format("顶层异常：{0}", ex.Message));
            }
            finally
            {
                _isRunning = false;
                SetUiRunning(false);
                UpdateListStatus();
                // C# 5：不用 ?. 空条件
                if (_cts != null) { _cts.Dispose(); _cts = null; }
            }
        }

        private void SetUiRunning(bool running)
        {
            btnStart.Enabled = !running;
            btnCancel.Enabled = running;
            btnSelectAll.Enabled = !running;
            btnUncheckAll.Enabled = !running;
            btnClear.Enabled = !running;
            lvFiles.Enabled = !running;
            chk3dxml.Enabled = !running;
            chkOverwrite.Enabled = !running;
            mnuSettings.Enabled = !running;
            if (!running) lblStatus.Text = "就绪。";
        }

        private void BtnCancel_Click(object sender, EventArgs e)
        {
            if (_cts != null)
            {
                _cts.Cancel();
                AppendLog("用户请求取消（当前文件处理完后停止）...");
            }
        }

        // =============================================================
        // UI 辅助
        // =============================================================
        // 日志快速切换快捷键：Ctrl+Shift+L
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Shift | Keys.L))
            {
                txtLog.Visible = !txtLog.Visible;
                if (txtLog.Visible)
                {
                    this.Height += 200;
                }
                else
                {
                    this.Height -= 200;
                }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void AppendLog(string line)
        {
            if (!txtLog.Visible && txtLog.TextLength > 500000) txtLog.Clear();
            txtLog.AppendText(line + Environment.NewLine);
            txtLog.SelectionStart = txtLog.Text.Length;
            txtLog.ScrollToCaret();
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_isRunning)
            {
                DialogResult dr = MessageBox.Show(this,
                    "正在转换中，确定要退出吗？当前进程可能会遗留临时文件。",
                    "确认退出",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (dr == DialogResult.No) e.Cancel = true;
            }
            RefreshControls();
            _cfg.Save();
        }

        private void MainForm_Resize(object sender, EventArgs e)
        {
            int w = this.ClientSize.Width;
            int h = this.ClientSize.Height;
            lblEnvInfo.Width = w - 16;
            lvFiles.Width = w - 16;
            lvFiles.Height = Math.Max(120, h - 16 - 280);
            lblStatus.Top = lvFiles.Bottom + 6;
            pbProgress.Top = lblStatus.Bottom + 4;
            pbProgress.Width = w - 16;
            btnSelectAll.Top = pbProgress.Bottom + 6;
            btnUncheckAll.Top = btnSelectAll.Top;
            btnClear.Top = btnSelectAll.Bottom + 4;
            btnCancel.Top = btnClear.Top;
            btnStart.Top = btnClear.Bottom + 4;
            btnStart.Width = w - 16;
            btnUncheckAll.Left = w - 122;
            btnCancel.Left = w - 122;
            txtLog.Top = btnStart.Bottom + 4;
            txtLog.Width = w - 16;
        }
    }
}
