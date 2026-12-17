using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ProgramUpdater.Utilities
{
    /// <summary>
    /// 比對 Source 與 Target，產生 + / M / E / D 異動清單。只讀取，不改任何檔案。
    /// </summary>
    internal static class DiffEngine
    {
        public static ChangeSet Compare(string sourceFolder, string targetFolder, SyncRuleManager rules)
        {
            Dictionary<string, string> sourceFiles = GetManagedFiles(sourceFolder, rules);
            Dictionary<string, string> targetFiles = Directory.Exists(targetFolder)
                ? GetManagedFiles(targetFolder, rules)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var changes = new List<FileChange>();

            foreach (string relativePath in sourceFiles.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            {
                string sourcePath = sourceFiles[relativePath];
                string targetPath = Path.Combine(targetFolder, relativePath);

                FileChange change = File.Exists(targetPath)
                    ? CompareExistingOrUnreadable(relativePath, sourcePath, targetPath)
                    : new FileChange { Symbol = Symbols.Added, RelativePath = relativePath, Action = ChangeAction.Copy, SourcePath = sourcePath };

                if (change != null)
                    changes.Add(change);
            }

            foreach (string relativePath in targetFiles.Keys.Where(k => !sourceFiles.ContainsKey(k)).OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            {
                changes.Add(new FileChange { Symbol = Symbols.Deleted, RelativePath = relativePath, Action = ChangeAction.None, TargetExists = true });
            }

            return new ChangeSet(targetFolder, changes);
        }

        /// <summary>
        /// Target 檔案被獨佔或無法讀取時無從比對，先列為 M，由預檢標出被擋下的原因。
        /// </summary>
        private static FileChange CompareExistingOrUnreadable(string relativePath, string sourcePath, string targetPath)
        {
            try
            {
                return CompareExisting(relativePath, sourcePath, targetPath);
            }
            catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && FileUtils.CheckWritable(targetPath) != WriteStatus.Ok)
            {
                FileChange change = NewModified(relativePath, sourcePath);
                change.Details.Add("cannot read target, not compared");
                return change;
            }
        }

        /// <summary>
        /// Target 已有同名檔案時的比對；內容相同回傳 null。
        /// </summary>
        private static FileChange CompareExisting(string relativePath, string sourcePath, string targetPath)
        {
            if (IniUtils.IsIni(relativePath))
            {
                var added = new List<string>();
                var modified = new List<string>();

                if (IniUtils.TryCompareFiles(sourcePath, targetPath, added, modified))
                {
                    if (added.Count == 0 && modified.Count == 0)
                        return null;

                    var iniChange = new FileChange
                    {
                        Symbol = modified.Count > 0 ? Symbols.Modified : Symbols.Extended,
                        RelativePath = relativePath,
                        Action = ChangeAction.MergeIni,
                        SourcePath = sourcePath,
                        TargetExists = true,
                    };
                    iniChange.Details.AddRange(modified);
                    iniChange.Details.AddRange(added);
                    return iniChange;
                }

                // ini 格式無法解析（例如重複 key），改用一般檔案比對並整個覆蓋
                if (!FileUtils.ContentDiffers(sourcePath, targetPath))
                    return null;

                var fileChange = NewModified(relativePath, sourcePath);
                fileChange.Details.Add("ini cannot be parsed, whole file will be replaced");
                return fileChange;
            }

            return FileUtils.ContentDiffers(sourcePath, targetPath) ? NewModified(relativePath, sourcePath) : null;
        }

        private static FileChange NewModified(string relativePath, string sourcePath)
        {
            return new FileChange { Symbol = Symbols.Modified, RelativePath = relativePath, Action = ChangeAction.Copy, SourcePath = sourcePath, TargetExists = true };
        }

        /// <summary>
        /// 取得資料夾中符合 IncludeList / ExcludeList 規則的檔案（相對路徑 → 完整路徑，不分大小寫）。
        /// </summary>
        public static Dictionary<string, string> GetManagedFiles(string folder, SyncRuleManager rules)
        {
            string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
            Dictionary<string, string> allFiles = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .ToDictionary(f => f.Substring(root.Length + 1), f => f, StringComparer.OrdinalIgnoreCase);

            return rules.FilterFiles(allFiles.Keys)
                .ToDictionary(k => k, k => allFiles[k], StringComparer.OrdinalIgnoreCase);
        }
    }
}
