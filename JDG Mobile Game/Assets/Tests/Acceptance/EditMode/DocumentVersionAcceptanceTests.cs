using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace JDG.Acceptance.EditMode
{
    /// <summary>
    /// F54.1: CLAUDE.md, README.md and JDG Mobile Game/GETTING_STARTED.md tell a contributor to install Unity 6000.7.0f1,
    /// and none of them names 6000.0.60f1 or 6000.4.1f1. The documents are read as files; the current directory is the Unity project folder.
    /// </summary>
    [TestFixture]
    public class DocumentVersionAcceptanceTests
    {
        private const string EditorVersion = "6000.7.0f1";

        private static readonly string[] DocumentPaths =
        {
            "CLAUDE.md",
            "README.md",
            "JDG Mobile Game/GETTING_STARTED.md",
        };

        private static readonly string[] RetiredVersions =
        {
            "6000.0.60f1",
            "6000.4.1f1",
        };

        [Test]
        public void test_f54_1_Documents_NameEditor6000_7_0f1()
        {
            // Arrange
            var failures = new List<string>();

            // Act
            foreach (var document in DocumentPaths)
            {
                var lines = ReadDocument(document, failures);
                if (lines == null) continue;

                var names = false;
                foreach (var line in lines)
                {
                    if (line.Contains(EditorVersion, System.StringComparison.Ordinal))
                    {
                        names = true;
                        break;
                    }
                }

                if (!names) failures.Add($"{document}: does not name {EditorVersion}");
            }

            // Assert
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        [Test]
        public void test_f54_1_Documents_DoNotNameRetiredVersions()
        {
            // Arrange
            var failures = new List<string>();

            // Act
            foreach (var document in DocumentPaths)
            {
                var lines = ReadDocument(document, failures);
                if (lines == null) continue;

                for (var i = 0; i < lines.Length; i++)
                {
                    foreach (var retired in RetiredVersions)
                    {
                        if (lines[i].Contains(retired, System.StringComparison.Ordinal))
                        {
                            failures.Add($"{document}:{i + 1}: names {retired}");
                        }
                    }
                }
            }

            // Assert
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        private static string[] ReadDocument(string document, List<string> failures)
        {
            var fullPath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", document));
            if (!File.Exists(fullPath))
            {
                failures.Add($"{document}: file not found ({fullPath})");
                return null;
            }

            return File.ReadAllLines(fullPath, Encoding.UTF8);
        }
    }
}
