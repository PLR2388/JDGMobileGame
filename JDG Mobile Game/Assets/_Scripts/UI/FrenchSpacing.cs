using TMPro;

/// <summary>
/// Keeps the French signs with their word: a line never starts with « ! », « ? », « : », « ; », « € » or a closing quotation mark,
/// and never ends with an opening one, nor with a number that counts the next word, nor inside a word with a hyphen. Only what is drawn changes, one character for one: the text of the component keeps its
/// ordinary spaces, and so do the names of the cards, which the game compares.
/// </summary>
public sealed class FrenchSpacing : ITextPreprocessor
{
    private const char NonBreakingSpace = (char)0xA0;
    private const char NonBreakingHyphen = (char)0x2011;
    private const string SignsAfterASpace = "!?:;»€";

    public string PreprocessText(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;

        var drawn = text.ToCharArray();
        var quoted = false; // a straight mark opens or closes in turn; the last one may be alone while the text is being written
        for (var i = 0; i < drawn.Length; i++)
        {
            if (drawn[i] == '"') quoted = !quoted;
            if (drawn[i] != ' ' && drawn[i] != '-') continue;

            var before = i > 0 ? drawn[i - 1] : default;
            var after = i + 1 < drawn.Length ? drawn[i + 1] : default;
            if (drawn[i] == '-')
            {
                if (char.IsLetterOrDigit(before) && char.IsLetterOrDigit(after)) drawn[i] = NonBreakingHyphen;
                continue;
            }

            if (SignsAfterASpace.IndexOf(after) >= 0 || before == '«' || (quoted && (before == '"' || after == '"'))
                || (char.IsDigit(before) && char.IsLetter(after)))
            {
                drawn[i] = NonBreakingSpace;
            }
        }

        return new string(drawn);
    }
}
