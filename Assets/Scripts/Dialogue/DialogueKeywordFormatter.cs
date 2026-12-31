using System.Text.RegularExpressions;

/// <summary>Turns authored &lt;kw&gt;слово&lt;/kw&gt; tags into TMP rich text (yellow Nunito Black).</summary>
public static class DialogueKeywordFormatter
{
    public const string KeywordFontName = "Nunito SDF Black";
    public const string KeywordMaterialName = "Nunito SDF Black Dialogue";
    public const string KeywordColor = "#FDE047";

    private static readonly Regex Pair = new Regex("<kw>(.*?)</kw>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
    private static readonly Regex Stray = new Regex("</?kw>", RegexOptions.IgnoreCase);

    private static readonly string Replacement =
        "<font=\"" + KeywordFontName + "\" material=\"" + KeywordMaterialName + "\">" +
        "<color=" + KeywordColor + ">$1</color></font>";

    public static string Format(string body)
    {
        if (string.IsNullOrEmpty(body))
            return string.Empty;
        return Stray.Replace(Pair.Replace(body, Replacement), string.Empty);
    }
}
