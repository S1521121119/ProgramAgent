using IniParser.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ProgramUpdater.Utilities
{
    /// <summary>
    /// 讀寫執行檔旁的 Config.ini。所有路徑以執行檔資料夾為基準，從其他工作目錄呼叫也會讀到同一份設定。
    /// </summary>
    internal static class ConfigManager
    {
        private const string SystemSection = "System";
        private const string DefaultHistoryFolderName = "History";

        private static IniData Config;

        public static string BaseDirectory => AppDomain.CurrentDomain.BaseDirectory;

        public static string ConfigFilePath => Path.Combine(BaseDirectory, "Config.ini");

        public static string SourceFolder => ResolvePath(Config[SystemSection]["SourceFolder"]);

        public static string TargetFolder => ResolvePath(Config[SystemSection]["TargetFolder"]);

        /// <summary>
        /// 履歷資料夾；未設定時使用執行檔旁的 History 資料夾。
        /// </summary>
        public static string HistoryFolder => ResolvePath(Config[SystemSection]["HistoryFolder"]) ?? Path.Combine(BaseDirectory, DefaultHistoryFolderName);

        /// <summary>
        /// 各 Section 的註解（寫在 [Section] 上方），依 IniComment 規範為純文字。
        /// </summary>
        private static readonly Dictionary<string, string[]> SectionComments = new Dictionary<string, string[]>
        {
            [SystemSection] = new[] { "系統設定" },
        };

        /// <summary>
        /// 各 Key 的結構化註解（寫在 Key 上方），依 IniComment 規範以 Name 起頭。
        /// </summary>
        private static readonly (string Section, string Key, string[] Comments)[] KeyComments =
        {
            (SystemSection, "SourceFolder", new[]
            {
                "Name: Source Folder",
                "Description:",
                "  更新檔的來源資料夾（例如編譯輸出或隨身碟）",
                "  相對路徑以執行檔資料夾為基準",
                "Type: Text",
            }),
            (SystemSection, "TargetFolder", new[]
            {
                "Name: Target Folder",
                "Description:",
                "  要被更新的程式資料夾",
                "  相對路徑以執行檔資料夾為基準",
                "Type: Text",
            }),
            (SystemSection, "HistoryFolder", new[]
            {
                "Name: History Folder",
                "Description:",
                "  更新履歷（備份與異動清單）的存放位置，退版時從這裡還原",
                "  留白時使用執行檔旁的 History 資料夾；相對路徑以執行檔資料夾為基準",
                "Type: Text",
            }),
        };

        /// <summary>
        /// 已不使用的設定，載入時自動移除。[Timer] 屬於同資料夾的 ProgramAgent，不可移除。
        /// </summary>
        private static readonly string[] ObsoleteSystemKeys = { "RequireAdmin", "BackupMode", "LocalFolder", "RemoteFolder" };

        private static readonly string[] ObsoleteSections = { "Program" };

        public static void Load()
        {
            if (!File.Exists(ConfigFilePath))
            {
                Config = new IniData();
                foreach (var (section, key, _) in KeyComments)
                {
                    Config[section][key] = "";
                }

                ApplyComments();
                Save();
                return;
            }

            Config = IniUtils.Read(ConfigFilePath, out _);
            bool changed = false;
            KeyDataCollection system = Config[SystemSection];

            // 從 ProgramAgent 的設定檔沿用路徑：RemoteFolder → SourceFolder、LocalFolder → TargetFolder
            changed |= Migrate(system, "RemoteFolder", "SourceFolder");
            changed |= Migrate(system, "LocalFolder", "TargetFolder");

            foreach (var (section, key, _) in KeyComments)
            {
                if (!Config[section].ContainsKey(key))
                {
                    Config[section][key] = "";
                    changed = true;
                }
            }

            foreach (string key in ObsoleteSystemKeys)
            {
                changed |= system.RemoveKey(key);
            }

            foreach (string section in ObsoleteSections)
            {
                changed |= Config.Sections.RemoveSection(section);
            }

            changed |= ApplyComments();

            if (changed)
                Save();
        }

        private static bool Migrate(KeyDataCollection keys, string oldKey, string newKey)
        {
            if (keys.ContainsKey(newKey) || !keys.ContainsKey(oldKey))
                return false;

            keys[newKey] = keys[oldKey];
            return true;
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

        /// <summary>
        /// 空白回傳 null；相對路徑以執行檔資料夾為基準轉成完整路徑。
        /// </summary>
        private static string ResolvePath(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            return Path.GetFullPath(Path.Combine(BaseDirectory, value.Trim()));
        }

        private static void Save()
        {
            IniUtils.Write(ConfigFilePath, Config, new UTF8Encoding(true));
        }
    }
}