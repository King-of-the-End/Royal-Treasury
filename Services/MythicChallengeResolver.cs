using System.Globalization;
using System.Text.RegularExpressions;
using Website_of_Everything.Models;

namespace Website_of_Everything.Services;

/// <summary>
/// Adds post-Mythic-Awakening XP metadata to stat blocks that lack explicit
/// mythic_challenge_rating tags. XP-equivalent CR is *not* a recalculated
/// defensive/offensive CR; CR 30+ signifies XP beyond the published table.
/// </summary>
public static class MythicChallengeResolver
{
    private static readonly (int Cr, int Xp)[] XpPerCr =
    {
        (0, 10), (1, 200), (2, 450), (3, 700), (4, 1100),
        (5, 1800), (6, 2300), (7, 2900), (8, 3900), (9, 5000),
        (10, 5900), (11, 7200), (12, 8400), (13, 10000),
        (14, 11500), (15, 13000), (16, 15000), (17, 18000),
        (18, 20000), (19, 22000), (20, 25000), (21, 33000),
        (22, 41000), (23, 50000), (24, 62000), (25, 75000),
        (26, 90000), (27, 105000), (28, 120000),
        (29, 135000), (30, 155000)
    };

    private static readonly string[] TotalPatterns =
    {
        @"(?:for\s+a\s+)?total\s+of\s+([\d,]+)(?:\s*XP)?",
        @"\(\s*(?:for\s+)?([\d,]+)\s*XP\s+(?:in\s+)?total\s*\)",
        @"\(\s*([\d,]+)\s*XP\s+in\s+total\s*\)",
        @"\(\s*([\d,]+)\s*\)"
    };

    public static void ApplyIfMissing(StatBlockData monster)
    {
        if (monster is null) return;
        var awakening = monster.Traits?.FirstOrDefault(t =>
            t.Name.Contains("Mythic Awakening", StringComparison.OrdinalIgnoreCase));
        if (awakening is null) return;

        var cr = Regex.Match(monster.ChallengeRating ?? "", @"\b\d+(?:\.\d+)?\+?\s*\(\s*([\d,]+)\s*XP\)", RegexOptions.IgnoreCase);
        if (!cr.Success || !TryNumber(cr.Groups[1].Value, out int baseXp)) return;

        var description = awakening.Description ?? "";
        int? explicitTotal = null;
        foreach (var pattern in TotalPatterns)
        {
            var match = Regex.Match(description, pattern, RegexOptions.IgnoreCase);
            if (match.Success && TryNumber(match.Groups[1].Value, out int candidate) && candidate >= baseXp)
            {
                explicitTotal = candidate;
                break;
            }
        }
        var extraMatch = Regex.Match(description, @"(?:an\s+additional|an\s+extra)\s+([\d,]+)\s*XP", RegexOptions.IgnoreCase);
        int? additionalXp = extraMatch.Success && TryNumber(extraMatch.Groups[1].Value, out int extra)
            ? extra : null;

        // Prioritize the source's stated *total* if it contradicts arithmetic;
        // the offline audit identifies the conflicting source entries.
        var estimate = !explicitTotal.HasValue && !additionalXp.HasValue;
        long total = explicitTotal ?? (long)baseXp + (additionalXp ?? baseXp);
        if (total <= 0 || total > int.MaxValue) return;

        if (monster.MythicTotalXp <= 0)
            monster.MythicTotalXp = (int)total;
        if (string.IsNullOrWhiteSpace(monster.MythicXpBasis))
            monster.MythicXpBasis = estimate ? "estimated" : "explicit";
        if (!string.IsNullOrWhiteSpace(monster.MythicChallengeRating)) return;

        // Nearest published XP award, explicitly approximate between tiers.
        var rating = XpPerCr.OrderBy(v => Math.Abs((long)v.Xp - monster.MythicTotalXp))
                            .ThenBy(v => v.Cr).First();
        monster.MythicChallengeRating = monster.MythicTotalXp > 155000
            ? "30+"
            : (rating.Xp == monster.MythicTotalXp ? "" : "≈") + rating.Cr.ToString(CultureInfo.InvariantCulture);
    }

    private static bool TryNumber(string input, out int number) =>
        int.TryParse(input.Replace(",", ""), NumberStyles.None,
                     CultureInfo.InvariantCulture, out number);
}
