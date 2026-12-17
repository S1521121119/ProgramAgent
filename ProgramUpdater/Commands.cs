using ProgramUpdater.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ProgramUpdater
{
    /// <summary>
    /// check / update / history / rollback 四個指令。回傳值即程式的 exit code。
    /// </summary>
    internal static class Commands
    {
        /// <summary>成功，或沒有異動。</summary>
        public const int ExitOk = 0;

        /// <summary>check 發現有待更新的異動。</summary>
        public const int ExitPending = 1;

        /// <summary>錯誤（設定、IO）。</summary>
        public const int ExitError = 2;

        /// <summary>使用者取消、檔案佔用或沒有寫入權限；Target 沒有任何變更。</summary>
        public const int ExitBlocked = 3;

        public static int Check()
        {
            if (!TryGetSource(out string source))
                return ExitError;

            ChangeSet set = CompareAndPrint(source);
            return set.HasApplicable ? ExitPending : ExitOk;
        }

        public static int Update(bool force)
        {
            if (!TryGetSource(out string source))
                return ExitError;

            ChangeSet set = CompareAndPrint(source);
            if (!set.HasApplicable)
                return ExitOk;

            if (set.IsBlocked)
            {
                ConsoleUi.Line("Update aborted. No file was changed.", ConsoleColor.Red);
                return ExitBlocked;
            }

            if (set.HasConflict && !force)
            {
                int overwriteCount = set.Count(Symbols.Modified);
                if (!ConsoleUi.Confirm($"{overwriteCount} file(s) marked M will be overwritten. Continue?"))
                {
                    ConsoleUi.Line("Update cancelled. No file was changed.", ConsoleColor.DarkYellow);
                    return ExitBlocked;
                }
            }

            var history = new HistoryManager(ConfigManager.HistoryFolder);
            return ApplyAndReport(() => UpdateManager.Apply(set, history, HistoryEntry.TypeUpdate, source, null));
        }

        public static int History()
        {
            string target = ConfigManager.TargetFolder;
            List<HistoryEntry> entries = new HistoryManager(ConfigManager.HistoryFolder).List(target);

            ConsoleUi.PrintFolders(null, target, ConfigManager.HistoryFolder);
            if (entries.Count == 0)
            {
                ConsoleUi.Line("No history for this target.");
                return ExitOk;
            }

            ConsoleUi.PrintHistory(entries);
            return ExitOk;
        }

        /// <param name="id">履歷序號或 Id；null 時互動模式會詢問，否則退到最新一筆之前。</param>
        /// <param name="ask">是否在 id 為 null 時列出履歷讓使用者挑選。</param>
        public static int Rollback(string id, bool force, bool ask)
        {
            string target = ConfigManager.TargetFolder;
            var history = new HistoryManager(ConfigManager.HistoryFolder);
            List<HistoryEntry> entries = history.List(target);

            ConsoleUi.PrintFolders(null, target, history.HistoryFolder);
            if (entries.Count == 0)
            {
                ConsoleUi.Line("No history for this target.");
                return ExitOk;
            }

            HistoryEntry from;
            if (id == null && ask)
            {
                ConsoleUi.PrintHistory(entries);
                ConsoleUi.Line();
                string answer = ConsoleUi.Prompt($"Roll back to the state before which #? [Enter = #{entries.Count}, 0 = cancel] ");
                if (answer == null || answer == "0")
                    return ExitBlocked;

                from = answer.Length == 0 ? entries.Last() : FindEntry(entries, answer);
            }
            else
            {
                from = id == null ? entries.Last() : FindEntry(entries, id);
            }

            if (from == null)
            {
                Logger.LogError($"History entry not found: {id}. Run 'history' to list entries.");
                return ExitError;
            }

            ChangeSet set = HistoryManager.BuildRollback(entries, from.Index, target);
            set.Precheck(history.HistoryFolder);

            if (ask)
                ConsoleUi.Line();
            ConsoleUi.Line($"Roll back to the state before #{from.Index} ({from.Id}  {from.Type}  {from.Summary})", ConsoleColor.Cyan);
            if (!set.HasApplicable)
            {
                ConsoleUi.Line("Target already matches that state. Nothing to do.");
                return ExitOk;
            }

            ConsoleUi.PrintChanges(set);
            ConsoleUi.PrintSummary(set, history.HistoryFolder);

            if (set.IsBlocked)
            {
                ConsoleUi.Line("Rollback aborted. No file was changed.", ConsoleColor.Red);
                return ExitBlocked;
            }

            if (!force && !ConsoleUi.Confirm("Roll back these files?"))
            {
                ConsoleUi.Line("Rollback cancelled. No file was changed.", ConsoleColor.DarkYellow);
                return ExitBlocked;
            }

            return ApplyAndReport(() => UpdateManager.Apply(set, history, HistoryEntry.TypeRollback, null, from.Id));
        }

        private static HistoryEntry FindEntry(List<HistoryEntry> entries, string id)
        {
            if (int.TryParse(id, out int index))
                return entries.FirstOrDefault(e => e.Index == index);

            return entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 比對 Source 與 Target、預檢寫入權限，並印出異動清單。
        /// </summary>
        private static ChangeSet CompareAndPrint(string source)
        {
            string target = ConfigManager.TargetFolder;
            string historyFolder = ConfigManager.HistoryFolder;

            ConsoleUi.PrintFolders(source, target, historyFolder);

            ChangeSet set = DiffEngine.Compare(source, target, new SyncRuleManager());
            set.Precheck(historyFolder);

            if (set.Changes.Count == 0)
            {
                ConsoleUi.Line("Already up to date.", ConsoleColor.Green);
                return set;
            }

            ConsoleUi.PrintChanges(set);
            ConsoleUi.PrintSummary(set, historyFolder);
            if (!set.HasApplicable)
                ConsoleUi.Line("Nothing to update.", ConsoleColor.Green);

            return set;
        }

        private static int ApplyAndReport(Func<HistoryEntry> apply)
        {
            try
            {
                HistoryEntry entry = apply();
                ConsoleUi.Line();
                ConsoleUi.Line($"Done: {entry.Summary}. History: {entry.Id}", ConsoleColor.Green);
                return ExitOk;
            }
            catch (ApplyFailedException ex)
            {
                if (ex.Restored)
                {
                    ConsoleUi.Line("All changes were reverted. Target is unchanged.", ConsoleColor.DarkYellow);
                }
                else
                {
                    ConsoleUi.Line($"Automatic restore FAILED. Target may be partly changed. History kept at: {ex.HistoryDirectory}", ConsoleColor.Red);
                    ConsoleUi.Line("Fix the cause (close the program / check permissions), then run 'rollback' to restore.", ConsoleColor.Red);
                }
                return ExitError;
            }
        }

        /// <summary>
        /// check / update 需要 Source：未設定或找不到（例如隨身碟沒插）時報錯。
        /// </summary>
        private static bool TryGetSource(out string source)
        {
            source = ConfigManager.SourceFolder;
            if (source == null)
            {
                Logger.LogError($"SourceFolder is not set in {ConfigManager.ConfigFilePath}");
                return false;
            }

            if (!Directory.Exists(source))
            {
                Logger.LogError($"SourceFolder not found: {source}");
                return false;
            }

            return true;
        }
    }
}
