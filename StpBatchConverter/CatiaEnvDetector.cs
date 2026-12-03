using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace StpBatchConverter
{
    /// <summary>
    /// CATIA 安装环境自动探测。
    /// 不依赖任何 CATIA COM 组件，纯文件系统扫描。
    /// C# 5 兼容：无自动属性初始化、无表达式体成员、无 out var
    /// </summary>
    public class CatiaEnvDetector
    {
        // CATSTART.exe 相对路径模式： ...\win_b64\code\bin\CATSTART.exe
        private static readonly string[] DefaultRoots =
        {
            @"C:\Program Files\Dassault Systemes",
            @"C:\Program Files (x86)\Dassault Systemes",
            @"D:\Program Files\Dassault Systemes",
            @"D:\Dassault Systemes"
        };

        private static readonly string[] DefaultEnvDirs =
        {
            @"C:\ProgramData\DassaultSystemes\CATEnv",
            @"C:\ProgramData\Dassault Systemes\CATEnv",
            @"C:\Users\Public\Documents\DassaultSystemes\CATEnv"
        };

        /// <summary>探测到的所有 CATSTART.exe 路径，按版本号从高到低</summary>
        public List<string> CatStartCandidates { get; private set; }

        /// <summary>探测到的所有 CATEnv 目录（含 .txt 环境文件）</summary>
        public List<string> EnvFileNames { get; private set; }

        /// <summary>探测到的 CATEnv 目录</summary>
        public string DetectedEnvDir { get; private set; }

        public CatiaEnvDetector()
        {
            CatStartCandidates = new List<string>();
            EnvFileNames = new List<string>();
            DetectedEnvDir = "";
        }

        // -------------------------------------------------------------
        // 对外 API
        // -------------------------------------------------------------

        /// <summary>执行一次完整探测</summary>
        public void ScanAll()
        {
            CatStartCandidates = ScanCatStartExe();
            string envDir = ScanCatEnvDir();
            DetectedEnvDir = envDir;
            EnvFileNames = ScanEnvFileNames(envDir);
        }

        /// <summary>CATIA 默认根目录下，最高版本 CATSTART.exe 的完整路径（找不到则空串）</summary>
        public string GetPreferredCatStart()
        {
            if (CatStartCandidates.Count == 0) return "";
            return CatStartCandidates[0];
        }

        public string GetPreferredEnvName()
        {
            if (EnvFileNames.Count == 0) return "";
            return EnvFileNames[0];
        }

        // -------------------------------------------------------------
        // 内部实现
        // -------------------------------------------------------------

        private static List<string> ScanCatStartExe()
        {
            var hits = new List<string>();
            foreach (var root in DefaultRoots)
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    // 按模式逐级下探：在 root 下找所有 win_b64\code\bin\CATSTART.exe
                    foreach (var dir in Directory.EnumerateDirectories(root))
                    {
                        TryFindCatStartUnder(dir, hits);
                    }
                    // 根目录下直接也可能存在
                    TryFindCatStartUnder(root, hits);
                }
                catch { /* 跳过无权限目录 */ }
            }

            // 按版本号从高到低排序
            return hits
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(GetVersionRank)
                .ToList();
        }

        private static void TryFindCatStartUnder(string dir, List<string> hits)
        {
            // 直接命中
            string direct = Path.Combine(dir, @"win_b64\code\bin\CATSTART.exe");
            if (File.Exists(direct)) { hits.Add(direct); return; }

            // 下探一层版本子目录
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(dir))
                {
                    string candidate = Path.Combine(sub, @"win_b64\code\bin\CATSTART.exe");
                    if (File.Exists(candidate)) hits.Add(candidate);
                }
            }
            catch { }
        }

        /// <summary>
        /// 从路径中提取版本号（B28 -> 28；B32 -> 32；R2023 -> 2023），用于排序。
        /// 取不到则返回 0。
        /// </summary>
        private static int GetVersionRank(string catStartPath)
        {
            var match = Regex.Match(catStartPath, @"[\\/](B(\d+)|R(\d{4}))[\\/]?",
                RegexOptions.IgnoreCase);
            if (!match.Success) return 0;

            // C# 5：先声明 out 变量
            int b = 0;
            if (match.Groups[2].Success && int.TryParse(match.Groups[2].Value, out b)) return b;

            int r = 0;
            if (match.Groups[3].Success && int.TryParse(match.Groups[3].Value, out r)) return r;

            return 0;
        }

        private static string ScanCatEnvDir()
        {
            foreach (var dir in DefaultEnvDirs)
            {
                if (Directory.Exists(dir))
                {
                    // 至少有一个 .txt 环境文件才算有效
                    if (Directory.EnumerateFiles(dir, "*.txt").Any())
                        return dir;
                }
            }
            return "";
        }

        private static List<string> ScanEnvFileNames(string envDir)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(envDir) || !Directory.Exists(envDir)) return result;
            try
            {
                foreach (var f in Directory.EnumerateFiles(envDir, "*.txt"))
                {
                    result.Add(Path.GetFileNameWithoutExtension(f));
                }
            }
            catch { }
            return result.OrderBy(n => n).ToList();
        }

        /// <summary>
        /// 支持手动指定 CATIA 根目录，
        /// 返回找到的 CATSTART.exe；没找到返回 null。
        /// </summary>
        public static string FindCatStartUnderCustomRoot(string customRoot)
        {
            if (string.IsNullOrWhiteSpace(customRoot) || !Directory.Exists(customRoot)) return null;
            string direct = Path.Combine(customRoot, @"win_b64\code\bin\CATSTART.exe");
            if (File.Exists(direct)) return direct;

            foreach (var sub in Directory.EnumerateDirectories(customRoot))
            {
                string cand = Path.Combine(sub, @"win_b64\code\bin\CATSTART.exe");
                if (File.Exists(cand)) return cand;
            }
            return null;
        }
    }
}
