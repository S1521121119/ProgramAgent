using Microsoft.VisualStudio.TestTools.UnitTesting;
using ProgramUpdater.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ProgramAgentTests.Updater
{
    [TestClass]
    public class UpdaterTests
    {
        private string _root;
        private string _source;
        private string _target;
        private HistoryManager _history;
        private SyncRuleManager _rules;

        [TestInitialize]
        public void Setup()
        {
            _root = Path.Combine(Path.GetTempPath(), "UpdaterTests_" + Guid.NewGuid().ToString("N"));
            _source = Path.Combine(_root, "src");
            _target = Path.Combine(_root, "tgt");
            Directory.CreateDirectory(_source);
            Directory.CreateDirectory(_target);
            _history = new HistoryManager(Path.Combine(_root, "History"));
            _rules = new SyncRuleManager(new[] { ".\\**" }, new[] { ".\\**\\*.log" });
        }

        [TestCleanup]
        public void Cleanup()
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, true);
        }

        private static void Write(string folder, string relativePath, string content)
        {
            string path = Path.Combine(folder, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content, new UTF8Encoding(false));
        }

        private string ReadTarget(string relativePath) => File.ReadAllText(Path.Combine(_target, relativePath), Encoding.UTF8);

        private FileChange Find(ChangeSet set, string relativePath) => set.Changes.SingleOrDefault(c => c.RelativePath == relativePath);

        private HistoryEntry Update()
        {
            ChangeSet set = DiffEngine.Compare(_source, _target, _rules);
            set.Precheck(_history.HistoryFolder);
            Assert.IsFalse(set.IsBlocked);
            return UpdateManager.Apply(set, _history, HistoryEntry.TypeUpdate, _source, null);
        }

        private void RollbackTo(int index)
        {
            List<HistoryEntry> entries = _history.List(_target);
            ChangeSet set = HistoryManager.BuildRollback(entries, index, _target);
            set.Precheck(_history.HistoryFolder);
            Assert.IsFalse(set.IsBlocked);
            UpdateManager.Apply(set, _history, HistoryEntry.TypeRollback, null, entries.Single(e => e.Index == index).Id);
        }

        [TestMethod]
        public void Compare_MarksAddedModifiedExtendedAndDeleted()
        {
            Write(_source, "New.dll", "new");
            Write(_source, "Core.dll", "v2");
            Write(_source, "Same.dll", "same");
            Write(_source, "Ext.ini", "[A]\r\nk = 1\r\nk2 = 2\r\n[B]\r\nx = 1\r\n");
            Write(_source, "Mod.ini", "[A]\r\nk = 2\r\n");
            Write(_source, "Same.ini", "[A]\r\nk = 1\r\n");

            Write(_target, "Core.dll", "v1");
            Write(_target, "Same.dll", "same");
            Write(_target, "Ext.ini", "[A]\r\nk = 1\r\n");
            Write(_target, "Mod.ini", "[A]\r\nk = 1\r\nlocal = keep\r\n");
            Write(_target, "Same.ini", "; comment only differs\r\n[A]\r\nk = 1\r\nlocal = 1\r\n");
            Write(_target, "Old.dll", "old");
            Write(_target, "run.log", "excluded");

            ChangeSet set = DiffEngine.Compare(_source, _target, _rules);

            Assert.AreEqual(Symbols.Added, Find(set, "New.dll").Symbol);
            Assert.AreEqual(Symbols.Modified, Find(set, "Core.dll").Symbol);
            Assert.AreEqual(Symbols.Extended, Find(set, "Ext.ini").Symbol);
            CollectionAssert.AreEquivalent(new[] { "+[A]k2", "+[B]" }, Find(set, "Ext.ini").Details);
            Assert.AreEqual(Symbols.Modified, Find(set, "Mod.ini").Symbol);
            CollectionAssert.AreEqual(new[] { "[A]k: 1 -> 2" }, Find(set, "Mod.ini").Details);
            Assert.AreEqual(Symbols.Deleted, Find(set, "Old.dll").Symbol);
            Assert.IsFalse(Find(set, "Old.dll").Applies);
            Assert.IsNull(Find(set, "Same.dll"));
            Assert.IsNull(Find(set, "Same.ini"));
            Assert.IsNull(Find(set, "run.log"));
            Assert.IsTrue(set.HasConflict);
        }

        [TestMethod]
        public void Compare_OnlyAddedAndExtended_IsNotConflict()
        {
            Write(_source, "New.dll", "new");
            Write(_source, "Ext.ini", "[A]\r\nk = 1\r\nk2 = 2\r\n");
            Write(_target, "Ext.ini", "[A]\r\nk = 1\r\n");

            ChangeSet set = DiffEngine.Compare(_source, _target, _rules);

            Assert.IsTrue(set.HasApplicable);
            Assert.IsFalse(set.HasConflict);
        }

        [TestMethod]
        public void Update_MergesIniKeepingLocalKeysAndEncoding()
        {
            Write(_source, "Config.ini", "[Motor]\r\nSpeed = 120\r\nName = 馬達\r\n");
            Write(_target, "Config.ini", "; 現場\r\n[Motor]\r\nSpeed = 100\r\nLocal = 中文\r\n");

            Update();

            string merged = ReadTarget("Config.ini");
            StringAssert.Contains(merged, "Speed = 120");
            StringAssert.Contains(merged, "Name = 馬達");
            StringAssert.Contains(merged, "Local = 中文");
            StringAssert.Contains(merged, "; 現場");
        }

        [TestMethod]
        public void Rollback_RestoresOverwrittenFilesAndDeletesAddedFiles()
        {
            Write(_source, "Core.dll", "v2");
            Write(_source, "Sub\\New.dll", "new");
            Write(_source, "Config.ini", "[A]\r\nk = 2\r\n");
            Write(_target, "Core.dll", "v1");
            Write(_target, "Config.ini", "[A]\r\nk = 1\r\n");
            string originalIni = ReadTarget("Config.ini");

            Update();
            Assert.AreEqual("v2", ReadTarget("Core.dll"));

            RollbackTo(1);

            Assert.AreEqual("v1", ReadTarget("Core.dll"));
            Assert.AreEqual(originalIni, ReadTarget("Config.ini"));
            Assert.IsFalse(File.Exists(Path.Combine(_target, "Sub\\New.dll")));
        }

        [TestMethod]
        public void Rollback_AcrossSeveralEntries_AndRollbackOfRollback()
        {
            Write(_target, "App.exe", "v1");

            Write(_source, "App.exe", "v2");
            Update();
            Write(_source, "App.exe", "v3");
            Write(_source, "Extra.dll", "x");
            Update();

            RollbackTo(2);
            Assert.AreEqual("v2", ReadTarget("App.exe"));
            Assert.IsFalse(File.Exists(Path.Combine(_target, "Extra.dll")));

            RollbackTo(1);
            Assert.AreEqual("v1", ReadTarget("App.exe"));

            // 第 4 筆是「退到 #1 之前」，再退掉它就回到 v2
            RollbackTo(4);
            Assert.AreEqual("v2", ReadTarget("App.exe"));

            List<HistoryEntry> entries = _history.List(_target);
            Assert.AreEqual(5, entries.Count);
            Assert.AreEqual(HistoryEntry.TypeRollback, entries[4].Type);
        }

        [TestMethod]
        public void BuildRollback_MarksDriftWhenTargetEditedAfterLastUpdate()
        {
            Write(_target, "Core.dll", "v1");
            Write(_target, "App.exe", "v1");
            Write(_source, "Core.dll", "v2");
            Write(_source, "App.exe", "v2");
            Update();

            Write(_target, "Core.dll", "edited by hand");

            ChangeSet set = HistoryManager.BuildRollback(_history.List(_target), 1, _target);

            Assert.IsTrue(Find(set, "Core.dll").Drift);
            Assert.IsFalse(Find(set, "App.exe").Drift);
        }

        [TestMethod]
        public void BuildRollback_SkipsFilesAlreadyInTargetState()
        {
            Write(_target, "Core.dll", "v1");
            Write(_source, "Core.dll", "v2");
            Update();

            Write(_target, "Core.dll", "v1");

            ChangeSet set = HistoryManager.BuildRollback(_history.List(_target), 1, _target);

            Assert.IsFalse(set.HasApplicable);
        }

        [TestMethod]
        public void History_IsFilteredByTarget()
        {
            Write(_source, "A.dll", "a");
            Update();

            Assert.AreEqual(1, _history.List(_target).Count);
            Assert.AreEqual(0, _history.List(Path.Combine(_root, "other")).Count);
        }

        [TestMethod]
        public void Csv_RoundTripsQuotedFields()
        {
            string line = string.Join(",", FileUtils.QuoteCsv("a,b"), FileUtils.QuoteCsv("say \"hi\""), FileUtils.QuoteCsv(@"dir\file.txt"));
            CollectionAssert.AreEqual(new[] { "a,b", "say \"hi\"", @"dir\file.txt" }, FileUtils.SplitCsvLine(line));
        }
    }
}
