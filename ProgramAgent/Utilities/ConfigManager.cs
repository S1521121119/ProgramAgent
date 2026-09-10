using IniParser;
using IniParser.Model;
using System;
using System.IO;

namespace ProgramAgent.Utilities
{
    public enum Status
    {
        Unknown,
        NotExist,
        Inactive,
        Active,
    }

    internal static class ConfigManager
    {
        private static readonly FileIniDataParser ConfigDataParser = new FileIniDataParser();
        private static IniData Config;
        private static readonly string ConfigFilePath = "Config.ini";

        public static bool RequireAdmin => bool.TryParse(Config["System"]["RequireAdmin"]?.Trim(), out bool requireAdmin) && requireAdmin;
        public static string LocalFolder => Config["System"]["LocalFolder"];
        public static string RemoteFolder => Config["System"]["RemoteFolder"];
        public static string ProgramPath => Config["Program"]["ProgramPath"].Trim();

        public static Status ProgramStatus
        {
            get
            {
                string statusStr = Config["Program"]["Status"];

                // 嘗試將字串解析為 enum
                // 參數 true 代表忽略大小寫 (例如 Status.Inactive 也會被當作 Status.Inactive)
                if (Enum.TryParse<Status>(statusStr, true, out Status parsedStatus))
                {
                    return parsedStatus;
                }
                if (string.IsNullOrEmpty(ProgramPath) || !File.Exists(ProgramPath))
                    return Status.NotExist;
                return Status.Unknown;
            }
            set
            {
                // 寫入檔案時，將 enum 轉換為字串
                Config["Program"]["Status"] = value.ToString();
                Save();
            }
        }

        public static void Load()
        {
            if (!File.Exists(ConfigFilePath))
            {
                // Logger.LogWarn("Config.ini not found. Creating default.");
                Config = new IniData();
                Config["System"]["RequireAdmin"] = "false";
                Config["System"]["LocalFolder"] = "";
                Config["System"]["RemoteFolder"] = "";
                Config["Program"]["ProgramPath"] = "";

                // 預設值也改用 enum 來轉字串，避免手打字串拼錯
                Config["Program"]["Status"] = Status.Inactive.ToString();

                ConfigDataParser.WriteFile(ConfigFilePath, Config);
            }
            else
            {
                Config = ConfigDataParser.ReadFile(ConfigFilePath);

                if (!Config["System"].ContainsKey("RequireAdmin"))
                {
                    Config["System"]["RequireAdmin"] = "false";
                    Save();
                }
            }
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