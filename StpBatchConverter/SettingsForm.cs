using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace StpBatchConverter
{
    /// <summary>
    /// CATIA 环境设置对话框（商业软件风格）：
    /// 分组布局 + 实时校验（ErrorProvider + 彩色提示）+ 工具提示 +
    /// 确定/应用/取消（取消不保存，应用即时落盘）。C# 5 兼容。
    /// </summary>
    public class SettingsForm : Form
    {
        private readonly ConfigModel _cfg;
        private readonly CatiaEnvDetector _detector;
        private readonly ToolTip _tip = new ToolTip();
        private readonly ErrorProvider _err = new ErrorProvider();

        private ComboBox cboCatStart;
        private TextBox txtEnvDir;
        private ComboBox cboCatEnv;
        private NumericUpDown numConcurrency;
        private Button btnBrowseCatStart;
        private Button btnBrowseEnvDir;
        private Button btnRescan;
        private Button btnTest;
        private Button btnOk;
        private Button btnApply;
        private Button btnCancel;
        private Label lblStartHint;
        private Label lblEnvHint;
        private Label lblTestResult;
        private Label lblStatus;

        private bool _loading;

        public SettingsForm(ConfigModel cfg)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");
            _cfg = cfg;
            _detector = new CatiaEnvDetector();
            _err.BlinkStyle = ErrorBlinkStyle.NeverBlink;
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (Stream st = asm.GetManifestResourceStream("StpBatchConverter.easySTP.ico"))
                {
                    if (st != null) this.Icon = new Icon(st);
                }
            }
            catch { }
            BuildUi();
            LoadConfig();
        }

        // =============================================================
        // 界面
        // =============================================================
        private void BuildUi()
        {
            this.Text = "CATIA 设置";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.ClientSize = new Size(524, 470);
            this.Font = new Font("Segoe UI", 9F);

            // ---------- 组 1：CATIA 安装 ----------
            GroupBox grpInstall = new GroupBox
            {
                Text = "CATIA 安装",
                Location = new Point(12, 10),
                Size = new Size(500, 84)
            };
            Label l1 = new Label { Text = "CATSTART.exe：", Location = new Point(14, 30), AutoSize = true };
            cboCatStart = new ComboBox { Location = new Point(120, 26), Width = 296, DropDownStyle = ComboBoxStyle.DropDown };
            btnBrowseCatStart = new Button { Text = "浏览…", Location = new Point(424, 25), Width = 62, Height = 26 };
            lblStartHint = new Label { Location = new Point(120, 54), AutoSize = true, ForeColor = Color.DimGray };
            grpInstall.Controls.AddRange(new Control[] { l1, cboCatStart, btnBrowseCatStart, lblStartHint });

            // ---------- 组 2：运行环境 ----------
            GroupBox grpEnv = new GroupBox
            {
                Text = "运行环境（CATEnv）",
                Location = new Point(12, 104),
                Size = new Size(500, 148)
            };
            Label l2 = new Label { Text = "环境目录：", Location = new Point(14, 30), AutoSize = true };
            txtEnvDir = new TextBox { Location = new Point(120, 26), Width = 296 };
            btnBrowseEnvDir = new Button { Text = "浏览…", Location = new Point(424, 25), Width = 62, Height = 26 };

            Label l3 = new Label { Text = "环境名称：", Location = new Point(14, 66), AutoSize = true };
            cboCatEnv = new ComboBox { Location = new Point(120, 62), Width = 296, DropDownStyle = ComboBoxStyle.DropDownList };
            btnRescan = new Button { Text = "重新探测", Location = new Point(410, 61), Width = 76, Height = 26 };

            Label l4 = new Label
            {
                Text = "提示：-env 与 -direnv 必须匹配，否则 CATSTART 报退出码 18。",
                Location = new Point(14, 96),
                AutoSize = true,
                ForeColor = Color.DimGray
            };
            lblEnvHint = new Label { Location = new Point(14, 118), AutoSize = true, ForeColor = Color.DimGray };
            grpEnv.Controls.AddRange(new Control[] { l2, txtEnvDir, btnBrowseEnvDir, l3, cboCatEnv, btnRescan, l4, lblEnvHint });

            // ---------- 组 3：并发性能 ----------
            GroupBox grpPerf = new GroupBox
            {
                Text = "并发性能",
                Location = new Point(12, 262),
                Size = new Size(500, 76)
            };
            Label l5 = new Label { Text = "并发线程数：", Location = new Point(14, 30), AutoSize = true };
            numConcurrency = new NumericUpDown
            {
                Location = new Point(120, 26),
                Width = 60,
                Minimum = 1,
                Maximum = 4,
                Value = 2,
                TextAlign = HorizontalAlignment.Center
            };
            Label l6 = new Label
            {
                Text = "1 = 最稳定    2 = 推荐    3-4 = 多许可 / 高配机器",
                Location = new Point(196, 30),
                AutoSize = true,
                ForeColor = Color.DimGray
            };
            grpPerf.Controls.AddRange(new Control[] { l5, numConcurrency, l6 });

            // ---------- 组 4：环境自检 ----------
            GroupBox grpTest = new GroupBox
            {
                Text = "环境自检",
                Location = new Point(12, 348),
                Size = new Size(500, 68)
            };
            btnTest = new Button { Text = "运行自检", Location = new Point(14, 26), Width = 90, Height = 28 };
            lblTestResult = new Label { Location = new Point(120, 32), AutoSize = true, ForeColor = Color.DimGray, Text = "尚未运行" };
            grpTest.Controls.AddRange(new Control[] { btnTest, lblTestResult });

            // ---------- 底部按钮 ----------
            lblStatus = new Label
            {
                Text = "",
                Location = new Point(14, 436),
                AutoSize = true,
                ForeColor = Color.DimGray
            };
            btnOk = new Button { Text = "确定", Location = new Point(284, 428), Width = 74, Height = 30 };
            btnApply = new Button { Text = "应用", Location = new Point(364, 428), Width = 74, Height = 30 };
            btnCancel = new Button { Text = "取消", Location = new Point(444, 428), Width = 66, Height = 30, DialogResult = DialogResult.Cancel };

            this.Controls.AddRange(new Control[]
            {
                grpInstall, grpEnv, grpPerf, grpTest,
                lblStatus, btnOk, btnApply, btnCancel
            });

            // ---------- 工具提示 ----------
            _tip.SetToolTip(cboCatStart, "CATSTART.exe 用于静默拉起 CATIA 命令行工具，通常位于 <安装目录>\\win_b64\\code\\bin\\");
            _tip.SetToolTip(txtEnvDir, "存放 CATEnv .txt 配置文件的目录，对应 CATSTART 的 -direnv 参数");
            _tip.SetToolTip(cboCatEnv, "环境配置文件名（不含 .txt），对应 CATSTART 的 -env 参数");
            _tip.SetToolTip(numConcurrency, "同时运行的 CATIA 转换进程数。每个进程占用一个会话许可，建议 2");
            _tip.SetToolTip(btnTest, "校验当前配置：CATSTART 是否存在、环境文件是否匹配");

            // ---------- 事件 ----------
            btnBrowseCatStart.Click += BtnBrowseCatStart_Click;
            btnBrowseEnvDir.Click += BtnBrowseEnvDir_Click;
            btnRescan.Click += BtnRescan_Click;
            btnTest.Click += BtnTest_Click;
            btnOk.Click += BtnOk_Click;
            btnApply.Click += BtnApply_Click;

            cboCatStart.TextChanged += OnChanged;
            txtEnvDir.TextChanged += OnChanged;
            txtEnvDir.Leave += (s, e) => { if (!_loading) RefreshEnvNames(); };
            cboCatEnv.SelectedIndexChanged += OnChanged;
            numConcurrency.ValueChanged += OnChanged;

            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;
        }

        // =============================================================
        // 数据装载 / 校验
        // =============================================================
        private void LoadConfig()
        {
            _loading = true;
            try
            {
                Cursor = Cursors.WaitCursor;
                _detector.ScanAll();

                cboCatStart.Items.Clear();
                foreach (string p in _detector.CatStartCandidates) cboCatStart.Items.Add(p);
                cboCatStart.Text = _cfg.CatStartExe;
                if (string.IsNullOrWhiteSpace(_cfg.CatStartExe) && _detector.GetPreferredCatStart() != "")
                    cboCatStart.Text = _detector.GetPreferredCatStart();

                txtEnvDir.Text = _cfg.CatEnvDir;
                if (string.IsNullOrWhiteSpace(_cfg.CatEnvDir) && !string.IsNullOrWhiteSpace(_detector.DetectedEnvDir))
                    txtEnvDir.Text = _detector.DetectedEnvDir;

                RefreshEnvNames();

                if (_cfg.MaxConcurrency >= 1 && _cfg.MaxConcurrency <= 4)
                    numConcurrency.Value = _cfg.MaxConcurrency;
            }
            finally
            {
                _loading = false;
                Cursor = Cursors.Default;
                lblStatus.Text = "";
                ValidateLive();
            }
        }

        private void RefreshEnvNames()
        {
            _loading = true;
            try
            {
                string keep = cboCatEnv.SelectedItem != null ? cboCatEnv.SelectedItem.ToString() : _cfg.CatEnvName;
                cboCatEnv.Items.Clear();

                string dir = txtEnvDir.Text.Trim();
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                {
                    try
                    {
                        foreach (string f in Directory.GetFiles(dir, "*.txt"))
                        {
                            string n = Path.GetFileNameWithoutExtension(f);
                            if (!cboCatEnv.Items.Contains(n)) cboCatEnv.Items.Add(n);
                        }
                    }
                    catch { }
                }
                foreach (string n in _detector.EnvFileNames)
                    if (!cboCatEnv.Items.Contains(n)) cboCatEnv.Items.Add(n);

                if (!string.IsNullOrWhiteSpace(keep) && cboCatEnv.Items.Contains(keep))
                    cboCatEnv.SelectedItem = keep;
                else if (cboCatEnv.Items.Count > 0)
                    cboCatEnv.SelectedIndex = 0;
            }
            finally
            {
                _loading = false;
            }
        }

        private void OnChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            lblStatus.Text = "有未应用的修改";
            lblStatus.ForeColor = Color.DarkOrange;
            ValidateLive();
        }

        /// <summary>实时校验：CATSTART 路径与环境文件匹配，绿✓/红✗ + ErrorProvider</summary>
        private void ValidateLive()
        {
            // CATSTART
            string exe = cboCatStart.Text.Trim();
            bool startOk = !string.IsNullOrWhiteSpace(exe) && File.Exists(exe);
            if (startOk)
            {
                Match m = Regex.Match(exe, @"[\\/](B\d+|R\d{4})", RegexOptions.IgnoreCase);
                lblStartHint.Text = m.Success
                    ? string.Format("✓ 已识别版本 {0}", m.Groups[1].Value.ToUpperInvariant())
                    : "✓ 文件有效";
                lblStartHint.ForeColor = Color.ForestGreen;
                _err.SetError(cboCatStart, "");
            }
            else
            {
                lblStartHint.Text = string.IsNullOrWhiteSpace(exe) ? "未选择" : "✗ 文件不存在";
                lblStartHint.ForeColor = Color.Firebrick;
                _err.SetError(cboCatStart, string.IsNullOrWhiteSpace(exe) ? "请选择 CATSTART.exe" : "文件不存在");
            }

            // 环境
            string dir = txtEnvDir.Text.Trim();
            string name = cboCatEnv.SelectedItem != null ? cboCatEnv.SelectedItem.ToString() : "";
            if (string.IsNullOrEmpty(name))
            {
                lblEnvHint.Text = "✗ 未找到任何 CATEnv 环境文件，请确认环境目录";
                lblEnvHint.ForeColor = Color.Firebrick;
                _err.SetError(cboCatEnv, "无可用环境");
            }
            else
            {
                string envFile = Path.Combine(dir, name + ".txt");
                bool envOk = Directory.Exists(dir) && File.Exists(envFile);
                lblEnvHint.Text = envOk
                    ? string.Format("✓ {0}", envFile)
                    : string.Format("✗ 环境文件不存在：{0}", envFile);
                lblEnvHint.ForeColor = envOk ? Color.ForestGreen : Color.Firebrick;
                _err.SetError(txtEnvDir, "");
                _err.SetError(cboCatEnv, envOk ? "" : "-env 与 -direnv 不匹配");
            }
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
                    if (!cboCatStart.Items.Contains(ofd.FileName)) cboCatStart.Items.Add(ofd.FileName);
                    cboCatStart.SelectedItem = ofd.FileName;
                }
            }
        }

        private void BtnBrowseEnvDir_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog
            {
                Description = "选择包含 CATEnv .txt 文件的目录",
                ShowNewFolderButton = false
            })
            {
                if (!string.IsNullOrWhiteSpace(txtEnvDir.Text) && Directory.Exists(txtEnvDir.Text))
                    fbd.SelectedPath = txtEnvDir.Text;
                if (fbd.ShowDialog(this) == DialogResult.OK)
                {
                    txtEnvDir.Text = fbd.SelectedPath;
                    RefreshEnvNames();
                    OnChanged(sender, e);
                }
            }
        }

        private void BtnRescan_Click(object sender, EventArgs e)
        {
            LoadConfig();
            lblStatus.Text = "已重新探测本机 CATIA 环境";
            lblStatus.ForeColor = Color.DimGray;
        }

        private void BtnTest_Click(object sender, EventArgs e)
        {
            btnTest.Enabled = false;
            try
            {
                lblTestResult.Text = "检查中...";
                lblTestResult.ForeColor = Color.DimGray;
                Application.DoEvents();

                string exe = cboCatStart.Text.Trim();
                string dir = txtEnvDir.Text.Trim();
                string name = cboCatEnv.SelectedItem != null ? cboCatEnv.SelectedItem.ToString() : "";

                if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
                {
                    lblTestResult.Text = "✗ CATSTART.exe 无效";
                    lblTestResult.ForeColor = Color.Firebrick;
                    return;
                }
                if (string.IsNullOrEmpty(name))
                {
                    lblTestResult.Text = "✗ 未选择环境名称";
                    lblTestResult.ForeColor = Color.Firebrick;
                    return;
                }
                string envFile = Path.Combine(dir, name + ".txt");
                if (!File.Exists(envFile))
                {
                    lblTestResult.Text = "✗ 环境文件不存在：" + envFile;
                    lblTestResult.ForeColor = Color.Firebrick;
                    return;
                }

                lblTestResult.Text = "✓ 配置有效，可执行转换";
                lblTestResult.ForeColor = Color.ForestGreen;
            }
            finally
            {
                btnTest.Enabled = true;
            }
        }

        private void BtnOk_Click(object sender, EventArgs e)
        {
            if (!Commit()) return;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void BtnApply_Click(object sender, EventArgs e)
        {
            if (!Commit()) return;
            lblStatus.Text = string.Format("已保存  {0}", DateTime.Now.ToString("HH:mm:ss"));
            lblStatus.ForeColor = Color.ForestGreen;
        }

        /// <summary>写回 ConfigModel 并落盘；校验失败返回 false</summary>
        private bool Commit()
        {
            string exe = cboCatStart.Text.Trim();
            string dir = txtEnvDir.Text.Trim();
            string name = cboCatEnv.SelectedItem != null ? cboCatEnv.SelectedItem.ToString() : "";

            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            {
                MessageBox.Show(this, "CATSTART.exe 路径无效，请修正后再保存。", "校验失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (string.IsNullOrEmpty(name))
            {
                MessageBox.Show(this, "环境名称未选择，请修正后再保存。", "校验失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            _cfg.CatStartExe = exe;
            _cfg.CatEnvDir = dir;
            _cfg.CatEnvName = name;
            _cfg.MaxConcurrency = (int)numConcurrency.Value;
            _cfg.Save();
            return true;
        }
    }
}
