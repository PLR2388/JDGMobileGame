using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace JDG.PlayMode.Tests
{
    /// <summary>
    /// EnumGenerator sits in the _preload scene and writes C# files into the source tree. A built game has no
    /// source tree: on a phone "Assets/..." resolves to "/Assets/...", which does not exist, and every start
    /// logged a DirectoryNotFoundException.
    /// </summary>
    [TestFixture]
    public class EnumGeneratorTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        [Test]
        public void Awake_WritesNothingAndDoesNotThrow_WhenTheSourceFolderIsAbsent()
        {
            var absentFolder = Path.Combine(Path.GetTempPath(), "jdg-no-source-tree-" + Guid.NewGuid().ToString("N"));
            var gameObject = new GameObject("EnumGenerator");
            try
            {
                // Unity does not call Awake in Edit Mode, so the test calls it once the folder is set.
                var generator = gameObject.AddComponent<EnumGenerator>();
                typeof(EnumGenerator).GetField("outputFolder", PrivateInstance).SetValue(generator, absentFolder);

                Assert.DoesNotThrow(() => typeof(EnumGenerator).GetMethod("Awake", PrivateInstance).Invoke(generator, null));
                Assert.IsFalse(Directory.Exists(absentFolder), "the generator created its folder");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }
    }
}
