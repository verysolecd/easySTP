using System;
using System.IO;
using System.Web.Script.Serialization;

namespace StpBatchConverter
{
    /// <summary>
    /// 用户配置模型 —— 以 JSON 存放在 EXE 同目录 config.json
    /// C# 5 兼容：无自动属性初始化，用构造函数赋默认值
    /// </summary>
    public class ConfigModel
    {
        /// <summary>CATSTART.exe 的完整路径</summary>
        public string CatStartExe { get; set; }

        /// <summary>CATEnv 环境文件所在目录</summary>
        public string CatEnvDir { get; set; }

        /// <summary>选中的环境文件名（不带 .txt 后缀）</summary>
        public string CatEnvName { get; set; }

        /// <summary>生成 CATIA 原生格式</summary>
        public bool GenNative { get; set; }

        /// <summary>生成 3DXML 轻量化格式</summary>
        public bool Gen3dxml { get; set; }

        /// <summary>遇总成装配体时自动创建同名子文件夹</summary>
        public bool AutoSubFolder { get; set; }

        /// <summary>已存在同名产物时是否覆盖</summary>
        public bool OverwriteExisting { get; set; }

        /// <summary>CATUTIL 批处理名（可在 CATIA 界面"批处理名"框修改）</summary>
        public string BatchName { get; set; }

        /// <summary>批量转换并发线程数（1-4，兼顾速度与 CATIA 浮动许可占用）</summary>
        public int MaxConcurrency { get; set; }

        public ConfigModel()
        {
            CatStartExe = "";
            CatEnvDir = "";
            CatEnvName = "";
            GenNative = true;
            Gen3dxml = true;
            AutoSubFolder = false;
            OverwriteExisting = false;
            BatchName = "Batch-DXF-IGES-STEP";
            MaxConcurrency = 2;
        }

        // -------------------------------------------------------------
        // 持久化
        // -------------------------------------------------------------
        private static string GetConfigPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
        }

        public static ConfigModel Load()
        {
            try
            {
                var path = GetConfigPath();
                if (File.Exists(path))
                {
                    var json = File.ReadAllText(path);
                    var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                    var cfg = ser.Deserialize<ConfigModel>(json);
                    if (cfg != null) return cfg;
                }
            }
            catch { /* 配置损坏时退回默认 */ }
            return new ConfigModel();
        }

        public void Save()
        {
            try
            {
                var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var json = ser.Serialize(this);
                File.WriteAllText(GetConfigPath(), json);
            }
            catch { /* 忽略保存失败 */ }
        }
    }
}
