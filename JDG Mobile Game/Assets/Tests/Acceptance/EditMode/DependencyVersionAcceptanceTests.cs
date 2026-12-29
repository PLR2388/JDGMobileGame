using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEditor;

namespace JDG.Acceptance.EditMode
{
    /// <summary>
    /// F55.3: NSubstitute 6.2.0, Castle.Core 5.2.1 and System.Diagnostics.EventLog 4.7.0 sit in Assets/Plugins/Testing,
    /// enabled for the Editor only. The plugins are reached through files, UnityEditor and reflection, never through a reference.
    /// </summary>
    [TestFixture]
    public class DependencyVersionAcceptanceTests
    {
        private const string PluginFolder = "Assets/Plugins/Testing";
        private const string NSubstituteSha256 = "4785cfd8dd3205cbe5012b63aa0e5943cefdcdb6676ed877c33108bfd310d04d";
        private const string CastleCoreSha256 = "138f9b3ad0e41580f5f818f87ffd8c3c5adfd261dbda7193082a882ab34ec7c1";
        private const string EventLogSha256 = "10997f3bd7b4b4afbeb1a4e5fb118977de11a6696f968c0df22071b2052f512a";

        private static readonly string[] PluginFiles =
        {
            "NSubstitute.dll",
            "Castle.Core.dll",
            "System.Diagnostics.EventLog.dll",
        };

        [Test]
        public void test_f55_3_TestingPlugins_AreTheLatestBuilds()
        {
            // Arrange
            var expected = new (string File, string Sha256, string Package)[]
            {
                ("NSubstitute.dll", NSubstituteSha256, "NSubstitute 6.2.0"),
                ("Castle.Core.dll", CastleCoreSha256, "Castle.Core 5.2.1"),
                ("System.Diagnostics.EventLog.dll", EventLogSha256, "System.Diagnostics.EventLog 4.7.0"),
            };
            var failures = new List<string>();

            // Act
            foreach (var plugin in expected)
            {
                var path = $"{PluginFolder}/{plugin.File}";
                var fullPath = Path.GetFullPath(path);
                if (!File.Exists(fullPath))
                {
                    failures.Add($"{path}: file not found ({fullPath})");
                    continue;
                }

                var found = Sha256Hex(fullPath);
                if (found != plugin.Sha256)
                {
                    failures.Add($"{path}: SHA256 {found}, expected {plugin.Sha256} ({plugin.Package})");
                }
            }

            // Assert
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        [Test]
        public void test_f55_3_TestingPlugins_AreEnabledForTheEditorOnly()
        {
            // Arrange
            var failures = new List<string>();

            // Act
            foreach (var file in PluginFiles)
            {
                var path = $"{PluginFolder}/{file}";
                var importer = AssetImporter.GetAtPath(path) as PluginImporter;
                if (importer == null)
                {
                    failures.Add($"{path}: no plugin importer");
                    continue;
                }

                if (!importer.GetCompatibleWithEditor()) failures.Add($"{path}: not enabled for the Editor");
                if (importer.GetCompatibleWithPlatform(BuildTarget.Android)) failures.Add($"{path}: enabled for Android");
            }

            // Assert
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        [Test]
        public void test_f55_3_Editor_HasLoadedNSubstituteAndCastleCore()
        {
            // Arrange
            var expected = new[] { "NSubstitute", "Castle.Core" };
            var failures = new List<string>();

            // Act
            var loaded = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetName().Name).ToList();
            foreach (var name in expected)
            {
                if (!loaded.Contains(name)) failures.Add($"{name}: not loaded by the editor");
            }

            // Assert
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        private static string Sha256Hex(string fullPath)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(fullPath))
            {
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            }
        }
    }
}
