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
    /// 每个 STP 文件一条无界面命令：
    ///   CATSTART.exe -run "CATDMUUtility -f \"<in.stp>\" -part \"<out.CATPart>\"
    ///                -3dxml \"<out.3dxml>\"" -env NAME -direnv "DIR" -nowindow
    ///
    /// Tab1 极速单件 = 执行一次；
    /// Tab2 批量 = SemaphoreSlim(maxConcurrency) 并行逐文件执行，
    ///   每个子进程独立 TEMP/TMP 隔离目录 + 错峰启动（间隔 >= 1.5s）。
    ///
    /// 命令行拼接规范：-run 值必须整体外层引号 + 内部路径引号用 \" 字面转义。
    /// C# 5 兼容（远程机 csc.exe v4.0.30319）。
    /// </summary>
    public class HeadlessConversionService
    {
        private readonly ConfigModel _cfg;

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
        // Tab1 入口：极速单件转换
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

            EmitEnvHeader("===== 极速单件转换 =====");
            EmitLog(string.Format("  输入文件：{0}", stpFile));
            EmitProgress(0, 1);

            OneResult r = await ConvertOneAsync(stpFile, null);

            EmitProgress(1, 1);
            EmitLog(string.Format("===== 结束：原生 {0}，3DXML {1} =====",
                r.NativeOk ? "1/1" : "0/1",
                _cfg.Gen3dxml ? (r.XmlOk ? "1/1" : "0/1") : "跳过"));
            EmitCompleted();
        }

        // =============================================================
        // Tab2 入口：批量转换（真多线程并发，统一 CATDMUUtility）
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

            EmitLog(string.Format("===== 转换结束：原生 {0}/{1}，3DXML {2}/{1}，失败 {3} =====",
                c.NativeOk, c.Total, _cfg.Gen3dxml ? c.XmlOk : 0, c.Failed));
            EmitCompleted();
        }

        /// <summary>并发调度单元：独立 TEMP 工作目录 + 一步转换 + 原子计数</summary>
        private async Task ProcessOneAsync(string stp, SemaphoreSlim sem, BatchCounters c)
        {
            await sem.WaitAsync();
            string workerTemp = null;
            try
            {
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
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref c.Failed);
                EmitLog(string.Format("[{0}] 异常：{1}", Path.GetFileName(stp), ex.Message));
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
        // 单文件一步转换（两页共用核心）
        // -------------------------------------------------------------
        private async Task<OneResult> ConvertOneAsync(string stpFile, string workerTemp)
        {
            OneResult r = new OneResult();
            string targetDir = Path.GetDirectoryName(stpFile) ?? "";
            string baseName = Path.GetFileNameWithoutExtension(stpFile);

            EmitLog(string.Format("▶ 开始：{0}", Path.GetFileName(stpFile)));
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

            int exitCode = await RunCatStartAsync(innerCmd, "CATDMUUtility(一步直转)", workerTemp);

            string native = null;
            if (File.Exists(catProd) && new FileInfo(catProd).Length > 0) native = catProd;
            else if (File.Exists(catPart) && new FileInfo(catPart).Length > 0) native = catPart;

            if (native != null)
            {
                r.NativeOk = true;
                EmitLog(string.Format("  ✓ 原生：{0}", Path.GetFileName(native)));
            }
            else
            {
                EmitLog(string.Format("  ✗ 未产出 CATPart/CATProduct（退出码 {0}）。", exitCode));
                return r;
            }

            if (_cfg.Gen3dxml)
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

        private class OneResult
        {
            public bool NativeOk;
            public bool XmlOk;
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
