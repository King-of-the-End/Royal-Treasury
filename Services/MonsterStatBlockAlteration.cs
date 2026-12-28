using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Website_of_Everything.Models;

namespace Website_of_Everything.Services;

/// <summary>A deliberately conservative, in-memory stat block preview. Never modifies the service cache.</summary>
public static class MonsterStatBlockAlteration
{
    public sealed record Result(StatBlockData Data, double OriginalCr, double TargetCr,
        MonsterScalingStyle Style, double HpMultiplier, double DamageMultiplier, IReadOnlyList<string> Notes)
    {
        // Separate routine source: scaled text is used only when scaling actually rewrites the routine.
        public bool RoutineChanged { get; init; }
        public StatBlockData? RoutineProjection { get; init; }
    }

    private const RegexOptions Rx = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Number = @"(?:\d+|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|a|an|once|twice|thrice)";
    private const string Dice = @"\d*d\d+(?:\s*[+−-]\s*(?:\d*d\d+|\d+))*";
    private const string Amount = @"(?<![\w.])(?:(?<average>\d+)\s*\(\s*(?<formula>" + Dice + @")\s*\)(?<outside>\s*[+−-]\s*\d+)?|(?<raw>" + Dice + @")|(?<flat>\d+))";
    private const string DamageType = @"(?:acid|bludgeoning|cold|fire|force|lightning|necrotic|piercing|poison|psychic|radiant|slashing|thunder|eidolic|magical|physical|untyped|true)";
    private static readonly Regex Damage = new(Amount + @"(?<suffix>\s+(?:(?:additional|extra|bonus|magical|eidolic|nonmagical)\s+)*(?:" + DamageType + @"\s+)?damage\b)", Rx);
    private static readonly Regex Healing = new(@"(?<prefix>\b(?:regains?|restores?|heals?|recovers?|regenerates?|gains?|grant(?:s|ed)?|receives?|replenishes?)\b[^.;!?\n\d]{0,85}?)" + Amount + @"(?<suffix>\s+(?:temporary\s+)?(?:hit points|HP)\b)", Rx);
    private static readonly Regex TemporaryHealing = new(Amount + @"(?<suffix>\s+temporary\s+(?:hit points|HP)\b)", Rx);
    private static readonly Regex Macro = new(@"\(macro:\s*(?<value>\d+)", Rx);
    private static readonly Regex Limited = new(@"recharge|\b\d+\s*/\s*(?:day|rest)|\b\d+\s+times\b|\b(?:once|twice) per (?:day|rest)", Rx);
    private static readonly Regex ComplexMulti = new(@"\b(?:if|when|can|may|replace|choose|up to|no more|unless|for each|each of which|after|before|additional|provided|instead|either of|pilot)\b", Rx);
    private static readonly Regex ToHit = new(@"(?<!\w)([+−-]\s*\d+|\d+)\s+(?=to hit\b)", Rx);
    private static readonly Regex SaveDc = new(@"\b(DC\s*)(\d+)\b", Rx);
    private static readonly Regex ExplicitSave = new(@"\b(Str(?:ength)?|Dex(?:terity)?|Con(?:stitution)?|Int(?:elligence)?|Wis(?:dom)?|Cha(?:risma)?)\s*([+−-]?\s*\d+)\b", Rx);
    private static readonly int[] Sides = { 4, 6, 8, 10, 12, 20 };

