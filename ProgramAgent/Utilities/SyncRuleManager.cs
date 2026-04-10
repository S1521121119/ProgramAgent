using DotNet.Globbing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ProgramAgent.Utilities
{
    public class SyncRuleManager
    {
        private readonly List<Glob> _includeGlobs;
        private readonly List<Glob> _excludeGlobs;
        private readonly string[] _includeRules;
        private readonly string[] _excludeRules;

        // 優化 1：將 FullMode 狀態提升為唯讀欄位，避免重複計算
        private readonly bool _isFullMode;

        // 優化 2：共用靜態的 GlobOptions，避免重複 new 物件
        private static readonly GlobOptions _globOptions = new GlobOptions
        {
            Evaluation = { CaseInsensitive = true }
        };

        public SyncRuleManager()
        {
            // Auto-Provisioning
            _includeRules = LoadOrGenerate("IncludeList.txt",
                "# IncludeList.txt\r\n" +
                ".\\**\r\n");

            _excludeRules = LoadOrGenerate("ExcludeList.txt",
                "# ExcludeList.txt\r\n" +
                ".\\**\\*.log\r\n");

            // 在建構子就決定好是否為全量模式
            _isFullMode = _includeRules.Length == 0 || _includeRules.Any(r => NormalizeRulePath(r) == "**");

            _includeGlobs = _includeRules.Select(r => Glob.Parse(NormalizeRuleForGlob(r), _globOptions)).ToList();
            _excludeGlobs = _excludeRules.Select(r => Glob.Parse(NormalizeRuleForGlob(r), _globOptions)).ToList();
        }

        private static string NormalizeRulePath(string rule)
        {
            rule = rule.Trim();
            if (rule.StartsWith(".\\") || rule.StartsWith("./"))
            {
                return rule.Substring(2);
            }
            return rule;
        }

        private static string NormalizeRuleForGlob(string rule) => NormalizeRulePath(rule).Replace('\\', '/');

        /// <summary>
        /// 執行過濾邏輯 (黑名單優先 -> 白名單邊界/全量)
        /// </summary>
        public IEnumerable<string> FilterFiles(IEnumerable<string> relativePaths)
        {
            foreach (var path in relativePaths)
            {
                string normalizedPath = path.Replace('\\', '/').TrimStart('/');

                // 1. 黑名單優先 (ExcludeList)
                if (_excludeGlobs.Any(g => g.IsMatch(normalizedPath)))
                {
                    continue;
                }

                // 2. 白名單邊界 (IncludeList) 與全量模式
                if (_isFullMode || _includeGlobs.Any(g => g.IsMatch(normalizedPath)))
                {
                    yield return path;
                }
            }
        }

        /// <summary>
        /// 讀取規則檔：自動去除頭尾空白、忽略空行，並過濾掉以 '#' 開頭的註解
        /// </summary>
        /// <param name="filePath">檔案路徑</param>
        /// <returns>乾淨的規則陣列</returns>
        public static string[] Load(string filePath)
        {
            if (!File.Exists(filePath))
            {
                return Array.Empty<string>();
            }

            return File.ReadLines(filePath)
                       .Select(line => line.Trim())
                       .Where(line => !string.IsNullOrWhiteSpace(line) && !line.StartsWith("#"))
                       .ToArray();
        }

        /// <summary>
        /// 讀取規則檔，若檔案不存在則自動建立包含預設註解與規則的檔案
        /// </summary>
        /// <param name="filePath">檔案路徑</param>
        /// <param name="defaultContent">預設內容</param>
        public static string[] LoadOrGenerate(string filePath, string defaultContent)
        {
            if (!File.Exists(filePath))
            {
                // 確保上層目錄存在
                string directory = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(filePath, defaultContent);
            }

            return Load(filePath);
        }
    }
}