using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using Newtonsoft.Json.Linq;

/// <summary>
/// Responsible for generating enums and associated mappings from JSON localization data.
/// </summary>
public class EnumGenerator: MonoBehaviour
{
    StringBuilder enumBuilder = new StringBuilder();
    StringBuilder mappingBuilder = new StringBuilder();
    private readonly List<(string Name, string Key)> entries = new List<(string Name, string Key)>();

    // Where the generated files go: the source tree of the project, which only the editor has.
    private string outputFolder = "Assets/_Scripts/Systems/Generated";

    /// <summary>
    /// Called when the script instance is being loaded.
    /// </summary>
    void Awake()
    {
        // A built game has no source tree (on a phone the folder resolves to /Assets/...): nothing to generate there.
        if (!Directory.Exists(outputFolder)) return;

        GenerateEnumFromJson();
    }
    
    /// <summary>
    /// Generates an enum and its associated mappings from the JSON localization data.
    /// </summary>
    private void GenerateEnumFromJson()
    {
        TextAsset jsonFile = Resources.Load<TextAsset>("Localization/fr");
        JObject jsonObject = JObject.Parse(jsonFile.text);

        GenerateEnumAndMapping(jsonObject);
        BuildOutput();
        SaveToFile();
    }

    /// <summary>
    /// Writes the entries in the order of the enum already on disk; a key new to fr.json goes last, so that
    /// no existing value of the enum moves when a key is added.
    /// </summary>
    private void BuildOutput()
    {
        var path = outputFolder + "/LocalizationKeys.cs";
        var existing = File.Exists(path)
            ? File.ReadAllLines(path).Select(line => line.Trim().TrimStart('{').Trim()).Where(line => line.EndsWith(",")).Select(line => line.TrimEnd(',')).ToList()
            : new List<string>();

        // OrderBy is stable: the new keys stay in the order of fr.json
        foreach (var (name, key) in entries.OrderBy(entry => existing.IndexOf(entry.Name) is var index && index >= 0 ? index : int.MaxValue))
        {
            enumBuilder.AppendLine($"    {name},");
            mappingBuilder.AppendLine($"        {{ LocalizationKeys.{name}, \"{key}\" }},");
        }
    }

    /// <summary>
    /// Recursively generates enum values and associated mappings for a given JSON object.
    /// </summary>
    /// <param name="jsonObject">The JSON object to parse.</param>
    /// <param name="parentKey">The parent key (if any) for nested properties.</param>
    private void GenerateEnumAndMapping(JObject jsonObject, string parentKey = "")
    {
        foreach (var property in jsonObject.Properties())
        {
            string currentKey = string.IsNullOrEmpty(parentKey) ? property.Name : $"{parentKey}.{property.Name}";

            if (property.Value.Type == JTokenType.Object)
            {
                GenerateEnumAndMapping((JObject)property.Value, currentKey);
            }
            else
            {
                entries.Add((currentKey.ToUpper().Replace(".", "_"), currentKey));
            }
        }
    }
    
    /// <summary>
    /// Saves the generated enum and its associated mappings to their respective .cs files.
    /// </summary>
    private void SaveToFile()
    {
        enumBuilder.Insert(0, "public enum LocalizationKeys\n{");
        enumBuilder.AppendLine("}");

        mappingBuilder.Insert(0, "using System.Collections.Generic;\n\npublic static class LocalizationKeyStrings\n{\n    public static Dictionary<LocalizationKeys, string> KeyMappings = new Dictionary<LocalizationKeys, string>\n    {");
        mappingBuilder.AppendLine("    };\n}");

        // Save these strings to .cs files or use them however you prefer.
        File.WriteAllText(outputFolder + "/LocalizationKeys.cs", enumBuilder.ToString());
        File.WriteAllText(outputFolder + "/LocalizationKeyStrings.cs", mappingBuilder.ToString());
    }

}