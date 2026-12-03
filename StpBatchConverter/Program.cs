using System;
using System.Windows.Forms;

namespace StpBatchConverter
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // args 非空 = 文件被拖到 EXE/快捷方式图标上：全后台转换，完成弹结果框
            if (args != null && args.Length > 0)
                Application.Run(new HeadlessConversionContext(args));
            else
                Application.Run(new MainForm());
        }
    }
}