    public static bool TryReadCr(string? value, out double cr)
    {
        cr = 0;
        var match = Regex.Match(value ?? "", @"^\s*(?:CR\s*)?(\d+(?:\.\d+)?(?:/\d+)?)", Rx);
        if (!match.Success) return false;
        var token = match.Groups[1].Value;
        if (token.Contains('/'))
        {
            var parts = token.Split('/');
            if (!double.TryParse(parts[0], NumberStyles.Number, CultureInfo.InvariantCulture, out var a) ||
                !double.TryParse(parts[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var b) || b == 0) return false;
            cr = a / b;
        }
        else if (!double.TryParse(token, NumberStyles.Number, CultureInfo.InvariantCulture, out cr)) return false;
        return MonsterScalingCurves.Ratings.Contains(cr);
    }

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
    private static string Signed(int value) => value >= 0 ? "+" + value.ToString(CultureInfo.InvariantCulture) : value.ToString(CultureInfo.InvariantCulture);
    private static bool TryInt(string? value, out int result) => int.TryParse((value ?? "").Replace("−", "-").Replace(" ", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
    private static string Name(StatBlockEntry e) => Regex.Replace(e.Name ?? "", @"\s*\([^)]*\)\s*$", "").Trim();
    private static bool IsMulti(StatBlockEntry e) => Name(e).Equals("Multiattack", StringComparison.OrdinalIgnoreCase);

    public static Result Alter(StatBlockData original, double targetCr, MonsterScalingStyle style)
    {
        if (!TryReadCr(original.ChallengeRating, out var sourceCr) || !MonsterScalingCurves.Ratings.Contains(targetCr))
            throw new ArgumentException("A supported challenge rating from 0 to 30 is required.");
        var notes = new List<string>();
        if (targetCr == sourceCr) return new(original.CopyForAlteration(), sourceCr, targetCr, style, 1, 1, notes);
        var from = MonsterScalingCurves.At(sourceCr, style);
        var to = MonsterScalingCurves.At(targetCr, style);
        var hpFactor = to.Hp / from.Hp;
        var damageFactor = to.Dpr / from.Dpr;
        // Round differences, not absolute benchmarks: preserve this monster's relative strengths.
        var acDelta = Round(to.Ac - from.Ac);
        var hitDelta = Round(to.Hit - from.Hit);
        var dcDelta = Round(to.Dc - from.Dc);
        var clone = original.CopyForAlteration();
        // Scaling changes attack counts, DCs and damage; do not expose stale original annotations.
        clone.Mechanics = null;
        clone.ArmorClass = Regex.Replace(original.ArmorClass ?? "", @"^\s*\d+", m => Math.Max(1, int.Parse(m.Value.Trim(), CultureInfo.InvariantCulture) + acDelta).ToString(CultureInfo.InvariantCulture));
        // Keep the source proficiency offset, then derive checks and saves from the new scores.
        var pb = original.ProficiencyBonus.ValueKind switch
        {
            JsonValueKind.String => original.ProficiencyBonus.GetString(),
            JsonValueKind.Number => original.ProficiencyBonus.GetRawText(), _ => null
        };
        var oldPb = Math.Max(1, TryInt(pb, out var parsedPb) ? parsedPb : MonsterScalingCurves.Proficiency(sourceCr));
        var newPb = Math.Max(1, oldPb + MonsterScalingCurves.Proficiency(targetCr) - MonsterScalingCurves.Proficiency(sourceCr));
        clone.ProficiencyBonus = JsonSerializer.SerializeToElement(Signed(newPb));
        var changes = new Dictionary<string, AbilityChange>(StringComparer.OrdinalIgnoreCase);
        clone.AbilityScores = original.AbilityScores.ToDictionary(kv => kv.Key, kv =>
        {
            var a = kv.Value;
            var score = ScaleAbilityScore(a.Score, hpFactor);
            var modDelta = AbilityModifier(score) - AbilityModifier(a.Score);
            var oldCheck = TryInt(a.Check, out var check) || TryInt(a.Modifier, out check) ? check : AbilityModifier(a.Score);
            var explicitMatch = original.SavingThrows.SelectMany(t => ExplicitSave.Matches(t).Cast<Match>())
                .FirstOrDefault(m => AbilityKey(m.Groups[1].Value) == AbilityKey(kv.Key));
            var oldSave = TryInt(a.Save, out var saved) ? saved :
                explicitMatch is not null && TryInt(explicitMatch.Groups[2].Value, out var explicitValue) ? explicitValue : oldCheck;
            var proficiency = InferProficiency(oldSave - oldCheck, oldPb);
            var checkValue = oldCheck + modDelta;
            var saveValue = oldSave + modDelta + proficiency * (newPb - oldPb);
            changes[AbilityKey(kv.Key)] = new AbilityChange(a.Score, score, modDelta, oldCheck, checkValue, oldSave, saveValue, proficiency);
            return new StatBlockAbilityScore { Score = score, Check = Signed(checkValue), Modifier = Signed(checkValue), Save = Signed(saveValue) };
        }, StringComparer.OrdinalIgnoreCase);
        clone.SavingThrows = original.SavingThrows.Select(t => ExplicitSave.Replace(t, m =>
        {
            if (!changes.TryGetValue(AbilityKey(m.Groups[1].Value), out var change) || !TryInt(m.Groups[2].Value, out var old)) return m.Value;
            return m.Groups[1].Value + " " + Signed(old + change.ModifierDelta + InferProficiency(old - change.OldCheck, oldPb) * (newPb - oldPb));
        })).ToList();
        // Skills and passive Perception follow the same ability/proficiency changes; preserve custom offsets.
        clone.Skills = ScaleSkills(original.Skills, changes, oldPb, newPb, out var perceptionDelta);
        clone.Senses = original.Senses.Select(t => Regex.Replace(t, @"(passive\s+Perception\s+)(\d+)", m =>
            m.Groups[1].Value + Math.Max(0, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) + perceptionDelta).ToString(CultureInfo.InvariantCulture), Rx)).ToList();
        var conDelta = changes.TryGetValue("CON", out var con) ? con.ModifierDelta : 0;
        clone.HitPoints = ScaleHitPoints(original.HitPoints, hpFactor, conDelta, notes);
        var changedScores = changes.Where(kv => kv.Value.OldScore != kv.Value.NewScore)
            .Select(kv => $"{kv.Key} {kv.Value.OldScore} → {kv.Value.NewScore}").ToArray();
        if (changedScores.Length > 0) notes.Add("Ability scores: " + string.Join(", ", changedScores) + ".");
        notes.Add("Checks, saves and recognised skills follow ability modifiers and inferred proficiency; existing custom bonuses are retained where identifiable.");
        var plus = Regex.IsMatch(original.ChallengeRating, @"^\s*(?:CR\s*)?[\d./]+\+", Rx);
        var oldXp = Regex.Match(original.ChallengeRating, @"([\d,]+)\s*XP", Rx);
        var xpFactor = plus ? 1.5 : 1.0;
        if (oldXp.Success && int.TryParse(oldXp.Groups[1].Value.Replace(",", ""), out var oldXpValue) &&
            Math.Abs(oldXpValue / (double)MonsterScalingCurves.Experience(sourceCr) - 1.5) < .05) xpFactor = 1.5;
        var newXp = Round(MonsterScalingCurves.Experience(targetCr) * xpFactor);
        clone.ChallengeRating = $"{MonsterScalingCurves.Label(targetCr)}{(plus ? "+" : "")} ({newXp.ToString("N0", CultureInfo.InvariantCulture)} XP)";
        if (!string.IsNullOrWhiteSpace(original.MythicChallengeRating)) notes.Add("Mythic phases retain their original XP and separate phase rating; review them before use.");

        var plan = BuildMultiattackPlan(original, damageFactor, notes);
        string Scale(string? text, double factor) => ScaleText(text, factor, hpFactor, hitDelta, dcDelta, style);
        StatBlockEntry Copy(StatBlockEntry e, double factor) => new()
        {
            Name = e.Name, NameFormat = e.NameFormat, Cost = e.Cost,
            Description = Scale(e.Description, factor), AdditionalText = Scale(e.AdditionalText, factor),
            InlineFormatting = new Dictionary<string, string>(e.InlineFormatting, StringComparer.OrdinalIgnoreCase),
            Options = e.Options.Select(x => Copy(x, factor)).ToList(),
            Subentries = e.Subentries.Select(x => Copy(x, factor)).ToList(),
            Bullets = e.Bullets.Select(x => Copy(x, factor)).ToList(),
            Spellcasting = e.Spellcasting is null ? null : CopySpellcasting(e.Spellcasting, t => Scale(t, factor))
        };
        List<StatBlockEntry> CopyList(IEnumerable<StatBlockEntry> entries) => entries.Select(e => Copy(e, damageFactor)).ToList();
        StatBlockLegendaryActions CopyLegend(StatBlockLegendaryActions section) => new()
        {
            Header = section.Header, Intro = Scale(section.Intro, damageFactor), Uses = section.Uses,
            UsesText = section.UsesText, ActionsPerRound = section.ActionsPerRound, Entries = CopyList(section.Entries)
        };
        clone.Traits = CopyList(original.Traits);
        clone.Actions = new();
        foreach (var e in original.Actions)
        {
            if (IsMulti(e) && plan.Remove) continue;
            var entry = Copy(e, plan.Factors.GetValueOrDefault(e, damageFactor));
            if (IsMulti(e) && plan.Text is not null) entry.Description = Scale(plan.Text, damageFactor);
            clone.Actions.Add(entry);
        }
        if (plan.Add && plan.Text is not null)
            clone.Actions.Insert(0, new StatBlockEntry { Name = "Multiattack", NameFormat = "bold_italic", Description = plan.Text });
        clone.BonusActions = CopyList(original.BonusActions);
        clone.Reactions = CopyList(original.Reactions);
        clone.LegendaryActions = CopyLegend(original.LegendaryActions);
        clone.LegendaryReactions = CopyLegend(original.LegendaryReactions);
        clone.MythicActions = CopyLegend(original.MythicActions);
        clone.LairActions = CopyLegend(original.LairActions);
        clone.PathSurgeSections = original.PathSurgeSections.Select(s => new MonsterPathSurgeSection
        {
            Title = s.Title, SectionType = s.SectionType, Intro = Scale(s.Intro, damageFactor),
            Entries = s.Entries.Select(e => new MonsterPathSurgeEntry { Name = e.Name, ActionType = e.ActionType, Description = Scale(e.Description, damageFactor) }).ToList()
        }).ToList();
        clone.SelectableSections = original.SelectableSections.Select(s => new MonsterSelectableSection
        {
            Title = s.Title, SectionType = s.SectionType, Intro = Scale(s.Intro, damageFactor), Selection = s.Selection,
            Entries = s.Entries.Select(e => new MonsterSelectableEntry { Name = e.Name, ActionType = e.ActionType, Description = Scale(e.Description, damageFactor) }).ToList()
        }).ToList();
        clone.StaticAdditionalSections = original.StaticAdditionalSections.Select(s => new MonsterStaticAdditionalSection
        {
            Title = s.Title, SectionType = s.SectionType, Intro = Scale(s.Intro, damageFactor), Table = s.Table,
            Entries = s.Entries.Select(e => new MonsterStaticAdditionalEntry { Name = e.Name, ActionType = e.ActionType, Description = Scale(e.Description, damageFactor), Table = e.Table }).ToList()
        }).ToList();
        clone.StationSections = original.StationSections.Select(s => new MonsterStationSection
        {
            Title = s.Title, SectionType = s.SectionType, Intro = Scale(s.Intro, damageFactor),
            Entries = s.Entries.Select(e => new MonsterStationEntry
            {
                Name = e.Name, UnitLimit = e.UnitLimit, SpaceAvailable = e.SpaceAvailable, Cover = e.Cover,
                Description = Scale(e.Description, damageFactor), Actions = ScaleStations(e.Actions), BonusActions = ScaleStations(e.BonusActions), Reactions = ScaleStations(e.Reactions)
            }).ToList()
        }).ToList();
        List<MonsterStationAction> ScaleStations(IEnumerable<MonsterStationAction> entries) => entries.Select(e => new MonsterStationAction { Name = e.Name, Description = Scale(e.Description, damageFactor) }).ToList();
        if (original.Traits.Concat(original.Actions).Any(e => e.Spellcasting is not null || e.Name.Contains("Spellcasting", StringComparison.OrdinalIgnoreCase)))
            notes.Add("Spell lists, slots and external spell effects are not rewritten; explicit attack bonuses and DCs are scaled.");
        if (original.LegendaryActions.Count > 0 || original.BonusActions.Count > 0 || original.Reactions.Count > 0)
            notes.Add("Directly written off-turn damage scales independently; named attack references inherit the altered attack dice. Conditional off-turn uses remain approximate.");
        return new(clone, sourceCr, targetCr, style, hpFactor, damageFactor, notes.Distinct().ToArray())
        { RoutineChanged = plan.Add || plan.Remove || plan.Text is not null, RoutineProjection = ProjectRoutines(original, clone, plan) };
    }

    private sealed record AbilityChange(int OldScore, int NewScore, int ModifierDelta, int OldCheck, int NewCheck, int OldSave, int NewSave, int Proficiency);
    private static string AbilityKey(string value) => value.Trim().Length >= 3 ? value.Trim()[..3].ToUpperInvariant() : value.Trim().ToUpperInvariant();
    private static int AbilityModifier(int score) => (int)Math.Floor((score - 10) / 2.0);
    private static int ScaleAbilityScore(int score, double hpFactor)
    {
        // Ability scores do not have a DMG CR table. Use a gentle logarithmic HP-curve
        // step as a proxy for overall scale, applying the same modifier shift to every
        // ability so the creature keeps its relative strengths and weaknesses. The old
        // distance-from-10 formula could send a strong score to 30 after a large CR jump
        // and left every score of 10 or lower frozen during downscaling.
        var modifierSteps = Round(Math.Log2(Math.Max(hpFactor, 0.000001)) * .65);
        var scaled = score + modifierSteps * 2;
        // Keep imported homebrew scores above the standard 30 ceiling intact when a buff
        // would otherwise lower them; ordinary scores stay inside the 5e range.
        if (hpFactor > 1 && score > 30) return Math.Max(score, scaled);
        return Math.Clamp(scaled, 1, 30);
    }
    private static int InferProficiency(int excess, int pb)
    {
        // Exact matches preferred; nearest ordinary/expertise bonus with a small tolerance for custom modifiers.
        if (excess <= 0 || pb <= 0) return 0;
        if (excess == pb) return 1;
        if (excess == 2 * pb) return 2;
        var candidate = Math.Clamp(Round(excess / (double)pb), 0, 2);
        return candidate > 0 && Math.Abs(excess - candidate * pb) <= 1 ? candidate : 0;
    }
    private static readonly Dictionary<string, string> SkillAbilities = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Athletics"] = "STR", ["Acrobatics"] = "DEX", ["Sleight of Hand"] = "DEX", ["Stealth"] = "DEX",
        ["Arcana"] = "INT", ["History"] = "INT", ["Investigation"] = "INT", ["Nature"] = "INT", ["Religion"] = "INT",
        ["Animal Handling"] = "WIS", ["Insight"] = "WIS", ["Medicine"] = "WIS", ["Perception"] = "WIS", ["Survival"] = "WIS",
        ["Deception"] = "CHA", ["Intimidation"] = "CHA", ["Performance"] = "CHA", ["Persuasion"] = "CHA"
    };
    private static List<string> ScaleSkills(List<string> skills, Dictionary<string, AbilityChange> changes, int oldPb, int newPb, out int perceptionDelta)
    {
        var perception = changes.TryGetValue("WIS", out var wisdom) ? wisdom.ModifierDelta : 0;
        var pattern = @"\b(" + string.Join("|", SkillAbilities.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape)) + @")\s*([+−-]\s*\d+)\b";
        var result = skills.Select(s => Regex.Replace(s, pattern, m =>
        {
            if (!changes.TryGetValue(SkillAbilities[m.Groups[1].Value], out var ability) || !TryInt(m.Groups[2].Value, out var old)) return m.Value;
            var delta = ability.ModifierDelta + InferProficiency(old - ability.OldCheck, oldPb) * (newPb - oldPb);
            if (m.Groups[1].Value.Equals("Perception", StringComparison.OrdinalIgnoreCase)) perception = delta;
            return m.Groups[1].Value + " " + Signed(old + delta);
        }, Rx)).ToList();
        perceptionDelta = perception;
        return result;
    }

