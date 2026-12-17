using IniParser.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ProgramUpdater.Utilities
{
    /// <summary>
    /// manifest.csv 的一列：一個被處理過的檔案在這次異動前後的狀態。
    /// </summary>
    internal sealed class ManifestRow
    {
        public string Symbol { get; set; }

        public string Path { get; set; }

        /// <summary>異動前 Target 是否有這個檔案；有的話原檔在 backup.zip 裡。</summary>
        public bool BeforeExists { get; set; }

        public string BeforeHash { get; set; } = "";

        public bool AfterExists { get; set; }

        /// <summary>異動後的 Hash；異動未完成時為空字串。</summary>
        public string AfterHash { get; set; } = "";
    }

    /// <summary>
    /// 一筆履歷（一次更新或退版）。
    /// </summary>
    internal sealed class HistoryEntry
    {
        public const string TypeUpdate = "Update";
        public const string TypeRollback = "Rollback";

        public const string StatusInProgress = "InProgress";
        public const string StatusSuccess = "Success";
        public const string StatusFailed = "Failed";

        /// <summary>在同一個 Target 的履歷中的序號，最舊為 1。</summary>
        public int Index { get; set; }

        /// <summary>資料夾名稱，例如 20261217-143012。</summary>
        public string Id { get; set; }

        public string Directory { get; set; }

        public string Type { get; set; }

        public string Time { get; set; }

        public string Source { get; set; }

        public string Target { get; set; }

        public string Summary { get; set; }

        /// <summary>退版時：退到這筆履歷之前。</summary>
        public string RolledBackTo { get; set; }

        public string Status { get; set; }

        public string ArchivePath => System.IO.Path.Combine(Directory, HistoryManager.ArchiveFile);

        public string ManifestPath => System.IO.Path.Combine(Directory, HistoryManager.ManifestFile);

        public string InfoPath => System.IO.Path.Combine(Directory, HistoryManager.InfoFile);
    }

    /// <summary>
    /// 履歷的建立、讀取，以及計算退版要處理的檔案。
    /// 每筆履歷是 HistoryFolder 底下的一個資料夾：info.ini、manifest.csv、backup.zip。
    /// </summary>
    internal sealed class HistoryManager
    {
        public const string ManifestFile = "manifest.csv";
        public const string ArchiveFile = "backup.zip";
        public const string InfoFile = "info.ini";

        private const string InfoSection = "History";
        private const string ManifestHeader = "Symbol,Path,BeforeState,BeforeHash,AfterState,AfterHash";
        private const string StateAbsent = "Absent";
        private const string StateZip = "Zip";
        private const string StatePresent = "Present";

        public HistoryManager(string historyFolder)
        {
            HistoryFolder = historyFolder;
        }

        public string HistoryFolder { get; }

        /// <summary>
        /// 列出屬於指定 Target 的履歷，由舊到新，Index 從 1 開始。
        /// </summary>
        public List<HistoryEntry> List(string targetFolder)
        {
            var entries = new List<HistoryEntry>();
            if (!System.IO.Directory.Exists(HistoryFolder))
                return entries;

            string target = NormalizeFolder(targetFolder);

            foreach (string directory in System.IO.Directory.GetDirectories(HistoryFolder).OrderBy(d => Path.GetFileName(d), StringComparer.Ordinal))
            {
                HistoryEntry entry = ReadEntry(directory);
                if (entry == null || !string.Equals(NormalizeFolder(entry.Target), target, StringComparison.OrdinalIgnoreCase))
                    continue;

                entry.Index = entries.Count + 1;
                entries.Add(entry);
            }

            return entries;
        }

        /// <summary>
        /// 建立新的一筆履歷資料夾並先寫入 info.ini（狀態 InProgress），中途當機時仍可辨識。
        /// </summary>
        public HistoryEntry CreateEntry(string type, string sourceFolder, string targetFolder, string summary, string rolledBackTo)
        {
            System.IO.Directory.CreateDirectory(HistoryFolder);

            DateTime now = DateTime.Now;
            string baseId = now.ToString("yyyyMMdd-HHmmss");
            string id = baseId;
            for (int i = 1; System.IO.Directory.Exists(Path.Combine(HistoryFolder, id)); i++)
            {
                id = $"{baseId}-{i}";
            }

            string directory = Path.Combine(HistoryFolder, id);
            System.IO.Directory.CreateDirectory(directory);

            var entry = new HistoryEntry
            {
                Id = id,
                Directory = directory,
                Type = type,
                Time = now.ToString("yyyy/MM/dd HH:mm:ss"),
                Source = sourceFolder ?? "",
                Target = targetFolder,
                Summary = summary,
                RolledBackTo = rolledBackTo ?? "",
                Status = HistoryEntry.StatusInProgress,
            };
            WriteInfo(entry);
            return entry;
        }

        public void WriteInfo(HistoryEntry entry)
        {
            var data = new IniData();
            KeyDataCollection keys = data[InfoSection];
            keys["Type"] = entry.Type;
            keys["Time"] = entry.Time;
            keys["Source"] = entry.Source;
            keys["Target"] = entry.Target;
            keys["Summary"] = entry.Summary;
            keys["RolledBackTo"] = entry.RolledBackTo;
            keys["Status"] = entry.Status;
            IniUtils.Write(entry.InfoPath, data, new UTF8Encoding(true));
        }

        private static HistoryEntry ReadEntry(string directory)
        {
            string infoPath = Path.Combine(directory, InfoFile);
            if (!File.Exists(infoPath) || !File.Exists(Path.Combine(directory, ManifestFile)))
                return null;

            KeyDataCollection keys = IniUtils.Read(infoPath, out _)[InfoSection];
            return new HistoryEntry
            {
                Id = Path.GetFileName(directory),
                Directory = directory,
                Type = keys["Type"] ?? "",
                Time = keys["Time"] ?? "",
                Source = keys["Source"] ?? "",
                Target = keys["Target"] ?? "",
                Summary = keys["Summary"] ?? "",
                RolledBackTo = keys["RolledBackTo"] ?? "",
                Status = keys["Status"] ?? "",
            };
        }

        public static void WriteManifest(HistoryEntry entry, IEnumerable<ManifestRow> rows)
        {
            var csv = new StringBuilder();
            csv.AppendLine(ManifestHeader);
            foreach (ManifestRow row in rows)
            {
                csv.AppendLine(string.Join(",",
                    FileUtils.QuoteCsv(row.Symbol),
                    FileUtils.QuoteCsv(row.Path),
                    row.BeforeExists ? StateZip : StateAbsent,
                    row.BeforeHash,
                    row.AfterExists ? StatePresent : StateAbsent,
                    row.AfterHash));
            }
            File.WriteAllText(entry.ManifestPath, csv.ToString(), new UTF8Encoding(true));
        }

        public static List<ManifestRow> ReadManifest(HistoryEntry entry)
        {
            return File.ReadAllLines(entry.ManifestPath, Encoding.UTF8)
                .Skip(1)
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .Select(line =>
                {
                    List<string> f = FileUtils.SplitCsvLine(line);
                    return new ManifestRow
                    {
                        Symbol = f[0],
                        Path = f[1],
                        BeforeExists = f[2] == StateZip,
                        BeforeHash = f[3],
                        AfterExists = f[4] == StatePresent,
                        AfterHash = f[5],
                    };
                })
                .ToList();
        }

        /// <summary>
        /// 計算「退到第 fromIndex 筆之前」要處理的檔案。
        /// 對 fromIndex..最新 每一筆碰過的路徑，取其中最舊那筆的「異動前狀態」當目標：
        /// 原本不存在 → 刪除；原本存在 → 從該筆的 backup.zip 還原。已經是目標狀態的檔案不列出。
        /// 若檔案目前狀態和最新一筆的「異動後狀態」不同（被手動改過），標記 Drift。
        /// </summary>
        public static ChangeSet BuildRollback(List<HistoryEntry> entries, int fromIndex, string targetFolder)
        {
            var desired = new Dictionary<string, KeyValuePair<HistoryEntry, ManifestRow>>(StringComparer.OrdinalIgnoreCase);
            var latest = new Dictionary<string, ManifestRow>(StringComparer.OrdinalIgnoreCase);

            foreach (HistoryEntry entry in entries.Where(e => e.Index >= fromIndex).OrderByDescending(e => e.Index))
            {
                foreach (ManifestRow row in ReadManifest(entry))
                {
                    if (!latest.ContainsKey(row.Path))
                        latest[row.Path] = row;

                    // 由新到舊走訪，最後留下的是最舊那筆
                    desired[row.Path] = new KeyValuePair<HistoryEntry, ManifestRow>(entry, row);
                }
            }

            var changes = new List<FileChange>();

            foreach (string path in desired.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            {
                HistoryEntry entry = desired[path].Key;
                ManifestRow row = desired[path].Value;

                string targetPath = Path.Combine(targetFolder, path);
                bool exists = File.Exists(targetPath);
                string currentHash = exists ? FileUtils.GetSha256(targetPath) : "";

                FileChange change = null;
                if (!row.BeforeExists)
                {
                    if (exists)
                        change = new FileChange { Symbol = Symbols.Removed, RelativePath = path, Action = ChangeAction.Delete, TargetExists = true };
                }
                else if (!exists || currentHash != row.BeforeHash)
                {
                    change = new FileChange
                    {
                        Symbol = exists ? Symbols.Modified : Symbols.Added,
                        RelativePath = path,
                        Action = ChangeAction.Restore,
                        RestoreArchive = entry.ArchivePath,
                        TargetExists = exists,
                    };
                }

                if (change == null)
                    continue;

                ManifestRow last = latest[path];
                change.Drift = last.AfterExists
                    ? !exists || (last.AfterHash.Length > 0 && currentHash != last.AfterHash)
                    : exists;

                changes.Add(change);
            }

            return new ChangeSet(targetFolder, changes);
        }

        /// <summary>
        /// zip 內的路徑一律使用 /。
        /// </summary>
        public static string ToArchiveEntryName(string relativePath) => relativePath.Replace('\\', '/');

        private static string NormalizeFolder(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
                return "";
            return Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        }
    }
}
