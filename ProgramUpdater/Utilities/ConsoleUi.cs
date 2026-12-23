using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ProgramUpdater.Utilities
{
    /// <summary>
    /// 畫面輸出：異動清單、摘要、履歷清單與確認提示。
    /// </summary>
    internal static class ConsoleUi
    {
        public static void Write(string text, ConsoleColor? color = null)
        {
            if (color.HasValue)
                Console.ForegroundColor = color.Value;
            Console.Write(text);
            if (color.HasValue)
                Console.ResetColor();
        }

        public static void Line(string text = "", ConsoleColor? color = null)
        {
            Write(text, color);
            Console.WriteLine();
        }

        public static void PrintHeader(string source, string target)
        {
            void PrintRow(string label, string path)
            {
                Console.ForegroundColor = ConsoleColor.Gray;
                Console.Write($"│  {label,-7}: ");

                string normalPart = string.Empty;
                string redPart = string.Empty;

                if (string.IsNullOrEmpty(path))
                {
                    redPart = "(Empty)";
                }
                else if (Directory.Exists(path))
                {
                    normalPart = path;
                }
                else
                {
                    normalPart = path + " ";
                    redPart = "(Not Exist)";
                }

                Console.Write(normalPart);

                if (!string.IsNullOrEmpty(redPart))
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.Write(redPart);
                }

                // 補齊剩下的空白，確保右邊框線對齊 80 格
                int padding = Math.Max(0, 80 - normalPart.Length - redPart.Length);
                Console.ForegroundColor = ConsoleColor.Gray;
                Console.WriteLine($"{new string(' ', padding)}│");
                Console.ResetColor();
            }

            Line("┌───────────────────────────────────────────────────────────────────────────────────────────┐");
            PrintRow("Source", source);
            PrintRow("Target", target);
            Line("└───────────────────────────────────────────────────────────────────────────────────────────┘");
            Line();
        }

        public static void PrintFolders(string source, string target, string history)
        {
            if (source != null)
                Line($"Source : {source}", ConsoleColor.Gray);
            Line($"Target : {target}", ConsoleColor.Gray);
            Line($"History: {history}", ConsoleColor.Gray);
            Line();
        }

        public static void PrintChanges(ChangeSet set)
        {
            int width = Math.Min(60, Math.Max(20, set.Changes.Max(c => c.RelativePath.Length) + 2));

            foreach (FileChange change in set.Changes)
            {
                Write("  ");
                Write(change.Drift ? "!" : " ", ConsoleColor.Red);
                Write(change.Symbol, SymbolColor(change.Symbol));
                Write("  ");

                string details = change.Symbol == Symbols.Deleted ? "(not deleted)" : string.Join("   ", change.Details);
                string tag = change.Applies && change.Status != WriteStatus.Ok ? StatusTag(change.Status) : "";

                if (details.Length == 0 && tag.Length == 0)
                {
                    Write(change.RelativePath);
                }
                else
                {
                    Write(change.RelativePath.PadRight(width));
                    Write(tag, ConsoleColor.Red);
                    Write((tag.Length > 0 && details.Length > 0 ? "  " : "") + details, ConsoleColor.DarkGray);
                }

                Console.WriteLine();
            }
        }

        public static void PrintSummary(ChangeSet set, string historyFolder)
        {
            Line();
            Write("Summary: ");
            Write(string.Join(" ", Symbols.DisplayOrder.Where(s => set.Count(s) > 0).Select(s => s + set.Count(s))));

            var blockers = new List<string>();
            foreach (WriteStatus status in new[] { WriteStatus.Locked, WriteStatus.ReadOnly, WriteStatus.NoPermission })
            {
                int count = set.Count(status);
                if (count > 0)
                {
                    Write($"   {StatusName(status)}: {count}", ConsoleColor.Red);
                    blockers.Add(StatusHint(status));
                }
            }
            Console.WriteLine();

            if (!set.HistoryWritable)
            {
                Line($"History folder is not writable: {historyFolder}", ConsoleColor.Red);
                blockers.Add(StatusHint(WriteStatus.NoPermission));
            }

            if (set.Changes.Any(c => c.Drift))
                Line("! = changed after the last update/rollback; it will be overwritten (a backup is kept).", ConsoleColor.Red);

            if (blockers.Count > 0)
                Line("Will be blocked: " + string.Join(" / ", blockers.Distinct()) + ".", ConsoleColor.Red);
        }

        public static void PrintHistory(List<HistoryEntry> entries)
        {
            Line(" #    Id                  Type      Time                 Summary");
            foreach (HistoryEntry entry in entries)
            {
                string note = "";
                if (entry.Type == HistoryEntry.TypeRollback && entry.RolledBackTo.Length > 0)
                {
                    HistoryEntry to = entries.FirstOrDefault(e => e.Id == entry.RolledBackTo);
                    note = $"  (to before {(to != null ? "#" + to.Index : entry.RolledBackTo)})";
                }
                if (entry.Status != HistoryEntry.StatusSuccess)
                    note += $"  [{entry.Status}]";

                Line($" {entry.Index,-4} {entry.Id,-19} {entry.Type,-9} {entry.Time,-20} {entry.Summary}{note}",
                    entry.Status == HistoryEntry.StatusSuccess ? (ConsoleColor?)null : ConsoleColor.DarkYellow);
            }
        }

        /// <summary>
        /// Y/N 確認；輸入被導向（非互動）時無法確認，一律視為取消。
        /// </summary>
        public static bool Confirm(string question)
        {
            if (Console.IsInputRedirected)
            {
                Line($"{question} Confirmation required: run with --force / -F.", ConsoleColor.DarkYellow);
                return false;
            }

            Write($"{question} [y/N] ", ConsoleColor.Yellow);
            string answer = Console.ReadLine()?.Trim();
            return string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase)
                || string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase);
        }

        public static string Prompt(string text)
        {
            Write(text, ConsoleColor.Yellow);
            return Console.ReadLine()?.Trim();
        }

        private static ConsoleColor SymbolColor(string symbol)
        {
            switch (symbol)
            {
                case Symbols.Added: return ConsoleColor.Green;
                case Symbols.Modified: return ConsoleColor.Yellow;
                case Symbols.Extended: return ConsoleColor.Cyan;
                case Symbols.Removed: return ConsoleColor.Red;
                default: return ConsoleColor.DarkGray;
            }
        }

        private static string StatusTag(WriteStatus status) => "[" + StatusName(status).ToLowerInvariant() + "]";

        private static string StatusName(WriteStatus status)
        {
            switch (status)
            {
                case WriteStatus.Locked: return "In use";
                case WriteStatus.ReadOnly: return "Read-only";
                case WriteStatus.NoPermission: return "No permission";
                default: return "";
            }
        }

        private static string StatusHint(WriteStatus status)
        {
            switch (status)
            {
                case WriteStatus.Locked: return "close the program";
                case WriteStatus.ReadOnly: return "clear the read-only attribute";
                default: return "run as administrator";
            }
        }
    }
}