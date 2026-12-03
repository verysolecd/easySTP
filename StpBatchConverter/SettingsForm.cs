using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace StpBatchConverter
{
    public partial class SettingsForm : Form
    {
        private readonly ConfigModel _cfg;
        private readonly CatiaEnvDetector _detector;

        private ComboBox cboCatStart;
        private TextBox txtEnvDir;
        private ComboBox cboCatEnv;
        private NumericUpDown numConcurrency;
        private Button btnBrowseCatStart;
        private Button btnBrowseEnvDir;
        private Button btnRescan;
        private Button btnOk;
        private Button btnCancel;

        public SettingsForm(ConfigModel cfg)
        {
            _cfg = cfg;
            _detector = new CatiaEnvDetector();
            InitializeComponent();
            LoadConfig();
        }

        private void InitializeComponent()
        {
            this.Text = "环境设置";
            this.Size = new System.Drawing.Size(560, 320);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;

            Label lblCatStart = new Label { Text = "CATSTART.exe：", Location = new System.Drawing.Point(20, 20), AutoSize = true };
            cboCatStart = new ComboBox { Location = new System.Drawing.Point(120, 16), Width = 320, DropDownStyle = ComboBoxStyle.DropDown };
            btnBrowseCatStart = new Button { Text = "浏览…", Location = new System.Drawing.Point(450, 14), Width = 70 };

            Label lblEnvDir = new Label { Text = "CATEnv 目录：", Location = new System.Drawing.Point(20, 60), AutoSize = true };
            txtEnvDir = new TextBox { Location = new System.Drawing.Point(120, 56), Width = 320 };
            btnBrowseEnvDir = new Button { Text = "浏览…", Location = new System.Drawing.Point(450, 54), Width = 70 };

            Label lblCatEnv = new Label { Text = "环境名称：", Location = new System.Drawing.Point(20, 100), AutoSize = true };
            cboCatEnv = new ComboBox { Location = new System.Drawing.Point(120, 96), Width = 320, DropDownStyle = ComboBoxStyle.DropDownList };
            btnRescan = new Button { Text = "重新探测", Location = new System.Drawing.Point(450, 94), Width = 70 };

            Label lblConcurrency = new Label { Text = "并发数（1-4）：", Location = new System.Drawing.Point(20, 140), AutoSize = true };
            numConcurrency = new NumericUpDown
            {
                Location = new System.Drawing.Point(120, 136),
                Width = 60,
                Minimum = 1,
                Maximum = 4,
                Value = 2
            };

            btnOk = new Button { Text = "确定", DialogResult = DialogResult.OK, Location = new System.Drawing.Point(360, 220), Width = 75 };
            btnCancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Location = new System.Drawing.Point(445, 220), Width = 75 };

            this.Controls.AddRange(new Control[]
            {
                lblCatStart, cboCatStart, btnBrowseCatStart,
                lblEnvDir, txtEnvDir, btnBrowseEnvDir,
                lblCatEnv, cboCatEnv, btnRescan,
                lblConcurrency, numConcurrency,
                btnOk, btnCancel
            });

            btnBrowseCatStart.Click += BtnBrowseCatStart_Click;
            btnBrowseEnvDir.Click += BtnBrowseEnvDir_Click;
            btnRescan.Click += BtnRescan_Click;
            btnOk.Click += BtnOk_Click;

            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;
        }

        private void LoadConfig()
        {
            _detector.ScanAll();

            cboCatStart.Items.Clear();
            foreach (string p in _detector.CatStartCandidates) cboCatStart.Items.Add(p);
            if (!string.IsNullOrWhiteSpace(_cfg.CatStartExe))
            {
                if (!cboCatStart.Items.Contains(_cfg.CatStartExe))
                    cboCatStart.Items.Insert(0, _cfg.CatStartExe);
                cboCatStart.SelectedItem = _cfg.CatStartExe;
            }
            else if (_detector.GetPreferredCatStart() != "")
            {
                cboCatStart.SelectedItem = _detector.GetPreferredCatStart();
            }

            txtEnvDir.Text = _cfg.CatEnvDir;
            RefreshEnvNames();

            if (_cfg.MaxConcurrency >= 1 && _cfg.MaxConcurrency <= 4)
                numConcurrency.Value = _cfg.MaxConcurrency;
        }

        private void RefreshEnvNames()
        {
            string keep = cboCatEnv.SelectedItem != null ? cboCatEnv.SelectedItem.ToString() : _cfg.CatEnvName;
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

            if (!string.IsNullOrWhiteSpace(keep) && cboCatEnv.Items.Contains(keep))
                cboCatEnv.SelectedItem = keep;
            else if (cboCatEnv.Items.Count > 0)
                cboCatEnv.SelectedIndex = 0;
        }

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
            _detector.ScanAll();
            LoadConfig();
        }

        private void BtnOk_Click(object sender, EventArgs e)
        {
            _cfg.CatStartExe = cboCatStart.Text.Trim();
            _cfg.CatEnvDir = txtEnvDir.Text.Trim();
            if (cboCatEnv.SelectedItem != null)
                _cfg.CatEnvName = cboCatEnv.SelectedItem.ToString();
            _cfg.MaxConcurrency = (int)numConcurrency.Value;
            _cfg.Save();
        }
    }
}
