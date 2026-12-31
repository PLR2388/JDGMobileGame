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
    /// F64.R1: the assets of Bloue touche, Quart de smiley sur la main, Filtre dégueulasse FMV and Convocation au lycée name
    /// the ability the game runs for them. The asset stores numbers, so each test reads the name the game reads: ToString()
    /// of each value of the list field EffectAbilities, found by reflection. A card whose asset holds no ability reads as
    /// "(none)".
    /// </summary>
    [TestFixture]
    public class FourEffectCardNamesAcceptanceTests
    {
        private const string CardFolder = "Assets/Resources/Cards";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        [Test]
        public void test_f64_1_BloueTouche_NamesItsAbility()
        {
            // Arrange, Act, Assert
            Check("Bloue touche", new[] { "LimitHandCardTo5" });
        }

        [Test]
        public void test_f64_2_QuartDeSmileySurLaMain_NamesItsAbility()
        {
            // Arrange, Act, Assert
            Check("Quart de smiley sur la main", new[] { "DivideDEFOpponentBy2" });
        }

        [Test]
        public void test_f64_3_FiltreDegueulasseFmv_NamesItsAbility()
        {
            // Arrange, Act, Assert
            Check("Filtre dégueulasse FMV", new[] { "CancelFieldCardEffects" });
        }

        [Test]
        public void test_f64_4_ConvocationAuLycee_NamesItsAbility()
        {
            // Arrange, Act, Assert
            Check("Convocation au lycée", new[] { "ApplyFamilyFieldToInvocations" });
        }

        [Test]
        public void test_BlagueInterdite_NamesItsAbility()
        {
            // Arrange, Act, Assert
            Check("Blague interdite", new[] { "ForbidContreThisTurn" });
        }

        [Test]
        public void test_AttaqueDeLaTourEiffel_NamesItsAbility()
        {
            // Arrange, Act, Assert
            Check("Attaque de la tour Eiffel", new[] { "CombineTwoInvocations" });
        }

        /// <summary>One line per fault, all in one assertion.</summary>
        private static void Check(string card, string[] expected)
        {
            var failures = new List<string>();
            var asset = FindCardAsset(card);
            if (asset == null)
            {
                failures.Add($"{card}: no asset in {CardFolder}");
            }
            else if (!TryReadNames(asset, "EffectAbilities", out var found))
            {
                failures.Add($"{card}: no field EffectAbilities");
            }
            else if (!found.SequenceEqual(expected))
            {
                failures.Add($"{card}: EffectAbilities: {Join(found)}, expected {Join(expected)}");
            }

            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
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
            if (!TryGetField(asset, field, out var value)) return false;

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

        /// <summary>Composed form, every kind of space (non-breaking ones too) read as a plain one.</summary>
        private static string Normalize(string text) =>
            new string(text.Normalize(NormalizationForm.FormC).Select(letter => char.IsWhiteSpace(letter) ? ' ' : letter).ToArray());
    }
}
