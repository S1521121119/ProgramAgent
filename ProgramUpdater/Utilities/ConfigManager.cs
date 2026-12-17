using IniParser;
using IniParser.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ProgramUpdater.Utilities
{
    /// <summary>
    /// 更新前的備份範圍。
    /// </summary>
    public enum BackupMode
    {
        /// <summary>只備份即將被覆蓋的檔案。</summary>
        Incremental,

        /// <summary>只要有任何檔案需要更新，就備份本機所有受管理的檔案。</summary>
        Full,
    }

    internal static class ConfigManager
    {
        private static readonly FileIniDataParser ConfigDataParser = new FileIniDataParser();
        private static IniData Config;
        private static readonly string ConfigFilePath = "Config.ini";

        public static bool RequireAdmin => bool.TryParse(Config["System"]["RequireAdmin"]?.Trim(), out bool requireAdmin) && requireAdmin;
        public static string LocalFolder => Config["System"]["LocalFolder"];
        public static string RemoteFolder => Config["System"]["RemoteFolder"];

        /// <summary>
        /// 更新前的備份範圍；未設定或無法辨識時使用 Incremental。
        /// </summary>
        public static BackupMode BackupMode => Enum.TryParse(Config["System"]["BackupMode"]?.Trim(), true, out BackupMode mode) && Enum.IsDefined(typeof(BackupMode), mode) ? mode : BackupMode.Incremental;

        private const int DefaultUpdateCheckIntervalMinutes = 5;

        /// <summary>
        /// 定期檢查遠端更新的間隔（分鐘）；未設定或非正整數時使用預設值。
        /// </summary>
        public static int UpdateCheckIntervalMinutes => GetPositiveInt("Timer", "UpdateCheckIntervalMinutes", DefaultUpdateCheckIntervalMinutes);

        /// <summary>
        /// 各 Section 的註解（寫在 [Section] 上方），依 IniComment 規範為純文字。
        /// </summary>
        private static readonly Dictionary<string, string[]> SectionComments = new Dictionary<string, string[]>
        {
            ["System"] = new[] { "系統設定" },
            ["Timer"] = new[] { "更新檢查的時間設定" },
        };

        /// <summary>
        /// 各 Key 的結構化註解（寫在 Key 上方），依 IniComment 規範以 Name 起頭。
        /// </summary>
        private static readonly (string Section, string Key, string[] Comments)[] KeyComments =
        {
            ("System", "RequireAdmin", new[]
            {
                "Name: Require Admin",
                "Description:",
                "  是否需要以系統管理員身分執行",
                "Type: Bool",
            }),
            ("System", "LocalFolder", new[]
            {
                "Name: Local Folder",
                "Description:",
                "  本機程式所在的資料夾，更新時會將檔案同步到這裡",
                "Type: Text",
            }),
            ("System", "RemoteFolder", new[]
            {
                "Name: Remote Folder",
                "Description:",
                "  擺放更新檔的來源資料夾",
                "Type: Text",
            }),
            ("System", "BackupMode", new[]
            {
                "Name: Backup Mode",
                "Description:",
                "  更新前的備份範圍，沒有任何檔案需要更新時一律不備份",
                "  未設定或無法辨識時使用預設值 Incremental",
                "Type: Enum",
                "Option:{Incremental|Full}",
                "  Incremental: 只備份即將被覆蓋的檔案",
                "  Full: 只要有任何檔案需要更新，就備份本機所有受管理的檔案 (依 IncludeList / ExcludeList)",
            }),
            ("Timer", "UpdateCheckIntervalMinutes", new[]
            {
                "Name: Update Check Interval Minutes",
                "Description:",
                "  定期檢查遠端更新的間隔（分鐘）",
                $"  未設定或非正整數時使用預設值 {DefaultUpdateCheckIntervalMinutes}",
                "Type: Int",
                "Min: 1",
            }),
        };

        public static void Load()
        {
            if (!File.Exists(ConfigFilePath))
            {
                // Logger.LogWarn("Config.ini not found. Creating default.");
                Config = new IniData();
                Config["System"]["RequireAdmin"] = "false";
                Config["System"]["LocalFolder"] = "";
                Config["System"]["RemoteFolder"] = "";
                Config["System"]["BackupMode"] = BackupMode.Incremental.ToString();
                Config["Timer"]["UpdateCheckIntervalMinutes"] = DefaultUpdateCheckIntervalMinutes.ToString();

                ApplyComments();
                Save();
            }
            else
            {
                Config = ConfigDataParser.ReadFile(ConfigFilePath);

                bool changed = false;

                if (!Config["System"].ContainsKey("RequireAdmin"))
                {
                    Config["System"]["RequireAdmin"] = "false";
                    changed = true;
                }

                if (!Config["System"].ContainsKey("BackupMode"))
                {
                    Config["System"]["BackupMode"] = BackupMode.Incremental.ToString();
                    changed = true;
                }

                if (!Config["Timer"].ContainsKey("UpdateCheckIntervalMinutes"))
                {
                    Config["Timer"]["UpdateCheckIntervalMinutes"] = DefaultUpdateCheckIntervalMinutes.ToString();
                    changed = true;
                }

                // 已移除程式管理機制，舊設定檔的 [Program] 與 MonitorIntervalSeconds 一併清除
                if (Config.Sections.RemoveSection("Program"))
                    changed = true;

                if (Config["Timer"].RemoveKey("MonitorIntervalSeconds"))
                    changed = true;

                if (ApplyComments())
                    changed = true;

                if (changed)
                    Save();
            }
        }

        /// <summary>
        /// 依 IniComment 規範替 Section 與 Key 寫入註解，確保設定檔每次啟動後都帶有最新註解。
        /// </summary>
        /// <returns>註解是否有變更（需要存檔）。</returns>
        private static bool ApplyComments()
        {
            bool changed = false;

            foreach (var entry in SectionComments)
            {
                SectionData section = Config.Sections.GetSectionData(entry.Key);
                if (section != null)
                    changed |= SetComments(section.Comments, entry.Value);
            }

            foreach (var (section, key, comments) in KeyComments)
            {
                KeyData keyData = Config[section].GetKeyData(key);
                if (keyData != null)
                    changed |= SetComments(keyData.Comments, comments);
            }

            return changed;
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

        private static int GetPositiveInt(string section, string key, int defaultValue)
        {
            return int.TryParse(Config[section][key]?.Trim(), out int value) && value > 0 ? value : defaultValue;
        }

        public static void Reload()
        {
            Config = ConfigDataParser.ReadFile(ConfigFilePath);
        }

        private static void Save()
        {
            ConfigDataParser.WriteFile(ConfigFilePath, Config);
        }
    }
}