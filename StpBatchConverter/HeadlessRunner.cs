using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace StpBatchConverter
{
    /// <summary>
    /// 拖文件到 EXE/快捷方式图标时的全后台转换宿主：
    /// 不显示主窗口（仅一个屏幕外的隐形消息泵窗体），转换结束后弹一个结果框。
    /// C# 5 兼容。
    /// </summary>
    internal class HeadlessConversionContext : ApplicationContext
    {
        private readonly string[] _args;
        private readonly Form _pump;
        private readonly Dictionary<string, bool> _status = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private bool _done;

        public HeadlessConversionContext(string[] args)
        {
            _args = args;

            _pump = new Form
            {
                ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.FixedToolWindow,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000),
                Size = new Size(1, 1),
                Text = "easySTP"
            };
            _pump.Shown += delegate { RunAsync(); };
            _pump.Show();
        }

        private async void RunAsync()
        {
            try
            {
                ConfigModel cfg = ConfigModel.Load();

                if (!IsConfigValid(cfg))
                {
                    MessageBox.Show(_pump,
                        "CATIA 环境未配置或配置无效。\n请先双击打开 easySTP 主界面，在“设置 → CATIA 设置”中完成配置。",
                        "easySTP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    ExitThread();
                    return;
                }

                List<string> files = CollectStpFiles(_args);
                if (files.Count == 0)
                {
                    MessageBox.Show(_pump, "拖入的内容中未发现 .stp / .step 文件。",
                        "easySTP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    ExitThread();
                    return;
                }

                HeadlessConversionService service = new HeadlessConversionService(cfg);
                // 拖图标模式：单件默认不生成 3DXML，装配体默认生成
                service.PerType3dxml = true;
                service.FileStatus += delegate(string path, string status)
                {
                    lock (_status)
                    {
                        _status[path] = status.IndexOf("成功") >= 0;
                    }
                };

                await service.RunBatchAsync(files);

                // 打开输出所在文件夹
                HeadlessConversionService.OpenOutputFolder(files);

                int ok = 0, fail = 0;
                List<string> okNames = new List<string>();
                List<string> failNames = new List<string>();
                lock (_status)
                {
                    foreach (KeyValuePair<string, bool> kv in _status)
                    {
                        if (kv.Value) { ok++; okNames.Add(Path.GetFileName(kv.Key)); }
                        else { fail++; failNames.Add(Path.GetFileName(kv.Key)); }
                    }
                }
                // 未上报状态的文件按失败计
                int unreported = files.Count - ok - fail;
                fail += unreported;

                StringBuilder sb = new StringBuilder();
                sb.Append(fail == 0
                    ? string.Format("转换：全部 {0} 个文件。", ok)
                    : string.Format("转换完成：成功 {0} 个，失败 {1} 个。", ok, fail));
                if (okNames.Count > 0)
                {
                    sb.AppendLine().AppendLine().Append("成功：");
                    AppendNames(sb, okNames);
                }
                if (failNames.Count > 0)
                {
                    sb.AppendLine().AppendLine().Append("失败：");
                    AppendNames(sb, failNames);
                }
                if (unreported > 0)
                    sb.AppendLine().Append(string.Format("（另有 {0} 个未上报状态，按失败计）", unreported));

                MessageBox.Show(_pump, sb.ToString(), "easySTP", MessageBoxButtons.OK,
                    fail == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show(_pump, "转换异常：" + ex.Message, "easySTP",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!_done)
                {
                    _done = true;
                    ExitThread();
                }
            }
        }

        /// <summary>结果框文件清单：最多列 10 个，超出折叠为 +N</summary>
        private static void AppendNames(StringBuilder sb, List<string> names)
        {
            int show = Math.Min(names.Count, 10);
            for (int i = 0; i < show; i++)
                sb.AppendLine().Append("  ").Append(names[i]);
            if (names.Count > show)
                sb.AppendLine().Append(string.Format("  … 另有 {0} 个", names.Count - show));
        }

        private static bool IsConfigValid(ConfigModel cfg)
        {
            if (string.IsNullOrWhiteSpace(cfg.CatStartExe) || !File.Exists(cfg.CatStartExe)) return false;
            if (string.IsNullOrWhiteSpace(cfg.CatEnvName)) return false;
            if (!string.IsNullOrWhiteSpace(cfg.CatEnvDir))
            {
                string envFile = Path.Combine(cfg.CatEnvDir, cfg.CatEnvName + ".txt");
                if (!File.Exists(envFile)) return false;
            }
            return true;
        }

        /// <summary>递归收集 .stp/.step（与主界面规则一致）</summary>
        private static List<string> CollectStpFiles(IEnumerable<string> items)
        {
            List<string> result = new List<string>();
            foreach (string item in items)
            {
                if (Directory.Exists(item))
                {
                    try
                    {
                        foreach (string f in Directory.EnumerateFiles(item, "*", SearchOption.AllDirectories))
                        {
                            string ext = Path.GetExtension(f);
                            if (ext != null && (ext.Equals(".stp", StringComparison.OrdinalIgnoreCase)
                                                || ext.Equals(".step", StringComparison.OrdinalIgnoreCase)))
                                result.Add(f);
                        }
                    }
                    catch { }
                }
                else if (File.Exists(item))
                {
                    string ext = Path.GetExtension(item);
                    if (ext != null && (ext.Equals(".stp", StringComparison.OrdinalIgnoreCase)
                                        || ext.Equals(".step", StringComparison.OrdinalIgnoreCase)))
                        result.Add(item);
                }
            }
            List<string> distinct = new List<string>();
            foreach (string f in result)
            {
                bool dup = false;
                foreach (string d in distinct)
                    if (string.Equals(d, f, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                if (!dup) distinct.Add(f);
            }
            return distinct;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _pump != null)
            {
                _pump.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
