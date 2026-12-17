using Microsoft.VisualStudio.TestTools.UnitTesting;
using ProgramUpdater.Utilities;
using System.IO;

namespace ProgramAgentTests
{
    [TestClass]
    public class ProgramAgentTests
    {
        [TestMethod]
        public void TestGetSha256()
        {
            string path = "test_hash.txt";
            File.WriteAllText(path, "hello world");
            try
            {
                string hash = FileUtils.GetSha256(path);
                Assert.AreEqual("b94d27b9934d3e08a52e52d7da7dabfac484efe37a5380ee9088f7ace2efcde9", hash, "SHA256 calculation failed");
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [TestMethod]
        public void TestEscapeCsv()
        {
            Assert.AreEqual("normal", FileUtils.EscapeCsv("normal"));
            Assert.AreEqual("\"with,comma\"", FileUtils.EscapeCsv("with,comma"));
            Assert.AreEqual("\"with\"\"quote\"", FileUtils.EscapeCsv("with\"quote"));
            Assert.AreEqual("C:/Path/Backslash", FileUtils.EscapeCsv("C:\\Path\\Backslash"));
        }
    }
}