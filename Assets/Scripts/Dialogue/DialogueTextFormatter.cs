using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Runtime snapshot used for dialogue token substitution.
/// </summary>
public readonly struct DialogueTokenContext
{
    public const string DefaultFirstNameFallback = "Избиратель";
    public const string DefaultVotedCandidateFallback = "кандидат";

    public readonly string FirstName;
    public readonly IReadOnlyList<CandidateData> Candidates;
    public readonly CandidateData VotedCandidate;

    public DialogueTokenContext(
        string firstName,
        IReadOnlyList<CandidateData> candidates,
        CandidateData votedCandidate = null)
    {
        FirstName = firstName;
        Candidates = candidates;
        VotedCandidate = votedCandidate;
    }

    public static DialogueTokenContext FromRuntime()
    {
        PlayerData playerData = PlayerData.Instance;
        string firstName = playerData != null ? playerData.firstName : null;

        ElectionSession session = ElectionSession.Instance;
        IReadOnlyList<CandidateData> candidates = session != null ? session.SelectedCandidates : null;
        CandidateData voted = session != null && session.BallotResult != null
            ? session.BallotResult.SelectedCandidate
            : null;

        return new DialogueTokenContext(firstName, candidates, voted);
    }
}

/// <summary>
/// Resolves runtime tokens in dialogue body and speaker names before <c>&lt;kw&gt;</c> formatting
/// and typewriter character counting.
/// Supported tokens:
/// <list type="bullet">
/// <item><c>{firstName}</c> — player's first name (fallback: "Избиратель").</item>
/// <item><c>{candidateCount}</c> — number of active candidates in <see cref="ElectionSession"/> (fallback: "0").</item>
/// <item><c>{candidate:N}</c> — 1-based candidate DisplayName in alphabetical session order (fallback: "Кандидат №N").</item>
/// <item><c>{candidateFull:N}</c> — 1-based candidate FullName (fallback: "Кандидат №N").</item>
/// <item><c>{candidateLast:N}</c> — 1-based candidate LastName (fallback: "Кандидат №N").</item>
/// <item><c>{votedCandidate}</c> — DisplayName of candidate voted for (fallback: "кандидат").</item>
/// </list>
/// Unknown tokens stay visible as authored and log one warning per unique token per session.
/// </summary>
public static class DialogueTextFormatter
{
    private static readonly Regex TokenRegex = new Regex(@"{([^{}]+)}", RegexOptions.Compiled);
    private static readonly HashSet<string> WarnedUnknownTokens = new HashSet<string>(StringComparer.Ordinal);

    public static string FormatBody(string body)
    {
        return FormatBody(body, DialogueTokenContext.FromRuntime());
    }

    public static string FormatBody(string body, DialogueTokenContext context)
    {
        string resolved = ResolveTokens(body, context);
        return DialogueKeywordFormatter.Format(resolved);
    }

    public static string FormatSpeaker(string speaker)
    {
        return FormatSpeaker(speaker, DialogueTokenContext.FromRuntime());
    }

    public static string FormatSpeaker(string speaker, DialogueTokenContext context)
    {
        return ResolveTokens(speaker, context);
    }

    public static string ResolveTokens(string text)
    {
        return ResolveTokens(text, DialogueTokenContext.FromRuntime());
    }

    public static string ResolveTokens(string text, DialogueTokenContext context)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('{') < 0)
            return text ?? string.Empty;

        return TokenRegex.Replace(text, match => EvaluateToken(match, context));
    }

    public static void ResetUnknownTokenWarnings()
    {
        WarnedUnknownTokens.Clear();
    }

    private static string EvaluateToken(Match match, DialogueTokenContext context)
    {
        string raw = match.Groups[1].Value.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            WarnUnknown(match.Value);
            return match.Value;
        }

        if (raw.Equals("firstName", StringComparison.OrdinalIgnoreCase))
        {
            return !string.IsNullOrWhiteSpace(context.FirstName)
                ? context.FirstName.Trim()
                : DialogueTokenContext.DefaultFirstNameFallback;
        }

        if (raw.Equals("candidateCount", StringComparison.OrdinalIgnoreCase))
        {
            int count = context.Candidates != null ? context.Candidates.Count : 0;
            return count.ToString(CultureInfo.InvariantCulture);
        }

        if (raw.Equals("votedCandidate", StringComparison.OrdinalIgnoreCase))
        {
            if (context.VotedCandidate != null && !string.IsNullOrWhiteSpace(context.VotedCandidate.DisplayName))
                return context.VotedCandidate.DisplayName;
            return DialogueTokenContext.DefaultVotedCandidateFallback;
        }

        int colon = raw.IndexOf(':');
        if (colon > 0)
        {
            string prefix = raw.Substring(0, colon).Trim();
            string arg = raw.Substring(colon + 1).Trim();
            if (int.TryParse(arg, NumberStyles.Integer, CultureInfo.InvariantCulture, out int oneBased) && oneBased >= 1)
            {
                if (prefix.Equals("candidate", StringComparison.OrdinalIgnoreCase))
                    return ResolveCandidate(context.Candidates, oneBased, CandidateNameFormat.Display);
                if (prefix.Equals("candidateFull", StringComparison.OrdinalIgnoreCase))
                    return ResolveCandidate(context.Candidates, oneBased, CandidateNameFormat.Full);
                if (prefix.Equals("candidateLast", StringComparison.OrdinalIgnoreCase))
                    return ResolveCandidate(context.Candidates, oneBased, CandidateNameFormat.Last);
            }
        }

        WarnUnknown(match.Value);
        return match.Value;
    }

    private enum CandidateNameFormat
    {
        Display,
        Full,
        Last
    }

    private static string ResolveCandidate(
        IReadOnlyList<CandidateData> candidates,
        int oneBasedIndex,
        CandidateNameFormat format)
    {
        string fallback = "Кандидат №" + oneBasedIndex.ToString(CultureInfo.InvariantCulture);
        if (candidates == null || oneBasedIndex < 1 || oneBasedIndex > candidates.Count)
            return fallback;

        CandidateData candidate = candidates[oneBasedIndex - 1];
        if (candidate == null)
            return fallback;

        string value;
        switch (format)
        {
            case CandidateNameFormat.Full:
                value = candidate.FullName;
                break;
            case CandidateNameFormat.Last:
                value = !string.IsNullOrWhiteSpace(candidate.LastName) ? candidate.LastName : candidate.DisplayName;
                break;
            default:
                value = candidate.DisplayName;
                break;
        }

        return !string.IsNullOrWhiteSpace(value) ? value : fallback;
    }

    private static void WarnUnknown(string token)
    {
        if (WarnedUnknownTokens.Add(token))
            Debug.LogWarning("[DialogueTextFormatter] Unknown dialogue token: " + token);
    }
}
