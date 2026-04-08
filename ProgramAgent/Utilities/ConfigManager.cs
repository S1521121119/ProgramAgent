using IniParser;
using IniParser.Model;
using System.IO;

namespace ProgramAgent.Utilities
{
    internal static class ConfigManager
    {
        private static readonly FileIniDataParser _parser = new FileIniDataParser();
        private static IniData _config;
        private static readonly string _configPath = "Config.ini";

        public static string LocalFolder => _config["System"]["LocalFolder"];
        public static string RemoteFolder => _config["System"]["RemoteFolder"];
        public static string ProgramPath => _config["Program"]["ProgramPath"];

        public static string Status
        {
            get => _config["Program"]["Status"];
            set
            {
                _config["Program"]["Status"] = value;
                Save();
            }
        }

        public static void Load()
        {
            if (!File.Exists(_configPath))
            {
                Logger.LogWarn("Config.ini not found. Creating default.");
                _config = new IniData();
                _config["System"]["LocalFolder"] = "";
                _config["System"]["RemoteFolder"] = "";
                _config["Program"]["ProgramPath"] = "";
                _config["Program"]["Status"] = "Inactive";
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