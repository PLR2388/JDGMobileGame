using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace JDG.Acceptance.EditMode
{
    /// <summary>
    /// F63.1 to F63.4: the assets of Le Hobbit, Théodule, David Gnouf and Dresseur de Bidulmon name the abilities and the
    /// families of 2.1.1 (the families renumbered as F56 does). The assets store numbers and the enums changed their order
    /// after 2.1.1, so each test reads the name the game reads: ToString() of each value of the asset, found by reflection.
    /// </summary>
    [TestFixture]
    public class FourInvocationNamesAcceptanceTests
    {
        private const string CardFolder = "Assets/Resources/Cards";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        [Test]
        public void test_f63_1_LeHobbit_NamesItsAbilityAndFamily()
        {
            // Arrange, Act, Assert
            Check("Le Hobbit", new[] { "GetForetElfesSylvains" }, new[] { "Rpg" });
        }

        [Test]
        public void test_f63_2_Theodule_NamesItsAbilityAndFamily()
        {
            // Arrange, Act, Assert
            Check("Théodule", new[] { "Draw2Cards" }, new[] { "HardCorner" });
        }

        [Test]
        public void test_f63_3_DavidGnouf_KeepsItsAbilityAndNamesItsFamily()
        {
            // Arrange, Act, Assert
            Check("David Gnouf", new[] { "Win1Atk1DefDeveloper" }, new[] { "Developer" });
        }

        [Test]
        public void test_f63_4_DresseurDeBidulmon_KeepsItsAbilityAndNamesItsFamilies()
        {
            // Arrange, Act, Assert
            Check("Dresseur de Bidulmon", new[] { "Win1ATK1DefJaponWith2ATK2DEFCondition" }, new[] { "Japan", "Monster" });
        }

        /// <summary>One line per fault, all in one assertion.</summary>
        private static void Check(string card, string[] abilities, string[] families)
        {
            var failures = new List<string>();
            var asset = FindCardAsset(card);
            if (asset == null)
            {
                failures.Add($"{card}: no asset in {CardFolder}");
            }
            else
            {
                CompareField(card, asset, "Abilities", abilities, failures);
                CompareField(card, asset, "Families", families, failures);
            }

            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        private static void CompareField(string card, ScriptableObject asset, string field, string[] expected, List<string> failures)
        {
            if (!TryReadNames(asset, field, out var found))
            {
                failures.Add($"{card}: no field {field}");
                return;
            }

            if (!found.SequenceEqual(expected)) failures.Add($"{card}: {field}: {Join(found)}, expected {Join(expected)}");
        }

        private static ScriptableObject FindCardAsset(string card)
        {
            var wanted = Normalize(card);
            foreach (var guid in AssetDatabase.FindAssets("t:ScriptableObject", new[] { CardFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (Normalize(Path.GetFileNameWithoutExtension(path)) != wanted) continue;

                var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                if (asset != null) return asset;
            }

            return null;
        }

        /// <summary>The names the game reads in this field; false when the type of the asset has no such field.</summary>
        private static bool TryReadNames(object asset, string field, out string[] names)
        {
            names = new string[0];
            object owner = asset;
            if (field == "Families" && !TryGetField(asset, "_invocationCardStats", out owner)) return false;
            if (owner == null || !TryGetField(owner, field, out var value)) return false;

            if (value == null) return true;
            if (value is IEnumerable list && !(value is string))
            {
                names = list.Cast<object>().Select(each => each?.ToString() ?? "(null)").ToArray();
            }
            else
            {
                names = new[] { value.ToString() };
            }

            return true;
        }

        private static bool TryGetField(object owner, string name, out object value)
        {
            for (var type = owner.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name, AnyInstance | BindingFlags.DeclaredOnly);
                if (field == null) continue;
                value = field.GetValue(owner);
                return true;
            }

            value = null;
            return false;
        }

        private static string Join(string[] names) => names.Length == 0 ? "(none)" : string.Join(", ", names);

        private static string Normalize(string text) => text.Normalize(NormalizationForm.FormC);
    }
}
