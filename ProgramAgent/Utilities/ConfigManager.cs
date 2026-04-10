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
        private static readonly FileIniDataParser _parser = new FileIniDataParser();
        private static IniData _config;
        private static readonly string _configPath = "Config.ini";

        public static string LocalFolder => _config["System"]["LocalFolder"];
        public static string RemoteFolder => _config["System"]["RemoteFolder"];
        public static string ProgramPath => _config["Program"]["ProgramPath"].Trim();

        public static Status ProgramStatus
        {
            get
            {
                string statusStr = _config["Program"]["Status"];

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
                _config["Program"]["Status"] = value.ToString();
                Save();
            }
        }

        public static void Load()
        {
            if (!File.Exists(_configPath))
            {
                // Logger.LogWarn("Config.ini not found. Creating default.");
                _config = new IniData();
                _config["System"]["LocalFolder"] = "";
                _config["System"]["RemoteFolder"] = "";
                _config["Program"]["ProgramPath"] = "";

                // 預設值也改用 enum 來轉字串，避免手打字串拼錯
                _config["Program"]["Status"] = Status.Inactive.ToString();

                _parser.WriteFile(_configPath, _config);
            }
            else
            {
                _config = _parser.ReadFile(_configPath);
            }
        }

        public static void Reload()
        {
            _config = _parser.ReadFile(_configPath);
        }

        private static void Save()
        {
            _parser.WriteFile(_configPath, _config);
        }
    }
}