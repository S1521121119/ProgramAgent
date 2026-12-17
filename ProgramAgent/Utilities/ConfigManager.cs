using IniParser;
using IniParser.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ProgramAgent.Utilities
{
    /// <summary>
    /// 讀寫執行檔旁的 Config.ini。此檔與 ProgramUpdater 共用：[System] 歸 ProgramUpdater，
    /// ProgramAgent 只處理 [Timer]，不修改其他 Section。
    /// </summary>
    internal static class ConfigManager
    {
        private const string TimerSection = "Timer";
        private const string IntervalKey = "UpdateCheckIntervalMinutes";
        private const int DefaultUpdateCheckIntervalMinutes = 5;

        // ProgramUpdater 以 UTF-8 (BOM) 存檔；ini-parser 預設的 ASCII 會把中文註解變成問號
        private static readonly Encoding ConfigEncoding = new UTF8Encoding(true);

        private static readonly FileIniDataParser ConfigDataParser = new FileIniDataParser();
        private static IniData Config;

        public static string ConfigFilePath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config.ini");

        /// <summary>
        /// 定期執行 ProgramUpdater 的間隔（分鐘）；未設定或非正整數時使用預設值。
        /// </summary>
        public static int UpdateCheckIntervalMinutes =>
            int.TryParse(Config[TimerSection][IntervalKey]?.Trim(), out int value) && value > 0 ? value : DefaultUpdateCheckIntervalMinutes;

        private static readonly string[] SectionComments = { "ProgramAgent 定期更新的時間設定" };

        private static readonly string[] IntervalComments =
        {
            "Name: Update Check Interval Minutes",
            "Description:",
            "  定期執行 ProgramUpdater 更新的間隔（分鐘）",
            $"  未設定或非正整數時使用預設值 {DefaultUpdateCheckIntervalMinutes}",
            "Type: Int",
            "Min: 1",
        };

        public static void Load()
        {
            Config = File.Exists(ConfigFilePath) ? Read() : new IniData();

            bool changed = false;
            if (!Config[TimerSection].ContainsKey(IntervalKey))
            {
                Config[TimerSection][IntervalKey] = DefaultUpdateCheckIntervalMinutes.ToString();
                changed = true;
            }

            changed |= SetComments(Config.Sections.GetSectionData(TimerSection).Comments, SectionComments);
            changed |= SetComments(Config[TimerSection].GetKeyData(IntervalKey).Comments, IntervalComments);

            if (changed)
                ConfigDataParser.WriteFile(ConfigFilePath, Config, ConfigEncoding);
        }

        public static void Reload()
        {
            try
            {
                Config = Read();
            }
            catch (Exception ex)
            {
                // 讀取失敗（例如 ProgramUpdater 正在寫入）時沿用上一次的設定
                Logger.LogWarn($"Cannot reload {ConfigFilePath}: {ex.Message}");
            }
        }

        private static IniData Read()
        {
            return ConfigDataParser.ReadFile(ConfigFilePath, ConfigEncoding);
        }

        private static bool SetComments(List<string> target, string[] comments)
        {
            // ini-parser 寫出時只補 ";"，因此每行前面加一個空白，輸出成 "; Name: ..."
            var expected = comments.Select(c => " " + c).ToList();
            if (target.SequenceEqual(expected))
                return false;

            target.Clear();
            target.AddRange(expected);
            return true;
        }
    }
}