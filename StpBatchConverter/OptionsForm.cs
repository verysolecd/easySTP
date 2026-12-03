using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace StpBatchConverter
{
    /// <summary>
    /// 选项对话框：CATIA 环境设置（CATSTART.exe / CATEnv 目录 / 环境名）。
    /// 主界面不再放置环境配置控件，全部收敛到这里；修改即时写入 ConfigModel，
    /// 点"确定"持久化到 config.json。C# 5 兼容。
    /// </summary>
    public class OptionsForm : Form
    {
        private readonly ConfigModel _cfg;
        private readonly CatiaEnvDetector _detector;

        private Label lblCatStart;
        private Label lblEnvDir;
        private Label lblEnvName;
        private ComboBox cboCatStart;
        private TextBox txtEnvDir;
        private ComboBox cboCatEnv;
        private Button btnBrowseCatStart;
        private Button btnBrowseEnvDir;
        private Button btnRescan;
        private Button btnOk;

        public OptionsForm(ConfigModel cfg)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");
            _cfg = cfg;
            _detector = new CatiaEnvDetector();

            BuildUi();
            Scan();
        }

        private void BuildUi()
        {
            this.Text = "选项 —— CATIA 环境设置";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.ClientSize = new System.Drawing.Size(640, 176);
            this.Font = new System.Drawing.Font("Segoe UI", 9F);

            lblCatStart = new Label { Text = "CATSTART.exe：", AutoSize = true, Location = new System.Drawing.Point(12, 18) };
            cboCatStart = new ComboBox { Location = new System.Drawing.Point(110, 14), Width = 420, DropDownStyle = ComboBoxStyle.DropDown };
            btnBrowseCatStart = new Button { Text = "浏览…", Location = new System.Drawing.Point(540, 12), Width = 84 };

            lblEnvDir = new Label { Text = "CATEnv 目录：", AutoSize = true, Location = new System.Drawing.Point(12, 52) };
            txtEnvDir = new TextBox { Location = new System.Drawing.Point(110, 48), Width = 420 };
            btnBrowseEnvDir = new Button { Text = "浏览…", Location = new System.Drawing.Point(540, 46), Width = 84 };

            lblEnvName = new Label { Text = "环境名称：", AutoSize = true, Location = new System.Drawing.Point(12, 86) };
            cboCatEnv = new ComboBox { Location = new System.Drawing.Point(110, 82), Width = 420, DropDownStyle = ComboBoxStyle.DropDownList };
            btnRescan = new Button { Text = "重新探测", Location = new System.Drawing.Point(540, 80), Width = 84 };

            btnOk = new Button
            {
                Text = "确定",
                DialogResult = DialogResult.OK,
                Location = new System.Drawing.Point(540, 122),
                Width = 84,
                Height = 30
            };

            this.Controls.AddRange(new Control[]
            {
                lblCatStart, cboCatStart, btnBrowseCatStart,
                lblEnvDir, txtEnvDir, btnBrowseEnvDir,
                lblEnvName, cboCatEnv, btnRescan,
                btnOk
            });

            btnBrowseCatStart.Click += BtnBrowseCatStart_Click;
            btnBrowseEnvDir.Click += BtnBrowseEnvDir_Click;
            btnRescan.Click += BtnRescan_Click;
            txtEnvDir.Leave += (s, e) => RefreshEnvNames();
            cboCatEnv.SelectedIndexChanged += (s, e) =>
            {
                if (cboCatEnv.SelectedItem != null) _cfg.CatEnvName = cboCatEnv.SelectedItem.ToString();
            };
            this.FormClosing += OptionsForm_FormClosing;
        }

        // -------------------------------------------------------------
        // 探测 + 回填
        // -------------------------------------------------------------
        private void Scan()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                _detector.ScanAll();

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
                    _cfg.CatStartExe = _detector.GetPreferredCatStart();
                }

                if (string.IsNullOrWhiteSpace(_cfg.CatEnvDir) && !string.IsNullOrWhiteSpace(_detector.DetectedEnvDir))
                    _cfg.CatEnvDir = _detector.DetectedEnvDir;
                txtEnvDir.Text = _cfg.CatEnvDir;

                RefreshEnvNames();
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private void RefreshEnvNames()
        {
            _cfg.CatEnvDir = txtEnvDir.Text.Trim();

            string keep = cboCatEnv.SelectedItem != null ? cboCatEnv.SelectedItem.ToString() : _cfg.CatEnvName;
            cboCatEnv.Items.Clear();

            // 环境名来源：CATEnv 目录下的 *.txt（去掉后缀）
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

            if (!string.IsNullOrWhiteSpace(keep) && cboCatEnv.Items.Contains(keep))
                cboCatEnv.SelectedItem = keep;
            else if (cboCatEnv.Items.Count > 0)
                cboCatEnv.SelectedIndex = 0;
        }

        // -------------------------------------------------------------
        // 按钮
        // -------------------------------------------------------------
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
                        cboCatStart.Items.Add(ofd.FileName);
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
                }
            }
        }

        private void BtnRescan_Click(object sender, EventArgs e)
        {
            Scan();
        }

        private void OptionsForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            // 无论确定/取消，都把当前编辑值写回配置（确定时再落盘）
            _cfg.CatStartExe = cboCatStart.Text.Trim();
            _cfg.CatEnvDir = txtEnvDir.Text.Trim();
            if (cboCatEnv.SelectedItem != null)
                _cfg.CatEnvName = cboCatEnv.SelectedItem.ToString();

            if (DialogResult == DialogResult.OK) _cfg.Save();
        }
    }
}
