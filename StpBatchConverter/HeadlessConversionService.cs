using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace StpBatchConverter
{
    /// <summary>
    /// 无界面后台转换引擎（双入口，对应主界面两个 Tab 页）。
    ///
    /// Tab1 极速单件：RunSingleFastAsync
    ///   一步命令：CATDMUUtility -f "xx.stp" -part "xx.CATPart" -3dxml "xx.3dxml"
    ///
    /// Tab2 标准批量/总成：RunBatchCatUtilAsync
    ///   逐文件循环调度（Parameters.dtd 只允许单 <file> 节点，CATIA 界面同样
    ///   是多文件拆多份单文件 XML 队列执行）：每个文件生成一份 Guid 命名的
    ///   临时 XML（%TEMP%，纯文本模板替换）→ 一次 CATUTIL -Name Batch-DXF-IGES-STEP
    ///   → 立即 CATDMUUtility 出 .3dxml → 删临时 XML → 进度 +1；
    ///   SemaphoreSlim 限制并发进程数（1-4，默认 2），Task.WhenAll 收尾。
    ///
    /// 命令行拼接规范（与 B30_CAA.lnk 实测可用格式一致）：
    ///   CATSTART.exe -run "INNER \"path\"" -env NAME -direnv "DIR" -nowindow
    ///   -run 值必须整体外层引号 + 内部路径引号用 \" 字面转义。
    ///
    /// C# 5 兼容（远程机 csc.exe v4.0.30319）。
    /// </summary>
    public class HeadlessConversionService
    {
        /// <summary>CATUTIL 注册批处理名回退值（配置为空时用）</summary>
        private const string DefaultBatchName = "Batch-DXF-IGES-STEP";

        // ---------- 并发隔离机制 ----------
        // 错峰启动锁：保证相邻两个 CATSTART 进程启动间隔 >= 1500ms，
        // 避免同一毫秒抢占许可证与初始化资源。
        private readonly SemaphoreSlim _startGate = new SemaphoreSlim(1, 1);
        private DateTime _lastStartUtc = DateTime.MinValue;
        private const int StartIntervalMs = 1500;

        // 3DXML 串行闸：CATDMUUtility 依赖共享全局缓存，并发时互相争锁静默失败，
        // 强制顺序执行（单件仅 1-2 秒，串行不影响整体吞吐）。
        private readonly SemaphoreSlim _xmlGate = new SemaphoreSlim(1, 1);

        private readonly ConfigModel _cfg;

        public HeadlessConversionService(ConfigModel cfg)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");
            _cfg = cfg;
        }

        // -------------------------------------------------------------
        // 事件
        // -------------------------------------------------------------
        public event Action<string> Log;
        public event Action<int, int> Progress;
        public event Action Completed;

        private void EmitLog(string msg)
        {
            var h = Log;
            if (h != null) h(string.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, msg));
        }

        private void EmitProgress(int cur, int total)
        {
            var p = Progress;
            if (p != null) p(cur, total);
        }

        private void EmitCompleted()
        {
            var c = Completed;
            if (c != null) c();
        }

        private bool ValidateConfig()
        {
            if (string.IsNullOrWhiteSpace(_cfg.CatStartExe) || !File.Exists(_cfg.CatStartExe))
            {
                EmitLog(string.Format("CATSTART.exe 路径无效：{0}", _cfg.CatStartExe));
                return false;
            }
            if (string.IsNullOrWhiteSpace(_cfg.CatEnvName))
            {
                EmitLog("CATEnv 环境名未配置。");
                return false;
            }
            return true;
        }

        // =============================================================
        // Tab1 入口：极速单件转换（一步 CATDMUUtility）
        // =============================================================
        public async Task RunSingleFastAsync(string stpFile)
        {
            if (string.IsNullOrWhiteSpace(stpFile) || !File.Exists(stpFile))
            {
                EmitLog(string.Format("文件不存在：{0}", stpFile));
                EmitCompleted();
                return;
            }
            if (!ValidateConfig()) { EmitCompleted(); return; }

            string targetDir = Path.GetDirectoryName(stpFile) ?? "";
            string baseName = Path.GetFileNameWithoutExtension(stpFile);

            EmitLog("===== 极速单件转换 =====");
            EmitLog(string.Format("  CATSTART = {0}", _cfg.CatStartExe));
            EmitLog(string.Format("  CATEnv   = {0}", _cfg.CatEnvName));
            EmitLog(string.Format("  输入文件：{0}", stpFile));

            CleanExistingArtifacts(targetDir, baseName);

            string catPart = Path.Combine(targetDir, baseName + ".CATPart");
            string catProd = Path.Combine(targetDir, baseName + ".CATProduct");
            string xmlOut = Path.Combine(targetDir, baseName + ".3dxml");

            string innerCmd;
            if (_cfg.Gen3dxml)
            {
                innerCmd = string.Format(
                    "CATDMUUtility -f \\\"{0}\\\" -part \\\"{1}\\\" -3dxml \\\"{2}\\\"",
                    Escape(stpFile), Escape(catPart), Escape(xmlOut));
            }
            else
            {
                innerCmd = string.Format(
                    "CATDMUUtility -f \\\"{0}\\\" -part \\\"{1}\\\"",
                    Escape(stpFile), Escape(catPart));
            }

            int exitCode = await RunCatStartAsync(innerCmd, "CATDMUUtility(一步直转)", null);

            bool nativeOk =
                (File.Exists(catProd) && new FileInfo(catProd).Length > 0) ||
                (File.Exists(catPart) && new FileInfo(catPart).Length > 0);
            bool xmlOk = File.Exists(xmlOut) && new FileInfo(xmlOut).Length > 0;

            if (nativeOk)
            {
                string native = File.Exists(catProd) && new FileInfo(catProd).Length > 0 ? catProd : catPart;
                EmitLog(string.Format("  ✓ 原生文件：{0}", Path.GetFileName(native)));
            }
            else
            {
                EmitLog(string.Format("  ✗ 未产出 CATPart/CATProduct（退出码 {0}）。", exitCode));
            }
            if (_cfg.Gen3dxml)
            {
                if (xmlOk) EmitLog(string.Format("  ✓ 3DXML：{0}", Path.GetFileName(xmlOut)));
                else EmitLog("  ✗ 未产出 3dxml。");
            }

            EmitProgress(1, 1);
            EmitLog(string.Format("===== 结束：原生 {0}，3DXML {1} =====",
                nativeOk ? "1/1" : "0/1",
                _cfg.Gen3dxml ? (xmlOk ? "1/1" : "0/1") : "跳过"));
            EmitCompleted();
        }

        // =============================================================
        // Tab2 入口：标准批量 / 总成转换（单文件循环调度 + 并发限制）
        // =============================================================
        /// <summary>
        /// Parameters.dtd 规定 BatchDataExchange 的 <inputParameters> 下只允许
        /// 唯一一个 <file id="FileToProcess"> 节点，多 <file> 会 DTD 校验失败（208）。
        /// 因此批量 = 对每个文件单独生成一份临时 XML、单独执行一次
        /// CATUTIL -Name Batch-DXF-IGES-STEP，再立即 CATDMUUtility 出 3dxml。
        /// 并发用 SemaphoreSlim 限制同时运行的 CATIA 进程数（1-4，默认 2）。
        /// </summary>
        public async Task RunBatchCatUtilAsync(List<string> stpFiles)
        {
            if (stpFiles == null || stpFiles.Count == 0)
            {
                EmitLog("未检测到 .stp/.step 文件，终止。");
                EmitCompleted();
                return;
            }
            if (!ValidateConfig()) { EmitCompleted(); return; }

            int maxConcurrency = _cfg.MaxConcurrency;
            if (maxConcurrency < 1) maxConcurrency = 1;
            if (maxConcurrency > 4) maxConcurrency = 4;

            BatchCounters c = new BatchCounters();
            c.Total = stpFiles.Count * (_cfg.Gen3dxml ? 2 : 1);
            c.Gen3dxml = _cfg.Gen3dxml;
            c.BatchName = string.IsNullOrWhiteSpace(_cfg.BatchName)
                ? DefaultBatchName : _cfg.BatchName.Trim();

            EmitLog(string.Format("===== 标准批量转换，共 {0} 个文件（并发 {1}，逐文件单 XML 队列） =====",
                stpFiles.Count, maxConcurrency));
            EmitLog(string.Format("  CATSTART = {0}", _cfg.CatStartExe));
            EmitLog(string.Format("  CATEnv   = {0}", _cfg.CatEnvName));
            if (!string.IsNullOrWhiteSpace(_cfg.CatEnvDir))
                EmitLog(string.Format("  CATEnvDir= {0}", _cfg.CatEnvDir));
            EmitLog(string.Format("  Gen3dxml={0}", _cfg.Gen3dxml));
            EmitProgress(0, c.Total);

            using (SemaphoreSlim sem = new SemaphoreSlim(maxConcurrency))
            {
                List<Task> tasks = new List<Task>();
                foreach (string stp in stpFiles)
                {
                    string file = stp;
                    tasks.Add(ProcessOneForBatchAsync(file, sem, c));
                }
                await Task.WhenAll(tasks.ToArray());
            }

            EmitLog(string.Format("===== 转换结束：原生 {0}/{1}，3DXML {2}/{1}，失败 {3} =====",
                c.NativeOk, stpFiles.Count, c.Gen3dxml ? c.XmlOk : 0, c.Failed));
            EmitCompleted();
        }

        /// <summary>批量模式单文件闭环：备份清理 -> CATUTIL 单 XML -> CATDMUUtility 3dxml -> 删临时 XML -> 进度</summary>
        private async Task ProcessOneForBatchAsync(string stp, SemaphoreSlim sem, BatchCounters c)
        {
            await sem.WaitAsync();
            string workerTemp = null;
            try
            {
                string dir = Path.GetDirectoryName(stp) ?? "";
                string baseName = Path.GetFileNameWithoutExtension(stp);

                EmitLog(string.Format("▶ 开始：{0}", Path.GetFileName(stp)));
                CleanExistingArtifacts(dir, baseName);

                // 并发隔离：每个任务独立 TEMP/TMP 工作目录（Guid 命名防重名，
                // 目录路径继承 %TEMP% 无空格/中文特性），临时 XML 放其中。
                workerTemp = Path.Combine(Path.GetTempPath(),
                    "stp_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(workerTemp);
                string paramXml = Path.Combine(workerTemp, "_stpconv.xml");

                bool nativeOk = false;
                string native = null;
                try
                {
                    WriteBatchParamXml(stp, dir, paramXml);

                    string innerCmd = string.Format(
                        "CATUTIL -Name {0} \\\"{1}\\\"",
                        c.BatchName, Escape(paramXml));
                    int exitCode = await RunCatStartAsync(innerCmd, "CATUTIL " + c.BatchName, workerTemp);

                    native = FindNative(dir, baseName);
                    if (native != null)
                    {
                        nativeOk = true;
                        Interlocked.Increment(ref c.NativeOk);
                        EmitLog(string.Format("  ✓ 原生：{0}", Path.GetFileName(native)));
                    }
                    else
                    {
                        EmitLog(string.Format("  ✗ {0}：CATUTIL 未产出原生文件（退出码 {1}）。", baseName, exitCode));
                    }
                }
                catch (Exception ex)
                {
                    EmitLog(string.Format("  ✗ {0}：阶段一异常 {1}", baseName, ex.Message));
                }

                Interlocked.Increment(ref c.Completed);
                EmitProgress(c.Completed, c.Total);

                if (c.Gen3dxml)
                {
                    if (nativeOk)
                    {
                        // CATDMUUtility 串行化：全局缓存锁并发互斥导致静默失败
                        await _xmlGate.WaitAsync();
                        string xml;
                        try
                        {
                            xml = await Stage2_NativeTo3dxmlAsync(native, dir, baseName, workerTemp);
                        }
                        finally
                        {
                            _xmlGate.Release();
                        }

                        if (xml != null)
                        {
                            Interlocked.Increment(ref c.XmlOk);
                            EmitLog(string.Format("  ✓ 3DXML：{0}", Path.GetFileName(xml)));
                        }
                        else
                        {
                            EmitLog("  ✗ 3DXML 生成失败。");
                        }
                    }
                    Interlocked.Increment(ref c.Completed);
                    EmitProgress(c.Completed, c.Total);
                }

                if (!nativeOk) Interlocked.Increment(ref c.Failed);
            }
            finally
            {
                // 清理本任务的独立临时工作目录（含内部残留文件）
                if (workerTemp != null)
                {
                    try { Directory.Delete(workerTemp, true); } catch { }
                }
                sem.Release();
            }
        }

        private class BatchCounters
        {
            public int Completed;
            public int Total;
            public int NativeOk;
            public int XmlOk;
            public int Failed;
            public bool Gen3dxml;
            public string BatchName;
        }

        private static string FindNative(string dir, string baseName)
        {
            string prod = Path.Combine(dir, baseName + ".CATProduct");
            if (File.Exists(prod) && new FileInfo(prod).Length > 0) return prod;
            string part = Path.Combine(dir, baseName + ".CATPart");
            if (File.Exists(part) && new FileInfo(part).Length > 0) return part;
            return null;
        }

        // -------------------------------------------------------------
        // 阶段二：原生 -> 3DXML
        // -------------------------------------------------------------
        private async Task<string> Stage2_NativeTo3dxmlAsync(string nativePath, string targetDir, string baseName, string workerTemp)
        {
            string xmlOut = Path.Combine(targetDir, baseName + ".3dxml");

            string innerCmd = string.Format(
                "CATDMUUtility -f \\\"{0}\\\" -3dxml \\\"{1}\\\"",
                Escape(nativePath), Escape(xmlOut));

            int exitCode = await RunCatStartAsync(innerCmd, "CATDMUUtility(3dxml)", workerTemp);

            if (File.Exists(xmlOut) && new FileInfo(xmlOut).Length > 0)
                return xmlOut;

            EmitLog(string.Format("  CATDMUUtility 退出码 {0}，未找到 3dxml。", exitCode));
            return null;
        }

        // -------------------------------------------------------------
        // 批量 XML 生成（纯文本模板处理，保证 DTD 校验通过）
        // -------------------------------------------------------------
        /// <summary>
        /// 由官方模板生成单文件 CATUTIL 参数 XML（纯文本处理，无 BOM）。
        ///
        /// Parameters.dtd 规定 <inputParameters> 下只能有唯一一个
        /// <file id="FileToProcess" .../> 节点（多 <file> 会校验失败返回 208），
        /// 因此：
        ///   1. 绝不增删 <file> 节点、不修改 id，仅替换 filePath 属性值；
        ///   2. <folder id="OutputFolder"> 仅替换 folderPath，destination 保持 ""；
        ///   3. DOCTYPE 行原样保留（不能出现 []，禁用 XmlDocument/XDocument 保存）；
        ///   4. <simple_arg>、<PCList>、batch_name 等其余内容一律不动。
        /// </summary>
        private void WriteBatchParamXml(string stpFile, string outDir, string outPath)
        {
            string template = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "template_step.xml");
            string text;

            if (File.Exists(template))
            {
                text = File.ReadAllText(template, Encoding.UTF8);
            }
            else
            {
                // 内置默认结构（无 PCList，可能受许可检查影响，建议提供模板）
                text =
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                    "<!DOCTYPE root SYSTEM \"Parameters.dtd\">\n" +
                    "<root batch_name=\"BatchDataExchange\" user=\"\" password=\"\" env=\"\" version=\"\" licfile=\"\">\n" +
                    "<inputParameters>\n" +
                    "<file id=\"FileToProcess\" destination=\"\" filePath=\"\" type=\"bin\" upLoadable=\"RightNow\" automatic=\"1\"/>\n" +
                    "</inputParameters>\n" +
                    "<outputParameters>\n" +
                    "<folder id=\"OutputFolder\" destination=\"\" folderPath=\"\" type=\"bin\" upLoadable=\"RightNow\" extension=\"*\" automatic=\"1\"/>\n" +
                    "<simple_arg id=\"OutputExtension1\" value=\"CATPart/CATProduct\"/>\n" +
                    "</outputParameters>\n" +
                    "</root>";
                EmitLog("  ⚠ 未找到 template_step.xml，使用内置默认 XML（无 PCList 许可清单，可能被 CATUTIL 拒绝）。");
            }

            // ---------- 1) <file>：只替换第一个节点的 filePath，id 等其余属性不动 ----------
            bool fileReplaced = false;
            text = Regex.Replace(text, "<file\\b[^>]*/>", delegate(Match m)
            {
                if (fileReplaced) return m.Value;
                fileReplaced = true;
                return SetAttr(m.Value, "filePath", XmlAttr(stpFile));
            });
            if (!fileReplaced)
                EmitLog("  ⚠ 模板中未找到 <file> 节点，输入文件不会被写入！请核对模板格式。");

            // ---------- 2) <folder id="OutputFolder">：只改 folderPath，destination 留空 ----------
            int folderReplaced = 0;
            text = Regex.Replace(text, "<folder\\b[^>]*/>", delegate(Match m)
            {
                string tag = m.Value;
                if (tag.IndexOf("id=\"OutputFolder\"", StringComparison.Ordinal) < 0) return tag;
                folderReplaced++;
                tag = Regex.Replace(tag, "\\bdestination=\"[^\"]*\"",
                    delegate(Match x) { return "destination=\"\""; });
                tag = Regex.Replace(tag, "\\bfolderPath=\"[^\"]*\"",
                    delegate(Match x) { return "folderPath=\"" + XmlAttr(outDir) + "\""; });
                return tag;
            });
            if (folderReplaced == 0)
                EmitLog("  ⚠ 模板中未找到 folder[@id=OutputFolder] 节点，输出目录不会被设置！请核对模板格式。");

            // ---------- 3) 无 BOM 保存，DOCTYPE 行原样 ----------
            File.WriteAllText(outPath, text, new UTF8Encoding(false));
        }

        /// <summary>在单行标签文本中替换（或追加）指定属性值。调用方保证值已 XML 转义。</summary>
        private static string SetAttr(string tag, string name, string value)
        {
            string replacement = name + "=\"" + value + "\"";
            string result = Regex.Replace(tag, "\\b" + name + "=\"[^\"]*\"",
                delegate(Match m) { return replacement; });
            if (result == tag && tag.IndexOf(name + "=", StringComparison.Ordinal) < 0)
            {
                // 模板标签缺少该属性时追加
                result = tag.TrimEnd('/', ' ');
                return result + " " + replacement + "/>";
            }
            return result;
        }

        /// <summary>XML 属性值转义</summary>
        private static string XmlAttr(string s)
        {
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace("\"", "&quot;");
        }

        // -------------------------------------------------------------
        // CATSTART 执行公共封装
        // -------------------------------------------------------------
        private async Task<int> RunCatStartAsync(string innerCmd, string label, string workerTemp)
        {
            await ThrottleStartAsync();

            string args = BuildCatStartArgs(innerCmd);
            string fullCmd = string.Format("\"{0}\" {1}", _cfg.CatStartExe, args);
            EmitLog(string.Format("  命令：{0}", fullCmd));
            EmitLog(string.Format("  启动 {0} ...", label));

            int exitCode;
            string stdout = "", stderr = "";
            using (Process p = StartCatStart(args, workerTemp))
            {
                exitCode = await WaitForExitAsync(p);
                try { stdout = p.StandardOutput.ReadToEnd(); } catch { }
                try { stderr = p.StandardError.ReadToEnd(); } catch { }
            }

            if (!string.IsNullOrWhiteSpace(stdout))
                foreach (string l in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    EmitLog(string.Format("    [STDOUT] {0}", l));
            if (!string.IsNullOrWhiteSpace(stderr))
                foreach (string l in stderr.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    EmitLog(string.Format("    [STDERR] {0}", l));

            return exitCode;
        }

        /// <summary>
        /// 拼接 CATSTART.exe 的 Arguments（与 B30_CAA.lnk 实测格式一致）：
        ///   -run "INNER" -env NAME -direnv "DIR" -nowindow
        /// 注意：ProcessStartInfo.Arguments 原样传给 CreateProcess，
        /// 不会自动加引号，-run 外层引号必须手动拼，内部路径引号已在
        /// innerCmd 中以 \" 字面转义。
        /// </summary>
        private string BuildCatStartArgs(string innerCmd)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("-run \"").Append(innerCmd).Append('"');
            sb.Append(" -env ").Append(_cfg.CatEnvName);
            if (!string.IsNullOrWhiteSpace(_cfg.CatEnvDir))
                sb.Append(" -direnv \"").Append(Escape(_cfg.CatEnvDir)).Append('"');
            sb.Append(" -nowindow");
            return sb.ToString();
        }

        /// <summary>错峰启动：全局锁内保证与上一个进程启动至少间隔 StartIntervalMs</summary>
        private async Task ThrottleStartAsync()
        {
            await _startGate.WaitAsync();
            try
            {
                double elapsedMs = (DateTime.UtcNow - _lastStartUtc).TotalMilliseconds;
                if (elapsedMs < StartIntervalMs)
                    await Task.Delay(StartIntervalMs - (int)elapsedMs);
                _lastStartUtc = DateTime.UtcNow;
            }
            finally
            {
                _startGate.Release();
            }
        }

        private Process StartCatStart(string args, string workerTemp)
        {
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = _cfg.CatStartExe,
                Arguments = args,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.Default,
                StandardErrorEncoding = Encoding.Default,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            // 进程级 TEMP/TMP 隔离：并发任务各自独立临时目录，
            // 避免多个 CATIA 后台进程争夺系统默认 TEMP 导致静默失败
            if (!string.IsNullOrWhiteSpace(workerTemp))
            {
                psi.EnvironmentVariables["TEMP"] = workerTemp;
                psi.EnvironmentVariables["TMP"] = workerTemp;
            }

            Process p = new Process();
            p.StartInfo = psi;
            p.EnableRaisingEvents = false;

            try { p.Start(); }
            catch (Exception ex)
            {
                EmitLog(string.Format("  启动 CATSTART 失败：{0}", ex.Message));
            }
            return p;
        }

        /// <summary>net48 没有 Process.WaitForExitAsync，用 Task.Run 包一层</summary>
        private static Task<int> WaitForExitAsync(Process p)
        {
            return Task.Run(() =>
            {
                p.WaitForExit();
                return p.ExitCode;
            });
        }

        // -------------------------------------------------------------
        // 防呆：清理/备份同名产物
        // -------------------------------------------------------------
        private void CleanExistingArtifacts(string targetDir, string baseName)
        {
            string[] exts = { ".CATPart", ".CATProduct", ".3dxml" };
            foreach (string ext in exts)
            {
                string path = Path.Combine(targetDir, baseName + ext);
                if (!File.Exists(path)) continue;

                if (_cfg.OverwriteExisting)
                {
                    TryDelete(path);
                    EmitLog(string.Format("  覆盖已有：{0}", Path.GetFileName(path)));
                }
                else
                {
                    string ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                    string bak = Path.Combine(targetDir, string.Format("{0}_bak_{1}{2}", baseName, ts, ext));
                    try
                    {
                        File.Move(path, bak);
                        EmitLog(string.Format("  已备份旧文件：{0} -> {1}",
                            Path.GetFileName(path), Path.GetFileName(bak)));
                    }
                    catch (Exception ex)
                    {
                        EmitLog(string.Format("  备份 {0} 失败（{1}），尝试删除后继续。",
                            Path.GetFileName(path), ex.Message));
                        TryDelete(path);
                    }
                }
            }
        }

        // -------------------------------------------------------------
        // 通用工具
        // -------------------------------------------------------------

        /// <summary>
        /// 路径内出现的双引号转成 \"（正常路径不会有，防御性处理）
        /// </summary>
        private static string Escape(string s)
        {
            return s.Replace("\"", "\\\"");
        }

        private static void TryDelete(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
