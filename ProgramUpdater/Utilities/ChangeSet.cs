using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ProgramUpdater.Utilities
{
    /// <summary>
    /// 異動符號（仿 git）。
    /// </summary>
    internal static class Symbols
    {
        /// <summary>Target 沒有，會新增。</summary>
        public const string Added = "+";

        /// <summary>內容不同（或 ini 的 value 不同），會覆蓋，屬於衝突需確認。</summary>
        public const string Modified = "M";

        /// <summary>ini 只多了 section/key，直接補進去。</summary>
        public const string Extended = "E";

        /// <summary>Target 有但 Source 沒有，只標示不刪除。</summary>
        public const string Deleted = "D";

        /// <summary>退版時要刪除的檔案（該檔案是在被退掉的更新中新增的）。</summary>
        public const string Removed = "-";

        public static readonly string[] DisplayOrder = { Added, Modified, Extended, Removed, Deleted };
    }

    internal enum ChangeAction
    {
        /// <summary>不處理，只顯示（D）。</summary>
        None,

        /// <summary>從 Source 複製整個檔案。</summary>
        Copy,

        /// <summary>把 Source 的 ini 合併進 Target。</summary>
        MergeIni,

        /// <summary>從履歷的 backup.zip 還原。</summary>
        Restore,

        /// <summary>刪除 Target 的檔案。</summary>
        Delete,
    }

    /// <summary>
    /// 單一檔案的異動。
    /// </summary>
    internal sealed class FileChange
    {
        public string Symbol { get; set; }

        /// <summary>相對於 Target 根目錄的路徑。</summary>
        public string RelativePath { get; set; }

        public ChangeAction Action { get; set; }

        /// <summary>Copy / MergeIni 的來源檔。</summary>
        public string SourcePath { get; set; }

        /// <summary>Restore 的來源 zip。</summary>
        public string RestoreArchive { get; set; }

        /// <summary>套用前 Target 是否已有這個檔案。</summary>
        public bool TargetExists { get; set; }

        /// <summary>顯示用的明細，例如 ini 的 key 差異。</summary>
        public List<string> Details { get; } = new List<string>();

        public WriteStatus Status { get; set; } = WriteStatus.Ok;

        /// <summary>退版時 Target 在最新一筆履歷之後被手動改過。</summary>
        public bool Drift { get; set; }

        public bool Applies => Action != ChangeAction.None;
    }

    /// <summary>
    /// 一次更新或退版要處理的所有異動。
    /// </summary>
    internal sealed class ChangeSet
    {
        public ChangeSet(string targetFolder, List<FileChange> changes)
        {
            TargetFolder = targetFolder;
            Changes = changes;
        }

        public string TargetFolder { get; }

        public List<FileChange> Changes { get; }

        public bool HistoryWritable { get; set; } = true;

        public IEnumerable<FileChange> Applicable => Changes.Where(c => c.Applies);

        public bool HasApplicable => Applicable.Any();

        /// <summary>只要有任何 M 就算衝突，需要使用者確認。</summary>
        public bool HasConflict => Applicable.Any(c => c.Symbol == Symbols.Modified);

        public bool IsBlocked => !HistoryWritable || Applicable.Any(c => c.Status != WriteStatus.Ok);

        public int Count(string symbol) => Changes.Count(c => c.Symbol == symbol);

        public int Count(WriteStatus status) => Applicable.Count(c => c.Status == status);

        /// <summary>例如 "+3 M5 E1"。</summary>
        public string Summary => string.Join(" ", Symbols.DisplayOrder
            .Where(s => s != Symbols.Deleted && Count(s) > 0)
            .Select(s => s + Count(s)));

        public string TargetPath(FileChange change) => Path.Combine(TargetFolder, change.RelativePath);

        /// <summary>
        /// 預檢每個要處理的檔案能否寫入，以及履歷資料夾能否建立檔案；只讀取，不改任何檔案。
        /// </summary>
        public void Precheck(string historyFolder)
        {
            var directoryCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            foreach (FileChange change in Applicable)
            {
                string path = TargetPath(change);
                if (change.TargetExists)
                {
                    change.Status = FileUtils.CheckWritable(path);
                    continue;
                }

                string directory = Path.GetDirectoryName(path);
                if (!directoryCache.TryGetValue(directory, out bool canCreate))
                {
                    canCreate = FileUtils.CanCreateIn(directory);
                    directoryCache[directory] = canCreate;
                }
                change.Status = canCreate ? WriteStatus.Ok : WriteStatus.NoPermission;
            }

            HistoryWritable = FileUtils.CanCreateIn(historyFolder);
        }
    }
}
