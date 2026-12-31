using System.Text.RegularExpressions;
using Website_of_Everything.Models;

namespace Website_of_Everything.Services;

/// <summary>
/// Explicit, display-invisible glossary contexts embedded in JSON strings.
/// [[Status|prone]] and [[Style|Protection]] render simply as "prone" and
/// "Protection" but request their matching glossary definitions.
/// Ordinary unmarked words never acquire these special contexts.
/// </summary>
public static class GlossaryContextMarkup
{
    private static readonly Regex Markup = new(
        @"\[\[(?<context>Status|Style|Quality)\|(?<text>Deathrite \[(?:Venom|Fissure|Haste|Impede|Wane)\]|[^\]\r\n]{1,100})\]\]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(300));

    // Build display-only annotations for structured stat-block immunity data.
    // The JSON array values themselves must remain clean machine-readable
    // values; the row still uses StatBlock context for other glossary terms.
    private static readonly Regex ConditionName = new(
        @"(?<![\w])(?:Deathrite (?:Venom|Fissure|Haste|Impede|Wane|\[(?:Venom|Fissure|Haste|Impede|Wane)\])|Heavily Bleeding|Pulsing Array field|Pulsating Field|Pulsing Field|Heavy Blood|Heavy Bleed|Panicked|Dynamo|Target of the Prescripts|Marked by the Prescripts|Grace of the Prescripts|Marked by the Prescript|Target of the Prescript|The Prescript's Target|The Prescript’s Target|Grace of the Prescript|Karmic Consequences|Tremor - Hemorrhage|Tremor -Hemorrhage|Tremor- Hemorrhage|Tremor-Hemorrhage|Blind Obsession|Tremor - Scorch|Tremor -Scorch|Combat Fatigue|Tremor- Scorch|Festive Fever|Tremor-Scorch|Incapacitated|Concentration|Electric Arc|Tremor Burst|Immobilized|Unconscious|Bloodflame|Frightened|Bloodfeast|Exhaustion|Restrained|Immolation|Invisible|Paralyzed|Petrified|Poisoned|Grappled|Sluggish|Deafened|Blinded|Ignited|Sinking|Enraged|Rupture|Charmed|Stunned|Charge|Tremor|Poise|Prone|Haste|Nails|Dying|Bleed|Burn)(?![\w])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(300));

    // Duration is also rendered verbatim in the spell-list table. Annotate
    // only the glossary-aware detail display, not the source JSON value, so
    // the table never exposes invisible [[Status|...]] source markup.
    private static readonly Regex SpellConcentration = new(
        @"(?<![\w])Concentration(?![\w])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(300));

    public static string MarkSpellDuration(string? duration) =>
        SpellConcentration.Replace(duration ?? string.Empty, static match =>
            "[[Status|" + match.Value + "]]");

    public static string MarkConditionImmunities(IEnumerable<string> conditions) =>
        string.Join(", ", conditions.Select(condition =>
            ConditionName.Replace(condition, static match =>
                "[[Status|" + match.Value + "]]")));

    public sealed record Part(string Text, GlossaryContext? Context);

    public static bool HasMarkup(string? text) =>
        !string.IsNullOrEmpty(text) && Markup.IsMatch(text);

    public static string Strip(string? text) =>
        string.IsNullOrEmpty(text)
            ? text ?? string.Empty
            : Markup.Replace(text, static match => match.Groups["text"].Value);

    public static IReadOnlyList<Part> Split(string? text)
    {
        var source = text ?? string.Empty;
        var parts = new List<Part>();
        var cursor = 0;

        foreach (Match match in Markup.Matches(source))
        {
            if (match.Index > cursor)
                parts.Add(new Part(source[cursor..match.Index], null));

            var contextName = match.Groups["context"].Value;
            var context = contextName.Equals("Status", StringComparison.OrdinalIgnoreCase)
                ? GlossaryContext.Status
                : contextName.Equals("Quality", StringComparison.OrdinalIgnoreCase)
                    ? GlossaryContext.StatBlockQualityTrait
                    : GlossaryContext.Style;
            parts.Add(new Part(match.Groups["text"].Value, context));
            cursor = match.Index + match.Length;
        }

        if (cursor < source.Length || parts.Count == 0)
            parts.Add(new Part(source[cursor..], null));

        return parts;
    }
}
