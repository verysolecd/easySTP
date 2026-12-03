using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace StpBatchConverter
{
    /// <summary>
    /// 关于对话框：独立开发者标准格式（软件信息 / 联系邮箱 / 公众号链接）。
    /// C# 5 兼容。
    /// </summary>
    public class AboutForm : Form
    {
        private const string WechatUrl =
            "https://mp.weixin.qq.com/s?__biz=MzU5MTk1MDUwNg==&mid=2247484525&idx=1" +
            "&sn=554a37aff4bc876424043a9aa5968d6d&scene=21" +
            "&poc_token=HCUyg2ijuHYXMx810A5yID4tAYIemJFdJ7FpVvew";

        public AboutForm()
        {
            BuildUi();
        }

        private void BuildUi()
        {
            this.Text = "关于 easySTP";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.ClientSize = new Size(420, 300);
            this.Font = new Font("Segoe UI", 9F);

            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (System.IO.Stream st = asm.GetManifestResourceStream("StpBatchConverter.easySTP.ico"))
                {
                    if (st != null) this.Icon = new Icon(st);
                }
            }
            catch { }

            // 图标 + 软件名 + 版本
            PictureBox pic = new PictureBox
            {
                Image = SystemIcons.Application.ToBitmap(),
                SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(20, 20),
                Size = new Size(48, 48)
            };
            try
            {
                if (this.Icon != null) pic.Image = this.Icon.ToBitmap();
            }
            catch { }

            Version ver = Assembly.GetExecutingAssembly().GetName().Version;
            Label lblName = new Label
            {
                Text = "easySTP",
                Font = new Font("Segoe UI", 15F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(84, 20)
            };
            Label lblVer = new Label
            {
                Text = string.Format("版本 v{0}.{1}.{2}（独立开发者作品）", ver.Major, ver.Minor, ver.Build),
                AutoSize = true,
                ForeColor = Color.DimGray,
                Location = new Point(86, 50)
            };

            Label lblDesc = new Label
            {
                Text = "CATIA STP 静默批量转换工具：无需打开 CATIA 界面，\n" +
                       "单件 -> CATPart，装配体 -> 同名子文件夹 CATProduct，\n" +
                       "3DXML 轻量化输出，支持拖拽 / 拖到图标 / 右键菜单。",
                Location = new Point(20, 84),
                Size = new Size(384, 58),
                ForeColor = Color.FromArgb(60, 60, 60)
            };

            Label sep = new Label
            {
                BorderStyle = BorderStyle.Fixed3D,
                Location = new Point(20, 150),
                Size = new Size(384, 2)
            };

            // 联系信息
            Label lblMailTitle = new Label { Text = "反馈邮箱：", Location = new Point(20, 166), AutoSize = true };
            LinkLabel lblMail = new LinkLabel
            {
                Text = "verysolecd@hotmail.com",
                Location = new Point(90, 166),
                AutoSize = true,
                LinkColor = Color.FromArgb(0, 102, 204)
            };
            lblMail.LinkClicked += delegate
            {
                try { Process.Start("mailto:verysolecd@hotmail.com"); } catch { }
            };

            Label lblWechatTitle = new Label { Text = "公众号：", Location = new Point(20, 196), AutoSize = true };
            LinkLabel lblWechat = new LinkLabel
            {
                Text = "键盘造车手",
                Location = new Point(90, 196),
                AutoSize = true,
                LinkColor = Color.FromArgb(0, 102, 204)
            };
            // 下划线 + 超链接
            lblWechat.SetBounds(90, 196, 80, 18);
            lblWechat.LinkArea = new LinkArea(0, lblWechat.Text.Length);
            lblWechat.LinkClicked += delegate
            {
                try { Process.Start(WechatUrl); } catch { }
            };

            Label lblCopyright = new Label
            {
                Text = "© 2026 easySTP · 免费工具，欢迎转发分享",
                Location = new Point(20, 232),
                AutoSize = true,
                ForeColor = Color.DimGray
            };

            Button btnOk = new Button
            {
                Text = "确定",
                DialogResult = DialogResult.OK,
                Location = new Point(330, 258),
                Width = 74,
                Height = 28
            };

            this.Controls.AddRange(new Control[]
            {
                pic, lblName, lblVer, lblDesc, sep,
                lblMailTitle, lblMail, lblWechatTitle, lblWechat,
                lblCopyright, btnOk
            });

            this.AcceptButton = btnOk;
        }
    }
}