    private static StatBlockSpellcasting CopySpellcasting(StatBlockSpellcasting s, Func<string, string> scale) => new()
    {
        SpellcastingLevel = s.SpellcastingLevel, CasterLevel = s.CasterLevel, SpellcastingAbility = s.SpellcastingAbility,
        MaterialComponentsRequired = s.MaterialComponentsRequired, Components = s.Components, SpellListName = s.SpellListName,
        Spells = s.Spells, PreparedSpells = s.PreparedSpells, AdditionalText = scale(s.AdditionalText), CastingLevelNote = scale(s.CastingLevelNote),
        Notes = s.Notes.Select(scale).ToList(), AlternativeSpellLists = s.AlternativeSpellLists.Select(a => new StatBlockAlternativeSpellList
        {
            Name = a.Name, Spells = a.Spells, PreparedSpells = a.PreparedSpells, AdditionalText = scale(a.AdditionalText),
            CastingLevelNote = scale(a.CastingLevelNote), Notes = a.Notes.Select(scale).ToList()
        }).ToList()
    };

    private static string ScaleHitPoints(string? input, double multiplier, int conDelta, List<string> notes)
    {
        input ??= string.Empty;
        var match = Regex.Match(input, @"^\s*(?<hp>\d+)\s*\(\s*(?<count>\d+)d(?<sides>\d+)(?:\s*(?<sign>[+−-])\s*(?<flat>\d+))?\s*\)", Rx);
        if (!match.Success)
        {
            notes.Add("Nonstandard hit dice: only the leading HP value could be adjusted.");
            return Regex.Replace(input, @"^\s*\d+", m => Math.Max(1, Round(int.Parse(m.Value.Trim(), CultureInfo.InvariantCulture) * multiplier)).ToString(CultureInfo.InvariantCulture));
        }
        int Read(string group) => int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);
        var hp = Read("hp"); var count = Math.Max(1, Read("count")); var sides = Math.Max(2, Read("sides"));
        var flat = match.Groups["flat"].Success ? Read("flat") * (match.Groups["sign"].Value == "+" ? 1 : -1) : 0;
        var target = Math.Max(1, Round(hp * multiplier));
        if (hp == target) return input;
        var averageDie = (sides + 1) / 2.0;
        var perDie = Math.Max(1, averageDie + flat / (double)count + conDelta);
        var desiredCount = Math.Clamp(Round(target / perDie), 1, 10000);
        // A downscaled monster can have fewer HP than the average of one original die.
        // Use the nearest smaller die that can represent the new average; fixed HP is the
        // only safe result when even the smallest die would have a non-positive minimum.
        if (target < Math.Floor(averageDie))
        {
            sides = Sides.Where(d => Math.Floor((d + 1) / 2.0) <= target).DefaultIfEmpty(0).Max();
            if (sides == 0) return target.ToString(CultureInfo.InvariantCulture) + input[match.Length..];
            averageDie = (sides + 1) / 2.0;
            desiredCount = 1;
        }

