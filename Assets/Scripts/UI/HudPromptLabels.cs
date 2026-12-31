using System.Text.RegularExpressions;

/// <summary>
/// Helpers for HUD action prompts such as "[E] Подобрать" or "[ЛКМ] Осмотреть".
/// Parsing mirrors <see cref="VsKeyHint"/>: the key cap comes from the input binding, so only the label is kept.
/// </summary>
public static class HudPromptLabels
{
    private static readonly Regex KeyPrefix = new Regex(@"^\s*\[(?<key>[^\]]+)\]\s*(?<label>.*)$", RegexOptions.Compiled);

    /// <summary>Returns the action label without the leading "[key]" part; falls back to the trimmed prompt.</summary>
    public static string LabelFromPrompt(string prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
            return string.Empty;

        string trimmed = prompt.Trim();
        var match = KeyPrefix.Match(trimmed);
        if (!match.Success)
            return trimmed;

        string label = match.Groups["label"].Value.Trim();
        return string.IsNullOrEmpty(label) ? trimmed : label;
    }
}
