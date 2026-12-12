using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerAuto
{
    internal sealed class Config
    {
        // ---- 全局 ----
        [JsonPropertyName("启用自动切换")] public bool AutoEnabled = true;
        [JsonPropertyName("采样间隔秒")] public int PollSeconds = 2;
        [JsonPropertyName("启动后静默秒数")] public int StartupGraceSeconds = 20;

        /// <summary>节能状态下的快速唤醒检查间隔（毫秒），固定值</summary>
        public const int FastIdleCheckMs = 500;

        // ---- 节能 ----
        [JsonPropertyName("进入节能_空闲秒数")] public int IdleSecondsToSaver = 300;
        [JsonPropertyName("进入节能_CPU低于百分比")] public double SaverCpuPercent = 8;
        [JsonPropertyName("进入节能_GPU低于百分比")] public double SaverGpuPercent = 12;
        [JsonPropertyName("进入节能_需安静持续秒数")] public int SaverHoldSeconds = 15;

        // ---- 高性能 ----
        [JsonPropertyName("切高性能_CPU高于百分比")] public double PerfCpuPercent = 70;
        [JsonPropertyName("切高性能_GPU高于百分比")] public double PerfGpuPercent = 50;
        [JsonPropertyName("切高性能_持续秒数")] public int PerfHoldSeconds = 6;
        [JsonPropertyName("切高性能_瞬时CPU百分比")] public double PerfInstantCpuPercent = 90;
        [JsonPropertyName("高性能_回落保持秒数")] public int PerfReleaseSeconds = 30;

        // ---- 行为 ----
        [JsonPropertyName("两次切换最小间隔秒")] public int MinSecondsBetweenSwitches = 20;
        [JsonPropertyName("手动切换后暂停自动_分钟")] public int ManualOverrideMinutes = 30;
        [JsonPropertyName("高性能改用卓越性能")] public bool UseUltimateForPerformance = false;
        [JsonPropertyName("检测全屏游戏")] public bool DetectFullscreenGames = true;
        [JsonPropertyName("全屏判定GPU阈值")] public double FullscreenGpuPercent = 20;
        [JsonPropertyName("强制高性能进程")] public List<string> GameProcesses = new List<string>();
        [JsonPropertyName("写日志")] public bool LogEnabled = true;
        [JsonPropertyName("灵敏度")] public string Preset = "standard";

        // ---- 计划映射 ----
        [JsonPropertyName("节能计划GUID")] public string SaverPlanGuid = PowerPlans.Saver.ToString();
        [JsonPropertyName("均衡计划GUID")] public string BalancedPlanGuid = PowerPlans.Balanced.ToString();
        [JsonPropertyName("高性能计划GUID")] public string PerformancePlanGuid = PowerPlans.HighPerformance.ToString();

        [JsonIgnore]
        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PowerAuto"); }
        }

        [JsonIgnore] public static string FilePath { get { return Path.Combine(Dir, "config.json"); } }

        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            WriteIndented = true,
            IncludeFields = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static Config Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var cfg = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath), Options);
                    if (cfg != null)
                    {
                        cfg.Normalize();
                        cfg.Save();     // 归一化 + 迁移旧字段名
                        return cfg;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("[错误] 读取配置失败: " + ex.GetType().Name + " " + ex.Message);
            }
            var d = new Config();
            d.Normalize();
            d.Save();
            return d;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                string json = JsonSerializer.Serialize(this, Options);
                File.WriteAllText(FilePath, json);
            }
            catch (Exception ex)
            {
                Log.Write("[错误] 保存配置失败: " + ex.GetType().Name + " " + ex.Message);
            }
        }

        public void Normalize()
        {
            if (PollSeconds < 1) PollSeconds = 1;
            if (PollSeconds > 60) PollSeconds = 60;
            if (StartupGraceSeconds < 0) StartupGraceSeconds = 0;
            if (IdleSecondsToSaver < 10) IdleSecondsToSaver = 10;
            if (SaverHoldSeconds < 0) SaverHoldSeconds = 0;
            if (PerfHoldSeconds < 0) PerfHoldSeconds = 0;
            if (PerfReleaseSeconds < 0) PerfReleaseSeconds = 0;
            if (MinSecondsBetweenSwitches < 0) MinSecondsBetweenSwitches = 0;
            if (ManualOverrideMinutes < 0) ManualOverrideMinutes = 0;
            if (GameProcesses == null) GameProcesses = new List<string>();
        }

        [JsonIgnore] public Guid SaverGuid { get { return Parse(SaverPlanGuid, PowerPlans.Saver); } }
        [JsonIgnore] public Guid BalancedGuid { get { return Parse(BalancedPlanGuid, PowerPlans.Balanced); } }

        [JsonIgnore]
        public Guid PerfGuid
        {
            get
            {
                if (UseUltimateForPerformance)
                {
                    foreach (var p in PowerPlans.List())
                        if (p.Guid == PowerPlans.UltimatePerformance) return PowerPlans.UltimatePerformance;
                }
                return Parse(PerformancePlanGuid, PowerPlans.HighPerformance);
            }
        }

        public Guid GuidFor(Mode m)
        {
            return m == Mode.Saver ? SaverGuid : (m == Mode.Performance ? PerfGuid : BalancedGuid);
        }

        private static Guid Parse(string s, Guid fallback)
        {
            Guid g;
            return Guid.TryParse(s, out g) ? g : fallback;
        }

        public void ApplyPreset(string preset)
        {
            switch (preset)
            {
                case "conservative":
                    IdleSecondsToSaver = 600; SaverCpuPercent = 6; SaverGpuPercent = 4; SaverHoldSeconds = 30;
                    PerfCpuPercent = 80; PerfGpuPercent = 60; PerfReleaseSeconds = 45;
                    break;
                case "aggressive":
                    IdleSecondsToSaver = 120; SaverCpuPercent = 10; SaverGpuPercent = 8; SaverHoldSeconds = 8;
                    PerfCpuPercent = 55; PerfGpuPercent = 35; PerfReleaseSeconds = 15;
                    break;
                default:
                    IdleSecondsToSaver = 300; SaverCpuPercent = 8; SaverGpuPercent = 5; SaverHoldSeconds = 15;
                    PerfCpuPercent = 70; PerfGpuPercent = 50; PerfReleaseSeconds = 30;
                    break;
            }
            Save();
        }
    }
}