        // Choose a nearby number of dice whose residual modifier still leaves at least
        // 1 HP on the minimum roll. This allows negative Constitution adjustments safely.
        var maxCount = target >= 10000 ? 10000 : Math.Max(1, target + 1);
        var candidates = Enumerable.Range(1, maxCount)
            .Select(n => (Count: n, Flat: target - (int)Math.Floor(n * averageDie)))
            .Where(x => x.Count + x.Flat >= 1)
            .OrderBy(x => Math.Abs(x.Count - desiredCount))
            .ThenBy(x => Math.Abs(x.Flat))
            .ThenBy(x => x.Count)
            .ToArray();
        if (candidates.Length == 0) return target.ToString(CultureInfo.InvariantCulture) + input[match.Length..];
        var (newCount, newFlat) = candidates[0];
        var result = $"{target} ({newCount}d{sides}{FlatText(newFlat)})";
        return result + input[match.Length..];
    }

    private sealed record DiceValue(List<(int Count, int Sides)> Terms, int Flat)
    {
        public double Mean => Terms.Sum(t => t.Count * (t.Sides + 1) / 2.0) + Flat;
        public int Maximum => Terms.Sum(t => t.Count * t.Sides) + Flat;
        public string Formula => string.Join(" + ", Terms.Where(t => t.Count > 0).Select(t => $"{t.Count}d{t.Sides}")) + FlatText(Flat);
    }
    private static string FlatText(int flat) => flat == 0 ? "" : flat > 0 ? $" + {flat}" : $" - {-flat}";
    private static DiceValue ParseFormula(string expression, string outside)
    {
        var terms = new List<(int Count, int Sides)>(); var flat = 0;
        foreach (Match m in Regex.Matches((expression + outside).Replace(" ", "").Replace("−", "-"), @"([+-]?)(\d*)d(\d+)|([+-]?)(\d+)", Rx))
        {
            if (m.Groups[3].Success)
            {
                if (m.Groups[1].Value == "-") continue; // uncommon subtractive dice; leave text intact via caller if detected
                terms.Add((m.Groups[2].Value.Length == 0 ? 1 : int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)));
            }
            else flat += int.Parse(m.Groups[5].Value) * (m.Groups[4].Value == "-" ? -1 : 1);
        }
        return new(terms, flat);
    }
    private static int DisplayMean(double mean, MonsterScalingStyle style) => Math.Max(0, style == MonsterScalingStyle.DnD ? (int)Math.Floor(mean) : Round(mean));

    // Search near the desired mean with the original die size and at most two supplemental dice.
    // Damage favours dice and retains the flat modifier; healing permits the modifier itself to scale.
    private static DiceValue FitDice(DiceValue original, double target, double factor, bool healing, MonsterScalingStyle style)
    {
        var preferred = original.Terms.FirstOrDefault().Sides;
        if (preferred < 2) preferred = healing ? 8 : 6;
        var flat = healing || factor < 1 ? Round(original.Flat * factor) : original.Flat;
        flat = Math.Clamp(flat, original.Flat < 0 ? -Math.Max(1, Round(target)) : 0, Math.Max(0, (int)Math.Floor(target - 2)));
        DiceValue? best = null; var bestScore = double.PositiveInfinity;
        var choices = new[] { 0 }.Concat(Sides).ToArray();
        foreach (var x in choices)
        foreach (var y in choices)
        {
            var remainder = target - flat - (x == 0 ? 0 : (x + 1) / 2.0) - (y == 0 ? 0 : (y + 1) / 2.0);
            var ideal = remainder / ((preferred + 1) / 2.0);
            for (var count = Math.Max(0, (int)Math.Floor(ideal) - 1); count <= Math.Max(0, (int)Math.Ceiling(ideal) + 1); count++)
            {
                if (count == 0 && x == 0 && y == 0) continue;
                var terms = new[] { (Count: count, Sides: preferred), (Count: x == 0 ? 0 : 1, Sides: x), (Count: y == 0 ? 0 : 1, Sides: y) }
                    .Where(t => t.Count > 0).GroupBy(t => t.Sides).Select(g => (Count: g.Sum(t => t.Count), Sides: g.Key)).ToList();
                var test = new DiceValue(terms, flat);
                if (test.Mean <= 0 || test.Terms.Sum(t => t.Count) + test.Flat < 1) continue;
                var score = Math.Abs(DisplayMean(test.Mean, style) - target) * 10 + Math.Abs(test.Mean - target) * .15 + (x != 0 && x != preferred ? .3 : 0) + (y != 0 && y != preferred ? .3 : 0) + terms.Count * .04;
                if (score < bestScore) { bestScore = score; best = test; }
            }
        }
        if (best is null || Math.Abs(DisplayMean(best.Mean, style) - target) > 1)
        {
            // At very low target damage, an original large modifier cannot be retained.
            var count = Math.Max(1, Round(target / ((preferred + 1) / 2.0)));
            var value = new DiceValue(new() { (count, preferred) }, 0);
            var fallbackFlat = Round(target) - DisplayMean(value.Mean, style);
            if (fallbackFlat < 0 && original.Flat >= 0)
                return new DiceValue(new(), Math.Max(1, Round(target)));
            best = value with { Flat = Math.Max(1 - count, fallbackFlat) };
        }
        return best;
    }
    private static double Average(Match m)
    {
        if (m.Groups["average"].Success)
        {
            // Use the actual dice mean, including modifiers printed outside the parentheses.
            var dice = ParseFormula(m.Groups["formula"].Value, m.Groups["outside"].Value);
            return dice.Terms.Count > 0 ? dice.Mean : int.Parse(m.Groups["average"].Value);
        }
        if (m.Groups["raw"].Success) return ParseFormula(m.Groups["raw"].Value, "").Mean;
        return int.Parse(m.Groups["flat"].Value);
    }
    private static string ScaleAmount(Match m, double factor, bool healing, MonsterScalingStyle style, out int? maximum)
    {
        maximum = null;
        var amount = Average(m);
        if (amount <= 0 || Math.Abs(factor - 1) < .00001) return m.Value;
        var target = Math.Max(1, Round(amount * factor));
        var prefix = m.Groups["prefix"].Value;
        var suffix = m.Groups["suffix"].Value;
        if (m.Groups["flat"].Success || target == 1)
        {
            maximum = target;
            return prefix + target.ToString(CultureInfo.InvariantCulture) + suffix;
        }
        var expression = m.Groups["formula"].Success ? m.Groups["formula"].Value : m.Groups["raw"].Value;
        if (Regex.IsMatch(expression, @"[-−]\s*\d*d\d+", Rx)) return m.Value;
        var dice = ParseFormula(expression, m.Groups["outside"].Value);
        if (dice.Terms.Count == 0) return m.Value;
        if (target == Round(amount)) { maximum = dice.Maximum; return m.Value; }
        var fitted = FitDice(dice, target, factor, healing, style);
        maximum = fitted.Maximum;
        if (fitted.Terms.Count == 0) return prefix + Math.Max(1, fitted.Flat).ToString(CultureInfo.InvariantCulture) + suffix;
        return prefix + DisplayMean(fitted.Mean, style).ToString(CultureInfo.InvariantCulture) + " (" + fitted.Formula + ")" + suffix;
    }
    private static string ScaleText(string? text, double damageFactor, double healingFactor, int hitDelta, int dcDelta, MonsterScalingStyle style)
    {
        if (string.IsNullOrWhiteSpace(text)) return text ?? "";
        var result = hitDelta == 0 ? text : ToHit.Replace(text, m => TryInt(m.Groups[1].Value, out var hit) ? Signed(hit + hitDelta) + " " : m.Value);
        if (dcDelta != 0) result = SaveDc.Replace(result, m => m.Groups[1].Value + Math.Max(1, int.Parse(m.Groups[2].Value) + dcDelta).ToString(CultureInfo.InvariantCulture));
        // Map explicit macro maxima to the corresponding scaled ordinary damage expression.
        int? lastMaximum = null;
        var tokens = new Regex(Damage.ToString() + "|" + Macro.ToString(), Rx);
        result = tokens.Replace(result, m =>
        {
            if (m.Groups["value"].Success)
            {
                var replacement = lastMaximum.HasValue && Math.Abs(damageFactor - 1) > .00001
                    ? "(macro: " + lastMaximum.Value.ToString(CultureInfo.InvariantCulture) : m.Value;
                lastMaximum = null;
                return replacement;
            }
            var value = ScaleAmount(m, damageFactor, false, style, out var maximum);
            lastMaximum = maximum;
            return value;
        });
        // Match healing and temporary HP in one pass, so that a single amount is never scaled twice.
        var heals = new Regex(Healing.ToString() + "|" + TemporaryHealing.ToString(), Rx);
        return heals.Replace(result, m => ScaleAmount(m, healingFactor, true, style, out _));
    }

    private sealed record Attack(StatBlockEntry Entry, string Name, double Damage);
    private sealed class Plan
    {
        public Dictionary<StatBlockEntry, double> Factors { get; } = new();
        public string? Text { get; set; }
        public bool Add { get; set; }
        public bool Remove { get; set; }
        public Dictionary<Attack, int>? Extra { get; set; }
        public List<Dictionary<Attack, int>>? FixedRoutines { get; set; }
        public int? GenericReducedCount { get; set; }
    }

    // A planning-only copy retains structural metadata, not scaled numerical values.
    // Whenever possible, derive rewritten routines directly from the scaler's plan.
    private static StatBlockData? ProjectRoutines(StatBlockData original, StatBlockData scaled, Plan plan)
    {
        if (!plan.Add && !plan.Remove && plan.Text is null) return null;
        var source = MonsterMechanicsEngine.Read(original);
        if (source is null || !MonsterMechanicsEngine.CanPlan(original, source)) return null;
        List<MonsterRoutineSlot>? Slots(Dictionary<Attack, int> counts)
        {
            var slots = new List<MonsterRoutineSlot>();
            foreach (var pair in counts)
            {
                var matches = source.Effects.Where(e => e.Section == "Action" && e.AttackRoll &&
                    e.Name.Equals(pair.Key.Entry.Name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
                if (matches.Count != 1 || pair.Value <= 0 || pair.Value > 20) return null;
                slots.Add(new MonsterRoutineSlot { Count = pair.Value, Choices = new() { new MonsterRoutineChoice { EffectId = matches[0].Id } } });
            }
            return slots;
        }
        var routines = new List<MonsterActionRoutine>();
        if (plan.Remove)
        {
            var choices = source.Effects.Where(e => e.Section == "Action" && e.AttackRoll)
                .Select(e => new MonsterRoutineChoice { EffectId = e.Id }).ToList();
            if (choices.Count == 0) return null;
            routines.Add(new() { Slots = new() { new MonsterRoutineSlot { Count = 1, Choices = choices } } });
        }
        else if (plan.FixedRoutines is not null)
        {
            foreach (var counts in plan.FixedRoutines)
            {
                var slots = Slots(counts); if (slots is null) return null;
                routines.Add(new() { Slots = slots });
            }
        }
        else if (plan.Extra is not null)
        {
            var extra = Slots(plan.Extra); if (extra is null) return null;
            routines = source.Routines.Select(r => new MonsterActionRoutine { Slots = r.Slots.Concat(extra).ToList() }).ToList();
        }
        else if (plan.GenericReducedCount is int count && source.Routines.Count == 1 && source.Routines[0].Slots.Count == 1)
        {
            routines.Add(new() { Slots = new() { new MonsterRoutineSlot { Count = count, Choices = source.Routines[0].Slots[0].Choices.ToList() } } });
        }
        else return null;
        if (routines.Count == 0 || routines.Any(r => r.Slots.Sum(slot => slot.Count) > 20)) return null;
        var view = scaled.CopyForAlteration();
        view.Mechanics = new MonsterMechanics
        {
            Version = source.Version, Origin = "temporary-scaling-routine", Effects = source.Effects,
            Routines = routines, RoutineStatus = "manual",
            MultiattackSource = scaled.Actions.FirstOrDefault(e => MonsterPoiseCatalog.IsMulti(e.Name))?.Description
        };
        return MonsterMechanicsEngine.Select(view, _ => 0, _ => true) is null ? null : view;
    }
    private static double AttackDamage(StatBlockEntry e)
    {
        var text = e.Description ?? "";
        var hit = Regex.Match(text, @"\bHit:\s*(.*?)(?=\.(?:\s|$)|$)", Rx | RegexOptions.Singleline);
        if (hit.Success) text = hit.Groups[1].Value;
        // Alternate modes (e.g. one- or two-handed weapons) are alternatives, not cumulative hits.
        return Regex.Split(text, @"\bor\b", Rx).Select(s => Damage.Matches(s).Cast<Match>().Sum(Average)).DefaultIfEmpty(0).Max();
    }
    private static int CountWord(string value) => value.ToLowerInvariant() switch
    {
        "one" or "a" or "an" or "once" => 1, "two" or "twice" => 2, "three" or "thrice" => 3,
        "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9,
        "ten" => 10, "eleven" => 11, "twelve" => 12, _ => int.TryParse(value, out var n) ? Math.Clamp(n, 1, 100) : 1
    };
    private static Dictionary<Attack, int>? ParseRoutine(string text, List<Attack> attacks)
    {
        var result = new Dictionary<Attack, int>();
        foreach (var attack in attacks.OrderByDescending(a => a.Name.Length))
        {
            var singular = attack.Name.EndsWith("s", StringComparison.OrdinalIgnoreCase) ? attack.Name[..^1] : attack.Name;
            var term = @"\b" + Regex.Escape(singular) + @"(?:s|es)?\b";
            var before = Regex.Match(text, @"\b(" + Number + @")\s+(?:(?:attacks?|times?|melee|ranged|weapon|weapons|with|using|its|their|his|her|the)\s+){0,6}" + term, Rx);
            var after = Regex.Match(text, term + @"\s*(?:attacks?\s+)?(" + Number + @")\b", Rx);
            if (before.Success) result[attack] = CountWord(before.Groups[1].Value);
            else if (after.Success) result[attack] = CountWord(after.Groups[1].Value);
            else if (Regex.IsMatch(text, term, Rx) && Regex.IsMatch(text, @"\b(?:once|one) each\b", Rx)) result[attack] = 1;
        }
        if (result.Count > 0)
        {
            // Only use a named routine when every named attack was resolved.
            foreach (var a in attacks)
            {
                var singular = a.Name.EndsWith("s", StringComparison.OrdinalIgnoreCase) ? a.Name[..^1] : a.Name;
                if (!result.ContainsKey(a) && Regex.IsMatch(text, @"\b" + Regex.Escape(singular) + @"(?:s|es)?\b", Rx)) return null;
            }
            var statedCount = Regex.Match(text, @"\b(" + Number + @")\s+(?:(?:melee|ranged|weapon|weapons)\s+)*attacks?\s*:", Rx);
            if (statedCount.Success && CountWord(statedCount.Groups[1].Value) != result.Values.Sum()) return null;
            return result;
        }
        var generic = Regex.Match(text, @"\b(" + Number + @")\s+((?:(?:melee|ranged|weapon|weapons)\s+)*)attacks?\b", Rx);
        if (!generic.Success) return null;
        var kind = generic.Groups[2].Value;
        var eligible = attacks.Where(a => (!kind.Contains("melee", StringComparison.OrdinalIgnoreCase) || a.Entry.Description.Contains("Melee", StringComparison.OrdinalIgnoreCase)) &&
            (!kind.Contains("ranged", StringComparison.OrdinalIgnoreCase) || a.Entry.Description.Contains("Ranged", StringComparison.OrdinalIgnoreCase))).ToList();
        if (Regex.IsMatch(text, @"\bchoosing between\b", Rx))
        {
            var mentioned = eligible.Where(a => text.Contains(a.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (mentioned.Count > 0) eligible = mentioned;
        }
        if (eligible.Count == 0) return null;
        return new() { [eligible.MaxBy(a => a.Damage)!] = CountWord(generic.Groups[1].Value) };
    }
    // Estimate repeatable off-turn references to the same attacks. Direct, separately
    // written damage scales independently, but a legendary attack referencing a
    // weapon inherits its dice. Count those references in the Multiattack budget.
    private static Dictionary<Attack, int> LinkedAttacks(StatBlockData data, List<Attack> attacks)
    {
        (double Damage, Dictionary<Attack, int> Counts) Option(StatBlockEntry e)
        {
            if (Limited.IsMatch(e.Name ?? "")) return (0, new());
            var direct = AttackDamage(e);
            if (direct > 0) return (direct, new());
            var description = e.Description ?? string.Empty;
            if (!Regex.IsMatch(description, @"\b(?:makes?|uses?|attacks?)\b", Rx)) return (0, new());
            var parsed = ParseRoutine(description, attacks);
            if (parsed is null)
            {
                var named = attacks.LastOrDefault(a => Regex.IsMatch(description, @"\b" + Regex.Escape(a.Name) + @"s?\b", Rx));
                if (named is null) return (0, new());
                parsed = new() { [named] = 1 };
            }
            return (Total(parsed), parsed);
        }
        var result = new Dictionary<Attack, int>();
        void Include(Dictionary<Attack, int> counts)
        { foreach (var pair in counts) result[pair.Key] = result.GetValueOrDefault(pair.Key) + pair.Value; }
        var bonus = data.BonusActions.Select(Option).OrderByDescending(x => x.Damage).FirstOrDefault();
        if (bonus.Counts is not null) Include(bonus.Counts);
        var headerCount = Regex.Match(data.LegendaryActions.Header ?? "", @"\(\s*(\d+)\s+actions?", Rx);
        var cap = data.LegendaryActions.ActionsPerRound > 0 ? data.LegendaryActions.ActionsPerRound :
            data.LegendaryActionCount > 0 ? data.LegendaryActionCount : data.LegendaryActions.Uses > 0 ? data.LegendaryActions.Uses :
            headerCount.Success ? int.Parse(headerCount.Groups[1].Value, CultureInfo.InvariantCulture) : 3;
        cap = Math.Clamp(cap, 0, 10);
        var options = data.LegendaryActions.Entries.Select(e =>
        {
            var match = Regex.Match(e.Name ?? "", @"\bcosts?\s+(\d+)\b", Rx);
            var cost = e.Cost > 0 ? e.Cost : match.Success ? int.Parse(match.Groups[1].Value) : 1;
            var option = Option(e);
            return (Cost: cost, option.Damage, option.Counts);
        }).Where(o => o.Cost > 0 && o.Damage > 0).ToList();
        var best = new double[cap + 1];
        var selected = new Dictionary<Attack, int>[cap + 1];
        selected[0] = new();
        for (var i = 1; i <= cap; i++)
        {
            best[i] = best[i - 1]; selected[i] = new(selected[i - 1]);
            foreach (var option in options.Where(o => o.Cost <= i))
            {
                if (best[i - option.Cost] + option.Damage <= best[i]) continue;
                best[i] = best[i - option.Cost] + option.Damage;
                selected[i] = new(selected[i - option.Cost]);
                foreach (var pair in option.Counts) selected[i][pair.Key] = selected[i].GetValueOrDefault(pair.Key) + pair.Value;
            }
        }
        Include(selected[cap]);
        return result;
    }
    private static double Total(Dictionary<Attack, int> counts) => counts.Sum(x => x.Key.Damage * x.Value);
    private static string AttackList(Dictionary<Attack, int> counts) => string.Join(" and ", counts.Where(kv => kv.Value > 0).Select(kv => $"{kv.Value} attack{(kv.Value == 1 ? "" : "s")} using {kv.Key.Name}"));
    private static void AddAttack(Dictionary<Attack, int> counts, Attack a) => counts[a] = counts.GetValueOrDefault(a) + 1;

    private static Plan BuildMultiattackPlan(StatBlockData original, double factor, List<string> notes)
    {
        var plan = new Plan();
        if (Math.Abs(factor - 1) < .00001) return plan;
        var attacks = original.Actions.Where(e => !IsMulti(e) && !Limited.IsMatch(e.Name ?? "") &&
            Regex.IsMatch(e.Description ?? "", @"\b(?:weapon|spell|melee|ranged) attack\s*:", Rx) &&
            !Regex.IsMatch(e.Description ?? "", @"\b(?:each creature|all creatures|up to \w+ targets|one use|expends? a|cannot use)\b", Rx))
            .Select(e => new Attack(e, Name(e), AttackDamage(e))).Where(a => a.Name.Length > 0 && a.Damage > 0)
            .OrderBy(a => a.Damage).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (attacks.Count == 0) { notes.Add("No repeatable direct attack was confidently identified for automatic Multiattack changes."); return plan; }
        if (attacks.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != attacks.Count)
        { notes.Add("Several attacks share a name; their existing action structure is preserved."); return plan; }
        var multi = original.Actions.FirstOrDefault(IsMulti);
        if (multi is null && original.Actions.Any(e => MonsterPoiseCatalog.IsMulti(e.Name)))
        { notes.Add("Multiaction retained; special action routines are not rewritten."); return plan; }
        Dictionary<Attack, int> routine;
        var added = new Dictionary<Attack, int>();
        bool alternatives = false;
        Dictionary<Attack, int>[]? originalRoutines = null;
        bool choosing = false;
        if (multi is not null)
        {
            if (ComplexMulti.IsMatch(multi.Description) || multi.Options.Count + multi.Subentries.Count + multi.Bullets.Count > 0)
            {
                notes.Add("Conditional or choice-based Multiattack retained; damage dice are scaled without rewriting its special rules."); return plan;
            }
            choosing = Regex.IsMatch(multi.Description, @"\bchoosing between\b", Rx);
            var branches = choosing ? new[] { multi.Description } : Regex.Split(multi.Description, @"\bor\b|\balternatively\b", Rx).Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
            alternatives = branches.Length > 1 || choosing;
            var parsed = branches.Select(s => ParseRoutine(s, attacks)).ToArray();
            // Reuse explicit fixed attack combinations when every slot maps to a safe
            // repeatable action. Flexible or special routines retain existing safeguards.
            var mechanics = MonsterMechanicsEngine.Read(original);
            if (mechanics is not null && MonsterMechanicsEngine.CanPlan(original, mechanics) &&
                mechanics.Routines.All(r => r?.Slots is { Count: > 0 } && r.Slots.All(s => s is not null && s.Count is > 0 and <= 20 && s.Choices is { Count: 1 } && s.Choices[0] is not null && s.Choices[0].MaxUses is null)))
            {
                var indexed = mechanics.Effects.ToDictionary(e => e.Id, StringComparer.Ordinal);
                var mapped = new List<Dictionary<Attack, int>>();
                foreach (var r in mechanics.Routines)
                {
                    var counts = new Dictionary<Attack, int>();
                    foreach (var slot in r.Slots)
                    {
                        if (string.IsNullOrWhiteSpace(slot.Choices[0].EffectId) || !indexed.TryGetValue(slot.Choices[0].EffectId, out var effect) || !effect.AttackRoll || effect.MaxUsesPerTurn is not null || effect.Availability is not null || effect.AttackRollPatterns.Count > 0) { counts.Clear(); break; }
                        var attack = attacks.FirstOrDefault(a => string.Equals(a.Entry.Name.Trim(), effect.Name, StringComparison.OrdinalIgnoreCase));
                        if (attack is null) { counts.Clear(); break; }
                        counts[attack] = counts.GetValueOrDefault(attack) + slot.Count;
                    }
                    if (counts.Count > 0) mapped.Add(counts);
                }
                if (mapped.Count == mechanics.Routines.Count) { parsed = mapped.ToArray(); alternatives = mapped.Count > 1; }
            }
            if (parsed.Length == 0 || parsed.Any(r => r is null))
            { notes.Add("Multiattack could not be fully interpreted; its wording is preserved."); return plan; }
            originalRoutines = parsed.Select(r => r!).ToArray();
            routine = new(originalRoutines.MaxBy(Total)!);
            // Do not rewrite a routine that references an action not eligible for safe repetition.
            var unmodelled = original.Actions.Where(e => !IsMulti(e) && attacks.All(a => !ReferenceEquals(a.Entry, e)))
                .Any(e => Name(e).Length > 2 && Regex.IsMatch(multi.Description, @"\b" + Regex.Escape(Name(e)) + @"s?\b", Rx));
            if (unmodelled) { notes.Add("Multiattack includes a special action; its original wording is preserved."); return plan; }
        }
        else routine = new() { [attacks[^1]] = 1 };
        var linked = LinkedAttacks(original, attacks);
        var linkedDamage = Total(linked);
        var initialMain = Total(routine);
        var initial = initialMain + linkedDamage;
        var target = initial * factor;
        double Combined() => Total(routine) + linkedDamage;
        if (factor > 1)
        {
            if (multi is null)
            {
                // Begin with an affordable pair, preferably distinct attacks where possible.
                var pair = (from a in attacks from b in attacks
                    where a.Damage + b.Damage >= initialMain && a.Damage + b.Damage + linkedDamage <= target + .0001
                    orderby a.Damage + b.Damage, ReferenceEquals(a, b), a.Name, b.Name
                    select (a, b)).FirstOrDefault();
                if (pair.a is null) return plan;
                routine.Clear(); AddAttack(routine, pair.a); AddAttack(routine, pair.b);
                AddAttack(added, pair.a); AddAttack(added, pair.b);
                plan.Add = true;
            }
            var i = 0;
            // Cycle through repeatable attacks in ascending damage order. Cap generated counts for usability.
            while (routine.Values.Sum() < 100 && Combined() + attacks[i % attacks.Count].Damage <= target + .0001)
            {
                var a = attacks[i++ % attacks.Count]; AddAttack(routine, a); AddAttack(added, a);
            }
            if (added.Count == 0) return plan;
            var current = Combined();
            // Reset the added attacks to their base dice at the breakpoint, then scale the residual.
            // When every attack was added, the residual is shared; otherwise prefer unexpanded attacks.
            var residual = target / Math.Max(1, current);
            var adjustable = attacks.Where(a => !added.ContainsKey(a)).Sum(a => a.Damage * (routine.GetValueOrDefault(a) + linked.GetValueOrDefault(a)));
            foreach (var attack in attacks)
            {
                var scale = residual;
                if (!alternatives && adjustable > 0 && (routine.ContainsKey(attack) || linked.ContainsKey(attack)))
                    scale = added.ContainsKey(attack) ? 1 : 1 + (target - current) / adjustable;
                plan.Factors[attack.Entry] = scale;
            }
            if (plan.Add) plan.FixedRoutines = new() { routine };
            else plan.Extra = added;
            plan.Text = plan.Add ? $"The creature makes {AttackList(routine)}." :
                multi!.Description.TrimEnd().TrimEnd('.') + $". In addition, the creature makes {AttackList(added)} as part of this action.";
            notes.Add($"Multiattack expanded by {added.Values.Sum() - (plan.Add ? 1 : 0)} attack(s), using repeatable attacks in ascending damage order.");
            if (linkedDamage > 0) notes.Add("Recognised repeatable off-turn attack references were included in the shared damage budget.");
            if (alternatives) notes.Add("The additional attack applies to each original Multiattack alternative; their relative DPR can differ.");
        }
        else if (multi is not null && originalRoutines is not null)
        {
            // Reduce the actual number of attacks before shrinking dice. Round the original count
            // proportionally, retaining different attack types when affordable and preserving simple alternatives.
            var reduced = new List<Dictionary<Attack, int>>();
            foreach (var branch in originalRoutines)
            {
                var result = new Dictionary<Attack, int>(branch);
                var originalCount = branch.Values.Sum();
                var desiredCount = Math.Clamp(Round(originalCount * factor), 1, originalCount);
                while (result.Values.Sum() > desiredCount)
                {
                    var candidate = result.Where(kv => kv.Value > 0)
                        .OrderByDescending(kv => kv.Value > 1).ThenByDescending(kv => kv.Value)
                        .ThenByDescending(kv => kv.Key.Damage).ThenBy(kv => kv.Key.Name, StringComparer.OrdinalIgnoreCase).First().Key;
                    if (--result[candidate] == 0) result.Remove(candidate);
                }
                reduced.Add(result);
            }
            if (reduced.Zip(originalRoutines, (r, o) => r.Values.Sum() == o.Values.Sum()).All(x => x)) return plan;
            var maxReduced = reduced.MaxBy(Total)!;
            var oneAttack = reduced.All(r => r.Values.Sum() == 1);
            // Removing Multiattack exposes every standalone attack, so include the strongest as a floor.
            var mainDamage = oneAttack ? attacks[^1].Damage : Total(maxReduced);
            var residual = Math.Min(1, target / Math.Max(1, mainDamage + linkedDamage));
            foreach (var attack in attacks) plan.Factors[attack.Entry] = residual;
            if (oneAttack) plan.Remove = true;
            else if (choosing || (!alternatives && attacks.All(a => !Regex.IsMatch(multi.Description, @"\b" + Regex.Escape(a.Name.TrimEnd('s')) + @"(?:s|es)?\b", Rx))))
            {
                var count = maxReduced.Values.Sum();
                plan.GenericReducedCount = count;
                plan.Text = Regex.Replace(multi.Description, @"\b(" + Number + @")\s+((?:(?:melee|ranged|weapon|weapons)\s+)*attacks?)\b", m => $"{count} {m.Groups[2].Value}", Rx);
            }
            else
            {
                plan.FixedRoutines = reduced;
                plan.Text = "The creature makes " + string.Join(" or ", reduced.Select(AttackList).Distinct()) + ".";
            }
            notes.Add($"Multiattack reduced from {routine.Values.Sum()} to {maxReduced.Values.Sum()} attack(s); remaining attack damage is rescaled to the lower budget.");
            if (linkedDamage > 0) notes.Add("Legendary and bonus-action attack references retain their action economy and share the reduced damage budget.");
        }
        return plan;
    }
}
