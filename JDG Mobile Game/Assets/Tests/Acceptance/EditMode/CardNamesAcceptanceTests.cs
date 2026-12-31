using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
    /// F56.1: each card asset of Assets/Resources/Cards names, in its fields Abilities, EffectAbilities, EquipmentAbilities,
    /// FieldAbilities, Families and family, the same names in the same order as card-names-2.1.1.json (the table of 2.1.1,
    /// copied beside this file with jdg-vendor). The assets store numbers and five enums changed their order after 2.1.1,
    /// so the test reads the name the game reads: ToString() of each value of the asset, found by reflection.
    /// Each test also checks the copy of the table (158 cards, none of the 8 left to F63 and F64): a table that is
    /// already right proves nothing alone, so its check rides on the tests that fail until the assets are repaired.
    /// </summary>
    [TestFixture]
    public class CardNamesAcceptanceTests
    {
        private const string TableFile = "card-names-2.1.1.json";
        private const string TablePath = "Assets/Tests/Acceptance/EditMode/card-names-2.1.1.json";
        private const string CardFolder = "Assets/Resources/Cards";
        private const int CardCount = 158;
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private static readonly string[] LeftToF63AndF64 =
        {
            "Bloue touche", "Convocation au lycée", "David Gnouf", "Dresseur de Bidulmon",
            "Filtre dégueulasse FMV", "Le Hobbit", "Quart de smiley sur la main", "Théodule",
        };

        // The table says Earn1ATKAndMinus1DEF, which contradicts the text of the card ("+1 ATQ et +1 DEF") and its 2.1.1 asset.
        private static readonly (string Card, string Field, string[] Names)[] Corrections =
        {
            ("Merde magique en plastique rose", "EquipmentAbilities", new[] { "Earn1ATKAnd1DEF" }),
            // The 2.1.1 asset had no ability; its text fetches Canard-signal, playable since 2.2 (owner, 2026-12-30)
            ("Inspecteur Magret", "Abilities", new[] { "GetCanardSignal" }),
            // The 2.1.1 asset had no ability; its text cancels the bonus effect of the invocation that wears it
            ("Un bon tuyau", "EquipmentAbilities", new[] { "CancelInvocationAbility" }),
            // No ability in 2.1.1, where no Contre card could be played
            ("Blague interdite", "EffectAbilities", new[] { "ForbidContreThisTurn" }),
            // No ability in 2.1.1 either
            ("Attaque de la tour Eiffel", "EffectAbilities", new[] { "CombineTwoInvocations" }),
        };

        [Test]
        public void test_f56_1_CardAssets_NameThe2_1_1Abilities()
        {
            // Arrange
            var failures = new List<string>();
            var table = ReadTable(failures);

            // Act
            if (table != null) CompareField(table, "Abilities", failures);

            // Assert
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        [Test]
        public void test_f56_1_CardAssets_NameThe2_1_1EffectAbilities()
        {
            // Arrange
            var failures = new List<string>();
            var table = ReadTable(failures);

            // Act
            if (table != null) CompareField(table, "EffectAbilities", failures);

            // Assert
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        [Test]
        public void test_f56_1_CardAssets_NameThe2_1_1EquipmentAbilities()
        {
            // Arrange
            var failures = new List<string>();
            var table = ReadTable(failures);

            // Act
            if (table != null) CompareField(table, "EquipmentAbilities", failures);

            // Assert
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        [Test]
        public void test_f56_1_CardAssets_NameThe2_1_1FieldAbilities()
        {
            // Arrange
            var failures = new List<string>();
            var table = ReadTable(failures);

            // Act
            if (table != null) CompareField(table, "FieldAbilities", failures);

            // Assert
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        [Test]
        public void test_f56_1_CardAssets_NameThe2_1_1Families()
        {
            // Arrange
            var failures = new List<string>();
            var table = ReadTable(failures);

            // Act
            if (table != null) CompareField(table, "Families", failures);

            // Assert
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        [Test]
        public void test_f56_1_CardAssets_NameThe2_1_1FieldFamily()
        {
            // Arrange
            var failures = new List<string>();
            var table = ReadTable(failures);

            // Act
            if (table != null) CompareField(table, "family", failures);

            // Assert
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        /// <summary>Reads the copy of the table; adds a line per fault of the copy. Null when it cannot be read at all.</summary>
        private static List<(string Card, Dictionary<string, string[]> Fields)> ReadTable(List<string> failures)
        {
            var fullPath = Path.GetFullPath(TablePath);
            if (!File.Exists(fullPath))
            {
                failures.Add($"{TableFile}: file not found ({fullPath})");
                return null;
            }

            List<(string Card, Dictionary<string, string[]> Fields)> table;
            try
            {
                table = new TableReader(File.ReadAllText(fullPath, Encoding.UTF8)).Read();
            }
            catch (FormatException error)
            {
                failures.Add($"{TableFile}: not a table of card names ({error.Message})");
                return null;
            }

            if (table.Count != CardCount) failures.Add($"{TableFile}: {table.Count} cards, expected {CardCount}");
            var left = LeftToF63AndF64.Select(Normalize).ToList();
            foreach (var entry in table)
            {
                if (left.Contains(Normalize(entry.Card)))
                {
                    failures.Add($"{TableFile}: names {entry.Card}, which is left to F63 and F64");
                }
            }

            return table;
        }

        private static void CompareField(List<(string Card, Dictionary<string, string[]> Fields)> table, string field, List<string> failures)
        {
            var assets = FindCardAssets();
            foreach (var entry in table)
            {
                var expected = ExpectedNames(entry.Card, entry.Fields, field);
                if (!assets.TryGetValue(Normalize(entry.Card), out var asset))
                {
                    failures.Add($"{entry.Card}: no asset in {CardFolder}");
                    continue;
                }

                if (!TryReadNames(asset, field, out var found))
                {
                    if (expected.Length > 0) failures.Add($"{entry.Card}: no field {field}");
                    continue;
                }

                if (!found.SequenceEqual(expected))
                {
                    failures.Add($"{entry.Card}: {field}: {Join(found)}, expected {Join(expected)}");
                }
            }
        }

        private static string[] ExpectedNames(string card, Dictionary<string, string[]> fields, string field)
        {
            foreach (var correction in Corrections)
            {
                if (Normalize(correction.Card) == Normalize(card) && correction.Field == field) return correction.Names;
            }

            return fields.TryGetValue(field, out var names) ? names : new string[0];
        }

        private static Dictionary<string, ScriptableObject> FindCardAssets()
        {
            var assets = new Dictionary<string, ScriptableObject>();
            foreach (var guid in AssetDatabase.FindAssets("t:ScriptableObject", new[] { CardFolder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                var key = Normalize(Path.GetFileNameWithoutExtension(path));
                if (asset != null && !assets.ContainsKey(key)) assets[key] = asset;
            }

            return assets;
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

        /// <summary>Reads one shape of JSON: an object of card → object of field → array of strings.</summary>
        private sealed class TableReader
        {
            private readonly string _text;
            private int _position;

            public TableReader(string text)
            {
                _text = text;
            }

            public List<(string Card, Dictionary<string, string[]> Fields)> Read()
            {
                var cards = new List<(string Card, Dictionary<string, string[]> Fields)>();
                ReadObject(() =>
                {
                    var card = _lastKey;
                    cards.Add((card, ReadFields()));
                });
                SkipSpace();
                if (_position < _text.Length) throw Fault("text after the table");
                return cards;
            }

            private string _lastKey;

            private Dictionary<string, string[]> ReadFields()
            {
                var fields = new Dictionary<string, string[]>();
                ReadObject(() => fields[_lastKey] = ReadStrings());
                return fields;
            }

            /// <summary>Walks the members of an object; the key of each member is in _lastKey when the action runs.</summary>
            private void ReadObject(Action readValue)
            {
                Expect('{');
                SkipSpace();
                if (TryTake('}')) return;
                do
                {
                    SkipSpace();
                    var key = ReadString();
                    SkipSpace();
                    Expect(':');
                    SkipSpace();
                    _lastKey = key;
                    readValue();
                    SkipSpace();
                }
                while (TryTake(','));
                Expect('}');
            }

            private string[] ReadStrings()
            {
                var strings = new List<string>();
                Expect('[');
                SkipSpace();
                if (TryTake(']')) return strings.ToArray();
                do
                {
                    SkipSpace();
                    strings.Add(ReadString());
                    SkipSpace();
                }
                while (TryTake(','));
                Expect(']');
                return strings.ToArray();
            }

            private string ReadString()
            {
                Expect('"');
                var text = new StringBuilder();
                while (true)
                {
                    if (_position >= _text.Length) throw Fault("a string is not closed");
                    var c = _text[_position++];
                    if (c == '"') return text.ToString();
                    if (c != '\\')
                    {
                        text.Append(c);
                        continue;
                    }

                    if (_position >= _text.Length) throw Fault("a string is not closed");
                    var escaped = _text[_position++];
                    switch (escaped)
                    {
                        case '"': case '\\': case '/': text.Append(escaped); break;
                        case 'b': text.Append('\b'); break;
                        case 'f': text.Append('\f'); break;
                        case 'n': text.Append('\n'); break;
                        case 'r': text.Append('\r'); break;
                        case 't': text.Append('\t'); break;
                        case 'u':
                            if (_position + 4 > _text.Length
                                || !int.TryParse(_text.Substring(_position, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                            {
                                throw Fault("a \\u escape is not four hexadecimal digits");
                            }

                            text.Append((char)code);
                            _position += 4;
                            break;
                        default: throw Fault($"unknown escape \\{escaped}");
                    }
                }
            }

            private void SkipSpace()
            {
                while (_position < _text.Length && char.IsWhiteSpace(_text[_position])) _position++;
            }

            private bool TryTake(char c)
            {
                if (_position < _text.Length && _text[_position] == c)
                {
                    _position++;
                    return true;
                }

                return false;
            }

            private void Expect(char c)
            {
                SkipSpace();
                if (!TryTake(c)) throw Fault($"expected '{c}'");
            }

            private FormatException Fault(string reason) => new FormatException($"{reason} at character {_position}");
        }
    }
}
