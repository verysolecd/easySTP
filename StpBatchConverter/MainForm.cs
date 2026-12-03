using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace StpBatchConverter
{
    public partial class MainForm : Form
    {
        private ConfigModel _cfg;
        private CatiaEnvDetector _detector;
        private HeadlessConversionService _service;
        private CancellationTokenSource _cts;
        private bool _isRunning;

        // Tab1：单个文件；Tab2：批量文件列表
        private string _fastFile;
        private readonly List<string> _batchFiles = new List<string>();

        public MainForm()
        {
            InitializeComponent();
            _cfg = ConfigModel.Load();
            _detector = new CatiaEnvDetector();
            InitEnvironment();
            RefreshControls();
        }

        // =============================================================
        // 启动：探测 + 回填 UI
        // =============================================================
        private void InitEnvironment()
        {
            _detector.ScanAll();

            // CATSTART
            cboCatStart.Items.Clear();
            foreach (string p in _detector.CatStartCandidates) cboCatStart.Items.Add(p);
            if (!string.IsNullOrWhiteSpace(_cfg.CatStartExe) && File.Exists(_cfg.CatStartExe))
            {
                if (!cboCatStart.Items.Contains(_cfg.CatStartExe))
                    cboCatStart.Items.Insert(0, _cfg.CatStartExe);
                cboCatStart.SelectedItem = _cfg.CatStartExe;
            }
            else if (_detector.GetPreferredCatStart() != "")
            {
                cboCatStart.SelectedItem = _detector.GetPreferredCatStart();
            }

            // CATEnv：合并两个来源 —— 配置的 CatEnvDir（如 D:\catia\ENV）+ 自动探测目录
            // （否则配置里存的 B30_CAA 不在探测列表时会被丢弃，回退成错误环境名）
            cboCatEnv.Items.Clear();
            if (!string.IsNullOrWhiteSpace(_cfg.CatEnvDir) && Directory.Exists(_cfg.CatEnvDir))
            {
                try
                {
                    foreach (string f in Directory.GetFiles(_cfg.CatEnvDir, "*.txt"))
                    {
                        string n = Path.GetFileNameWithoutExtension(f);
                        if (!cboCatEnv.Items.Contains(n)) cboCatEnv.Items.Add(n);
                    }
                }
                catch { }
            }
            foreach (string n in _detector.EnvFileNames)
                if (!cboCatEnv.Items.Contains(n)) cboCatEnv.Items.Add(n);

            if (!string.IsNullOrWhiteSpace(_cfg.CatEnvName) && cboCatEnv.Items.Contains(_cfg.CatEnvName))
                cboCatEnv.SelectedItem = _cfg.CatEnvName;
            else if (cboCatEnv.Items.Count > 0)
                cboCatEnv.SelectedIndex = 0;

            if (string.IsNullOrWhiteSpace(_cfg.CatEnvDir) && !string.IsNullOrWhiteSpace(_detector.DetectedEnvDir))
                _cfg.CatEnvDir = _detector.DetectedEnvDir;

            // 批处理名
            if (!string.IsNullOrWhiteSpace(_cfg.BatchName))
                txtBatch.Text = _cfg.BatchName;

            // 并发数（旧 config.json 无此字段时保持默认 2）
            if (_cfg.MaxConcurrency >= 1 && _cfg.MaxConcurrency <= 4)
                numConcurrency.Value = _cfg.MaxConcurrency;
        }

        private void RefreshControls()
        {
            // 同步 cfg -> UI（原生格式两页都必出，作为 3dxml 的中间桥梁）
            _cfg.GenNative = true;
            _cfg.Gen3dxml = chk3dxml.Checked;
            _cfg.OverwriteExisting = chkOverwrite.Checked;
            _cfg.CatStartExe = cboCatStart.Text;
            _cfg.CatEnvName = cboCatEnv.Text;
            _cfg.BatchName = txtBatch.Text.Trim();
            _cfg.MaxConcurrency = (int)numConcurrency.Value;
        }

        // =============================================================
        // 拖拽区（两页各自独立）
        // =============================================================
        private void PnlDrop_Paint(object sender, PaintEventArgs e)
        {
            Panel pnl = sender as Panel;
            if (pnl == null) return;
            Rectangle rect = pnl.ClientRectangle;
            using (Pen pen = new Pen(Color.FromArgb(120, 160, 200), 2))
            {
                pen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
                e.Graphics.DrawRectangle(pen, 2, 2, rect.Width - 4, rect.Height - 4);
            }
        }

        private void PnlFastDrop_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
            else
                e.Effect = DragDropEffects.None;
        }

        private void PnlBatchDrop_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
            else
                e.Effect = DragDropEffects.None;
        }

        private void PnlDrop_DragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        /// <summary>Tab1：仅接收单个 .stp/.step 文件</summary>
        private void PnlFastDrop_DragDrop(object sender, DragEventArgs e)
        {
            string[] items = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (items == null) return;

            bool hasFolder = false;
            foreach (string it in items)
                if (Directory.Exists(it)) { hasFolder = true; break; }

            List<string> files = CollectStpFiles(items);

            if (hasFolder || files.Count > 1)
            {
                DialogResult dr = MessageBox.Show(this,
                    "【极速单件转换】仅支持单个 .stp / .step 文件。\n\n检测到多个文件或文件夹，是否切换到【标准批量 / 总成转换】页处理？",
                    "提示", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr == DialogResult.Yes)
                {
                    tabControl.SelectedIndex = 1;
                    AcceptBatchFiles(items);
                }
                return;
            }

            if (files.Count == 0)
            {
                MessageBox.Show(this, "未发现 .stp / .step 文件。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _fastFile = files[0];
            lblFastFile.Text = "已选择：" + _fastFile;
            AppendLog(string.Format("[极速单件] 已选择文件：{0}", Path.GetFileName(_fastFile)));
            lblStatus.Text = "待转换：1 个文件（极速单件）";
        }

        /// <summary>Tab2：接收多文件 / 文件夹</summary>
        private void PnlBatchDrop_DragDrop(object sender, DragEventArgs e)
        {
            string[] items = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (items == null) return;
            AcceptBatchFiles(items);
        }

        private void AcceptBatchFiles(string[] items)
        {
            List<string> files = CollectStpFiles(items);
            if (files.Count == 0)
            {
                MessageBox.Show(this, "未发现 .stp / .step 文件。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _batchFiles.Clear();
            _batchFiles.AddRange(files);
            lstBatchFiles.Items.Clear();
            foreach (string f in files) lstBatchFiles.Items.Add(f);
            AppendLog(string.Format("[标准批量] 已收集 {0} 个 STP 文件。", files.Count));
            lblStatus.Text = string.Format("待转换：{0} 个文件（标准批量）", files.Count);
        }

        /// <summary>递归扫描：支持文件直接拖入，也支持文件夹拖入</summary>
        private static List<string> CollectStpFiles(IEnumerable<string> items)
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
            // C# 5：path?.ToLowerInvariant() 里的 ?. 不能用
            string ext = Path.GetExtension(path);
            if (ext == null) return false;
            ext = ext.ToLowerInvariant();
            return ext == ".stp" || ext == ".step";
        }

        // =============================================================
        // 按钮
        // =============================================================
        private void BtnBrowseCatStart_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog
            {
                Filter = "CATSTART.exe|CATSTART.exe|可执行文件|*.exe|所有文件|*.*",
                Title = "选择 CATSTART.exe",
                FileName = cboCatStart.Text
            })
            {
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    if (!cboCatStart.Items.Contains(ofd.FileName))
                        cboCatStart.Items.Insert(0, ofd.FileName);
                    cboCatStart.SelectedItem = ofd.FileName;
                }
            }
        }

        private void BtnBrowseCatEnv_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog
            {
                Description = "选择包含 CATEnv .txt 文件的目录（如 CATEnv）",
                ShowNewFolderButton = false
            })
            {
                if (!string.IsNullOrWhiteSpace(_cfg.CatEnvDir) && Directory.Exists(_cfg.CatEnvDir))
                    fbd.SelectedPath = _cfg.CatEnvDir;

                if (fbd.ShowDialog(this) == DialogResult.OK)
                {
                    _cfg.CatEnvDir = fbd.SelectedPath;
                    var names = Directory.EnumerateFiles(fbd.SelectedPath, "*.txt")
                        .Select(Path.GetFileNameWithoutExtension).OrderBy(n => n).ToList();
                    cboCatEnv.Items.Clear();
                    foreach (string n in names) cboCatEnv.Items.Add(n);
                    if (names.Count > 0) cboCatEnv.SelectedIndex = 0;
                }
            }
        }

        private void BtnRescan_Click(object sender, EventArgs e)
        {
            _detector.ScanAll();
            InitEnvironment();
            AppendLog("已重新探测 CATIA 环境。");
        }

        private async void BtnStart_Click(object sender, EventArgs e)
        {
            RefreshControls();

            bool fastMode = tabControl.SelectedIndex == 0;
            List<string> files = fastMode
                ? (string.IsNullOrEmpty(_fastFile) ? new List<string>() : new List<string> { _fastFile })
                : _batchFiles;

            if (files.Count == 0)
            {
                MessageBox.Show(this,
                    fastMode ? "请先拖入单个 .stp / .step 文件。" : "请先拖入 .stp / .step 文件或文件夹。",
                    "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (string.IsNullOrWhiteSpace(_cfg.CatStartExe) || !File.Exists(_cfg.CatStartExe))
            {
                MessageBox.Show(this, "CATSTART.exe 路径无效，请先配置。", "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (string.IsNullOrWhiteSpace(_cfg.CatEnvName))
            {
                MessageBox.Show(this, "CATEnv 环境名未选择。", "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            // 防呆：-env 与 -direnv 必须匹配（环境 .txt 文件真实存在），
            // 否则 CATSTART 报 "Unable to find the environment" 退出码 18
            if (!string.IsNullOrWhiteSpace(_cfg.CatEnvDir))
            {
                string envFile = Path.Combine(_cfg.CatEnvDir, _cfg.CatEnvName + ".txt");
                if (!File.Exists(envFile))
                {
                    MessageBox.Show(this,
                        string.Format("环境文件不存在：\n{0}\n\n请检查 CATEnv 环境与目录是否匹配。", envFile),
                        "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }

            _cfg.Save();

            _isRunning = true;
            _cts = new CancellationTokenSource();
            btnStart.Enabled = false;
            btnCancel.Enabled = true;
            tabControl.Enabled = false;
            grpEnv.Enabled = false;
            chk3dxml.Enabled = false;
            chkOverwrite.Enabled = false;
            pbProgress.Value = 0;
            pbProgress.Maximum = fastMode ? 1 : files.Count * (_cfg.Gen3dxml ? 2 : 1);

            _service = new HeadlessConversionService(_cfg);
            _service.Log += s => BeginInvoke((Action)(() => AppendLog(s)));
            _service.Progress += (cur, total) => BeginInvoke((Action)(() =>
            {
                pbProgress.Maximum = Math.Max(pbProgress.Maximum, total);
                pbProgress.Value = Math.Min(pbProgress.Maximum, cur);
                lblStatus.Text = string.Format("转换中 {0}/{1}", cur, total);
            }));
            _service.Completed += () => BeginInvoke((Action)(() =>
            {
                _isRunning = false;
                btnStart.Enabled = true;
                btnCancel.Enabled = false;
                tabControl.Enabled = true;
                grpEnv.Enabled = true;
                chk3dxml.Enabled = true;
                chkOverwrite.Enabled = true;
                lblStatus.Text = "就绪。";
                AppendLog("========== 本轮结束 ==========");
            }));

            try
            {
                if (fastMode)
                    await _service.RunSingleFastAsync(_fastFile);
                else
                    await _service.RunBatchCatUtilAsync(files);
            }
            catch (Exception ex)
            {
                AppendLog(string.Format("顶层异常：{0}", ex.Message));
            }
            finally
            {
                _isRunning = false;
                btnStart.Enabled = true;
                btnCancel.Enabled = false;
                tabControl.Enabled = true;
                grpEnv.Enabled = true;
                chk3dxml.Enabled = true;
                chkOverwrite.Enabled = true;
                lblStatus.Text = "就绪。";
                // C# 5：不用 ?. 空条件
                if (_cts != null) { _cts.Dispose(); _cts = null; }
            }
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
        private void AppendLog(string line)
        {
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
            grpEnv.Width = this.ClientSize.Width - 24;
            cboCatStart.Width = grpEnv.Width - 330;
            btnRescan.Left = cboCatStart.Right + 12;
            btnBrowseCatStart.Left = btnRescan.Left - 82;
            cboCatEnv.Width = Math.Max(180, (grpEnv.Width - 460) / 2);
            btnBrowseCatEnv.Left = cboCatEnv.Right + 10;

            tabControl.Width = this.ClientSize.Width - 24;
            grpOptions.Width = this.ClientSize.Width - 24;
            pbProgress.Width = this.ClientSize.Width - 24;
            txtLog.Width = this.ClientSize.Width - 24;
            txtLog.Height = this.ClientSize.Height - txtLog.Top - 12;
        }
    }
}
