using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace StpBatchConverter
{
    /// <summary>
    /// 无界面后台转换引擎（统一 CATDMUUtility 驱动，绿色单 EXE，无模板依赖）。
    ///
    /// 实测确认：CATDMUUtility 直读 .stp 生成的 .CATPart/.CATProduct 与 .3dxml
    /// 完全满足工程精度要求，故移除全部 CATUTIL / template_step.xml 逻辑。
    ///
    /// 每个 STP 文件先毫秒级预判类型（IsAssemblyStepFile），再分流输出：
    ///   单件   -> 原生直接输出 STP 同目录 {dir}\{baseName}.CATPart
    ///   装配体 -> 同名子文件夹 {dir}\{baseName}\{baseName}.CATProduct
    ///             （-product 失败自动回退 -part 到子文件夹）
    ///   3DXML  -> 始终 STP 同目录 {dir}\{baseName}.3dxml
    ///   CATSTART.exe -run "CATDMUUtility -f \"<in.stp>\" -part|-product \"<原生路径>\"
    ///                -3dxml \"<out.3dxml>\"" -env NAME -direnv "DIR" -nowindow
    ///
    /// 单/多文件统一入口 RunBatchAsync：SemaphoreSlim(maxConcurrency) 并行逐文件执行，
    /// 每个子进程独立 TEMP/TMP 隔离目录 + 错峰启动（间隔 >= 1.5s）。
    ///
    /// 命令行拼接规范：-run 值必须整体外层引号 + 内部路径引号用 \" 字面转义。
    /// C# 5 兼容（远程机 csc.exe v4.0.30319）。
    /// </summary>
    public class HeadlessConversionService
    {
        private readonly ConfigModel _cfg;

        /// <summary>
        /// 按类型决定 3DXML（拖图标后台模式用）：
        /// true = 单件不生成 3dxml、装配体生成；false = 跟随 _cfg.Gen3dxml。
        /// </summary>
        public bool PerType3dxml;

        public HeadlessConversionService(ConfigModel cfg)
        {
            if (cfg == null) throw new ArgumentNullException("cfg");
            _cfg = cfg;
        }

        // -------------------------------------------------------------
        // 并发隔离机制
        // -------------------------------------------------------------
        // 错峰启动锁：保证相邻两个 CATSTART 进程启动间隔 >= 1500ms，
        // 避免同一毫秒抢占许可证与初始化资源。
        private readonly SemaphoreSlim _startGate = new SemaphoreSlim(1, 1);
        private DateTime _lastStartUtc = DateTime.MinValue;
        private const int StartIntervalMs = 1500;

        // -------------------------------------------------------------
        // 事件
        // -------------------------------------------------------------
        public event Action<string> Log;
        public event Action<int, int> Progress;
        public event Action<string, string> FileStatus;
        public event Action Completed;

        private void EmitFileStatus(string path, string status)
        {
            var h = FileStatus;
            if (h != null) h(path, status);
        }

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

        private void EmitEnvHeader(string mode)
        {
            EmitLog(mode);
            EmitLog(string.Format("  CATSTART = {0}", _cfg.CatStartExe));
            EmitLog(string.Format("  CATEnv   = {0}", _cfg.CatEnvName));
            if (!string.IsNullOrWhiteSpace(_cfg.CatEnvDir))
                EmitLog(string.Format("  CATEnvDir= {0}", _cfg.CatEnvDir));
            EmitLog(string.Format("  Gen3dxml={0}", _cfg.Gen3dxml));
        }

        // =============================================================
        // 统一入口：单/多文件并发转换
        // =============================================================
        public async Task RunBatchAsync(List<string> stpFiles)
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

            EmitEnvHeader(string.Format(
                "===== 批量转换，共 {0} 个文件（并发 {1}，逐件一步直转） =====",
                stpFiles.Count, maxConcurrency));

            BatchCounters c = new BatchCounters();
            c.Total = stpFiles.Count;
            EmitProgress(0, c.Total);

            using (SemaphoreSlim sem = new SemaphoreSlim(maxConcurrency))
            {
                List<Task> tasks = new List<Task>();
                foreach (string stp in stpFiles)
                {
                    string file = stp;
                    tasks.Add(ProcessOneAsync(file, sem, c));
                }
                await Task.WhenAll(tasks.ToArray());
            }

            EmitLog(string.Format("===== 转换结束：原生 {0}/{1}，3DXML {2}，失败 {3} =====",
                c.NativeOk, c.Total, c.XmlOk, c.Failed));
            EmitCompleted();
        }

        /// <summary>并发调度单元：独立 TEMP 工作目录 + 一步转换 + 原子计数 + 行状态联动</summary>
        private async Task ProcessOneAsync(string stp, SemaphoreSlim sem, BatchCounters c)
        {
            await sem.WaitAsync();
            string workerTemp = null;
            try
            {
                EmitFileStatus(stp, "转换中...");

                // 进程级 TEMP/TMP 隔离：独立工作目录（Guid 命名防重名，
                // 继承 %TEMP% 无空格/中文特性），任务结束整体删除
                try
                {
                    workerTemp = Path.Combine(Path.GetTempPath(),
                        "stp_" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(workerTemp);
                }
                catch
                {
                    workerTemp = null; // 创建失败则回退为继承系统 TEMP
                }

                OneResult r = await ConvertOneAsync(stp, workerTemp);

                if (r.NativeOk) Interlocked.Increment(ref c.NativeOk);
                else Interlocked.Increment(ref c.Failed);
                if (r.XmlOk) Interlocked.Increment(ref c.XmlOk);

                bool fullOk = r.NativeOk && (!r.XmlExpected || r.XmlOk);
                EmitFileStatus(stp, fullOk ? "✓ 成功" : "✗ 失败");
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref c.Failed);
                EmitLog(string.Format("[{0}] 异常：{1}", Path.GetFileName(stp), ex.Message));
                EmitFileStatus(stp, "✗ 失败");
            }
            finally
            {
                if (workerTemp != null)
                {
                    try { Directory.Delete(workerTemp, true); } catch { }
                }
                int done = Interlocked.Increment(ref c.Completed);
                EmitProgress(done, c.Total);
                sem.Release();
            }
        }

        // -------------------------------------------------------------
        // 单文件一步转换（核心）：毫秒级预判类型后分流输出路径
        //   单件   -> 原生直接输出 STP 同目录 {dir}\{baseName}.CATPart
        //   装配体 -> 建同名子文件夹 {dir}\{baseName}\{baseName}.CATProduct
        //             （-product 失败自动回退 -part 到子文件夹内）
        //   3DXML  -> 始终 STP 同目录 {dir}\{baseName}.3dxml
        // -------------------------------------------------------------
        private async Task<OneResult> ConvertOneAsync(string stpFile, string workerTemp)
        {
            OneResult r = new OneResult();
            string targetDir = Path.GetDirectoryName(stpFile) ?? "";
            string baseName = Path.GetFileNameWithoutExtension(stpFile);
            string xmlOut = Path.Combine(targetDir, baseName + ".3dxml");

            bool isAssembly = IsAssemblyStepFile(stpFile);
            // 3DXML 开关：主界面模式跟随勾选；拖图标后台模式按类型（单件不生成，装配体生成）
            bool gen3dxml = PerType3dxml ? isAssembly : _cfg.Gen3dxml;
            r.XmlExpected = gen3dxml;
            EmitLog(string.Format("▶ 开始：{0}  [{1}]  3DXML:{2}",
                Path.GetFileName(stpFile), isAssembly ? "装配体" : "单件",
                gen3dxml ? "生成" : "跳过"));

            string nativeDir;
            if (isAssembly)
            {
                nativeDir = Path.Combine(targetDir, baseName);
                try
                {
                    Directory.CreateDirectory(nativeDir);
                }
                catch (Exception ex)
                {
                    EmitLog(string.Format("  ✗ 无法创建装配体子文件夹 {0}：{1}", nativeDir, ex.Message));
                    return r;
                }
            }
            else
            {
                nativeDir = targetDir;
            }

            // 同名产物备份/清理：原生在输出目录；仅在需要生成时清理 3dxml
            CleanExistingArtifacts(nativeDir, baseName, new string[] { ".CATPart", ".CATProduct" });
            if (gen3dxml)
                CleanExistingArtifacts(targetDir, baseName, new string[] { ".3dxml" });

            string catPart = Path.Combine(nativeDir, baseName + ".CATPart");
            string catProd = Path.Combine(nativeDir, baseName + ".CATProduct");

            int exitCode;
            if (isAssembly)
            {
                // 装配体优先 -product；退出码非 0 或无产物则回退 -part（同子文件夹）
                exitCode = await RunCatStartAsync(
                    BuildDmuCmd(stpFile, catProd, true, xmlOut, gen3dxml), "CATDMUUtility(-product)", workerTemp);

                bool prodOk = exitCode == 0
                              && File.Exists(catProd) && new FileInfo(catProd).Length > 0;
                if (!prodOk)
                {
                    EmitLog(string.Format("  -product 未成功（退出码 {0}），回退 -part 输出到子文件夹...", exitCode));
                    exitCode = await RunCatStartAsync(
                        BuildDmuCmd(stpFile, catPart, false, xmlOut, gen3dxml), "CATDMUUtility(-part 回退)", workerTemp);
                }
            }
            else
            {
                exitCode = await RunCatStartAsync(
                    BuildDmuCmd(stpFile, catPart, false, xmlOut, gen3dxml), "CATDMUUtility(单件直转)", workerTemp);
            }

            string native = null;
            if (File.Exists(catProd) && new FileInfo(catProd).Length > 0) native = catProd;
            else if (File.Exists(catPart) && new FileInfo(catPart).Length > 0) native = catPart;

            if (native != null)
            {
                r.NativeOk = true;
                EmitLog(string.Format("  ✓ 原生：{0}",
                    string.Equals(nativeDir, targetDir, StringComparison.OrdinalIgnoreCase)
                        ? Path.GetFileName(native)
                        : Path.Combine(baseName, Path.GetFileName(native))));
            }
            else
            {
                EmitLog(string.Format("  ✗ 未产出 CATPart/CATProduct（退出码 {0}）。", exitCode));
                return r;
            }

            if (gen3dxml)
            {
                if (File.Exists(xmlOut) && new FileInfo(xmlOut).Length > 0)
                {
                    r.XmlOk = true;
                    EmitLog(string.Format("  ✓ 3DXML：{0}", Path.GetFileName(xmlOut)));
                }
                else
                {
                    EmitLog("  ✗ 未产出 3dxml。");
                }
            }

            return r;
        }

        /// <summary>拼接 CATDMUUtility 内部命令（原生输出路径 + 可选 -3dxml）</summary>
        private static string BuildDmuCmd(string stpFile, string nativeOut, bool useProduct, string xmlOut, bool gen3dxml)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("CATDMUUtility -f \\\"").Append(Escape(stpFile)).Append("\\\" ");
            sb.Append(useProduct ? "-product \\\"" : "-part \\\"");
            sb.Append(Escape(nativeOut)).Append("\\\"");
            if (gen3dxml)
                sb.Append(" -3dxml \\\"").Append(Escape(xmlOut)).Append("\\\"");
            return sb.ToString();
        }

        /// <summary>
        /// 毫秒级预判 STP 类型（流式读取，命中即返回）：
        /// 存在 NEXT_ASSEMBLY_USAGE_OCCURRENCE，或 PRODUCT( 计数 > 1 => 装配体。
        /// </summary>
        public static bool IsAssemblyStepFile(string stpPath)
        {
            try
            {
                int productCount = 0;
                foreach (string line in File.ReadLines(stpPath))
                {
                    if (line.IndexOf("NEXT_ASSEMBLY_USAGE_OCCURRENCE",
                            StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;

                    int idx = 0;
                    while ((idx = line.IndexOf("PRODUCT(", idx, StringComparison.OrdinalIgnoreCase)) >= 0)
                    {
                        productCount++;
                        if (productCount > 1) return true;
                        idx += 8;
                    }
                }
                return false;
            }
            catch
            {
                return false; // 读取失败按单件处理
            }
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
        private void CleanExistingArtifacts(string targetDir, string baseName, string[] exts)
        {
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

        // -------------------------------------------------------------
        // 转换完成后打开输出所在文件夹
        // -------------------------------------------------------------
        /// <summary>
        /// 打开转换文件所在文件夹：单目录直接打开；
        /// 多目录打开公共上级目录（无公共目录时打开第一个），避免弹出大量资源管理器窗口。
        /// </summary>
        public static void OpenOutputFolder(List<string> files)
        {
            try
            {
                if (files == null || files.Count == 0) return;

                List<string> dirs = new List<string>();
                foreach (string f in files)
                {
                    string d = Path.GetDirectoryName(f) ?? "";
                    if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) continue;
                    bool dup = false;
                    foreach (string x in dirs)
                    {
                        if (string.Equals(x, d, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                    }
                    if (!dup) dirs.Add(d);
                }
                if (dirs.Count == 0) return;

                string target = dirs.Count == 1 ? dirs[0] : CommonAncestor(dirs);
                if (string.IsNullOrEmpty(target) || !Directory.Exists(target)) target = dirs[0];

                Process.Start("explorer.exe", "\"" + target + "\"");
            }
            catch { /* 打开失败不影响转换结果 */ }
        }

        private static string CommonAncestor(List<string> dirs)
        {
            // 同时兼容 "\" 与 "/" 两种分隔符（Path.* 返回值通常为 "\"，
            // 防御外部传入正斜杠格式路径）
            char[] seps = { '\\', '/' };
            string[] segs = dirs[0].Split(seps, StringSplitOptions.RemoveEmptyEntries);
            int common = segs.Length;
            for (int i = 1; i < dirs.Count; i++)
            {
                string[] other = dirs[i].Split(seps, StringSplitOptions.RemoveEmptyEntries);
                int j = 0;
                while (j < common && j < other.Length &&
                       string.Equals(segs[j], other[j], StringComparison.OrdinalIgnoreCase)) j++;
                common = j;
            }
            if (common < 1) return dirs[0];
            string[] kept = new string[common];
            Array.Copy(segs, kept, common);
            // 只剩盘符根（如 D:\）时回退第一个目录，避免打开盘符
            if (common == 1 && kept[0].EndsWith(":")) return dirs[0];
            // 首段为盘符（如 D:）时补回 "\" 分隔
            string root = kept[0].EndsWith(":") ? kept[0] + "\\" : string.Join("\\", kept);
            if (kept.Length > 1)
            {
                string[] rest = new string[kept.Length - 1];
                Array.Copy(kept, 1, rest, 0, rest.Length);
                root = root + string.Join("\\", rest);
            }
            return root;
        }

        private class OneResult
        {
            public bool NativeOk;
            public bool XmlOk;
            public bool XmlExpected;
        }

        private class BatchCounters
        {
            public int Completed;
            public int Total;
            public int NativeOk;
            public int XmlOk;
            public int Failed;
        }
    }
}
