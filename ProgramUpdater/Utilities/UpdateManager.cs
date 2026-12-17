using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace ProgramUpdater.Utilities
{
    /// <summary>
    /// 套用失敗。Restored 表示 Target 是否已自動還原成套用前的狀態。
    /// </summary>
    internal sealed class ApplyFailedException : Exception
    {
        public ApplyFailedException(string message, bool restored, string historyDirectory, Exception inner)
            : base(message, inner)
        {
            Restored = restored;
            HistoryDirectory = historyDirectory;
        }

        public bool Restored { get; }

        /// <summary>還原失敗時保留的履歷資料夾，可用來手動或再次退版；還原成功時為 null。</summary>
        public string HistoryDirectory { get; }
    }

    /// <summary>
    /// 套用一組異動（更新或退版）：建立履歷 → 備份將被覆蓋或刪除的檔案 → 套用 → 失敗時自動還原。
    /// 呼叫前必須先以 ChangeSet.Precheck 確認沒有被擋下的檔案。
    /// </summary>
    internal static class UpdateManager
    {
        public static HistoryEntry Apply(ChangeSet set, HistoryManager history, string type, string sourceFolder, string rolledBackTo)
        {
            List<FileChange> changes = set.Applicable.ToList();
            HistoryEntry entry = history.CreateEntry(type, sourceFolder, set.TargetFolder, set.Summary, rolledBackTo);

            List<ManifestRow> rows = changes
                .Select(c => new ManifestRow { Symbol = c.Symbol, Path = c.RelativePath, BeforeExists = c.TargetExists })
                .ToList();

            // 1. 備份：Target 既有的檔案原樣存進 backup.zip，新增的檔案只記錄為 Absent
            try
            {
                using (ZipArchive archive = ZipFile.Open(entry.ArchivePath, ZipArchiveMode.Create))
                {
                    for (int i = 0; i < changes.Count; i++)
                    {
                        if (!changes[i].TargetExists)
                            continue;

                        string path = set.TargetPath(changes[i]);
                        rows[i].BeforeHash = FileUtils.GetSha256(path);
                        archive.CreateEntryFromFile(path, HistoryManager.ToArchiveEntryName(changes[i].RelativePath));
                    }
                }
                HistoryManager.WriteManifest(entry, rows);
            }
            catch (Exception ex)
            {
                // 還沒動到 Target，丟掉這筆履歷即可
                Logger.LogError($"{type} backup failed: {ex.Message}");
                TryDeleteDirectory(entry.Directory);
                AppendReport(type, "Fail", ex.Message, set.Summary, set.TargetFolder, "");
                throw new ApplyFailedException(ex.Message, true, null, ex);
            }
            Logger.LogInfo($"{type} backup created: {entry.Directory}");

            // 2. 套用
            var touched = new List<int>();
            var restoreArchives = new Dictionary<string, ZipArchive>(StringComparer.OrdinalIgnoreCase);
            try
            {
                for (int i = 0; i < changes.Count; i++)
                {
                    // 先記錄再執行：執行到一半失敗的檔案也要還原
                    touched.Add(i);
                    ApplyOne(set, changes[i], restoreArchives);
                    Logger.LogInfo($"  {changes[i].Symbol} {changes[i].RelativePath}");
                }
            }
            catch (Exception ex)
            {
                foreach (ZipArchive archive in restoreArchives.Values) archive.Dispose();
                restoreArchives.Clear();

                Logger.LogError($"{type} failed: {ex.Message}");
                bool restored = Revert(set, changes, touched, entry);

                FillAfterState(set, changes, rows);
                HistoryManager.WriteManifest(entry, rows);

                string keptDirectory = null;
                if (restored)
                {
                    TryDeleteDirectory(entry.Directory);
                }
                else
                {
                    entry.Status = HistoryEntry.StatusFailed;
                    history.WriteInfo(entry);
                    keptDirectory = entry.Directory;
                }

                AppendReport(type, "Fail", ex.Message, set.Summary, set.TargetFolder, restored ? "" : entry.Id);
                throw new ApplyFailedException(ex.Message, restored, keptDirectory, ex);
            }
            finally
            {
                foreach (ZipArchive archive in restoreArchives.Values) archive.Dispose();
            }

            // 3. 記錄異動後狀態
            FillAfterState(set, changes, rows);
            HistoryManager.WriteManifest(entry, rows);
            entry.Status = HistoryEntry.StatusSuccess;
            history.WriteInfo(entry);

            AppendReport(type, "Success", "", set.Summary, set.TargetFolder, entry.Id);
            Logger.LogInfo($"{type} completed: {set.Summary}");
            return entry;
        }

        private static void ApplyOne(ChangeSet set, FileChange change, Dictionary<string, ZipArchive> restoreArchives)
        {
            string targetPath = set.TargetPath(change);

            switch (change.Action)
            {
                case ChangeAction.Copy:
                    Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
                    File.Copy(change.SourcePath, targetPath, true);
                    break;

                case ChangeAction.MergeIni:
                    IniUtils.MergeFiles(change.SourcePath, targetPath);
                    break;

                case ChangeAction.Restore:
                    if (!restoreArchives.TryGetValue(change.RestoreArchive, out ZipArchive archive))
                    {
                        archive = ZipFile.OpenRead(change.RestoreArchive);
                        restoreArchives[change.RestoreArchive] = archive;
                    }

                    ZipArchiveEntry zipEntry = archive.GetEntry(HistoryManager.ToArchiveEntryName(change.RelativePath));
                    if (zipEntry == null)
                        throw new InvalidDataException($"'{change.RelativePath}' not found in {change.RestoreArchive}");

                    Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
                    zipEntry.ExtractToFile(targetPath, true);
                    break;

                case ChangeAction.Delete:
                    File.Delete(targetPath);
                    break;
            }
        }

        /// <summary>
        /// 把已處理過的檔案還原成套用前的狀態：原本存在的從這次的 backup.zip 解回，原本不存在的刪除。
        /// </summary>
        private static bool Revert(ChangeSet set, List<FileChange> changes, List<int> touched, HistoryEntry entry)
        {
            Logger.LogInfo("Restoring files touched before the failure...");
            try
            {
                using (ZipArchive backup = ZipFile.OpenRead(entry.ArchivePath))
                {
                    foreach (int i in Enumerable.Reverse(touched))
                    {
                        string path = set.TargetPath(changes[i]);
                        if (changes[i].TargetExists)
                        {
                            backup.GetEntry(HistoryManager.ToArchiveEntryName(changes[i].RelativePath)).ExtractToFile(path, true);
                        }
                        else if (File.Exists(path))
                        {
                            File.Delete(path);
                        }
                    }
                }
                Logger.LogInfo("Restoration completed.");
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError($"Restoration failed: {ex.Message}");
                return false;
            }
        }

        private static void FillAfterState(ChangeSet set, List<FileChange> changes, List<ManifestRow> rows)
        {
            for (int i = 0; i < changes.Count; i++)
            {
                string path = set.TargetPath(changes[i]);
                rows[i].AfterExists = File.Exists(path);
                try
                {
                    rows[i].AfterHash = rows[i].AfterExists ? FileUtils.GetSha256(path) : "";
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // 讀不到就留空，退版時不做「是否被手動改過」的判斷
                    rows[i].AfterHash = "";
                }
            }
        }

        private static void TryDeleteDirectory(string directory)
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch (Exception ex)
            {
                Logger.LogWarn($"Cannot delete {directory}: {ex.Message}");
            }
        }

        /// <summary>
        /// 於執行檔資料夾的 UpdateReport.csv 追加一筆摘要（UTF-8 with BOM）。
        /// </summary>
        private static void AppendReport(string type, string result, string errorMessage, string summary, string targetFolder, string historyId)
        {
            try
            {
                string reportPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "UpdateReport.csv");
                var csv = new StringBuilder();
                if (!File.Exists(reportPath))
                {
                    csv.Append('﻿');
                    csv.AppendLine("Date,Time,Type,Result,ErrorMessage,Summary,Target,HistoryId");
                }

                DateTime now = DateTime.Now;
                csv.AppendLine(string.Join(",",
                    now.ToString("yyyy/MM/dd"),
                    now.ToString("HH:mm:ss"),
                    type,
                    result,
                    FileUtils.EscapeCsv(errorMessage),
                    FileUtils.EscapeCsv(summary),
                    FileUtils.EscapeCsv(targetFolder),
                    historyId));

                File.AppendAllText(reportPath, csv.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Logger.LogWarn($"Cannot write UpdateReport.csv: {ex.Message}");
            }
        }
    }
}
