using System.Text.RegularExpressions;
using Website_of_Everything.Models;

namespace Website_of_Everything.Services;

/// <summary>Finds actual named attack and saving-throw effects in a stat block.
/// Bullets belong to their parent; named options of an effect are only separate
/// when the parent is a container rather than an attack/save effect itself.</summary>
public static class MonsterPoiseCatalog
{
    public sealed record Effect(string Name, string Section, bool Attack, bool Save, bool Primary)
    {
        public string Text { get; init; } = "";
        public IReadOnlyList<List<int>> RollPatterns { get; init; } = Array.Empty<List<int>>();
        public IReadOnlyList<int> DefaultRollPattern { get; init; } = Array.Empty<int>();
    }
    private static readonly Regex AttackPattern = new(@"\b(?:melee|ranged)\s+(?:(?:or\s+(?:melee|ranged)|weapon|spell|macro)\s+)*attack(?:\s+roll)?\s*[:.]|[+−-]\s*\d+\s+to hit\b|\bmakes?\s+(?:an?\s+)?(?:melee|ranged|spell|weapon)\s+attack\s+roll\b", RegexOptions.IgnoreCase);
    private static readonly Regex SavePattern = new(@"\bDC\s*\d+\s*(?:\([^)]*\)\s*)?(?:Strength|Dexterity|Constitution|Intelligence|Wisdom|Charisma|Str|Dex|Con|Int|Wis|Cha)\s+(?:saving throw|save)\b|\b(?:Strength|Dexterity|Constitution|Intelligence|Wisdom|Charisma)\s+saving throw\s*[:.]\s*DC\s*\d+|\b(?:must|forced to|forces?\b[^.!?]{0,100}\bto)\s+(?:make|succeed(?: on)?|attempt|roll)\b[^.!?]{0,100}\bsaving throw\b", RegexOptions.IgnoreCase);
    public static bool IsMulti(string name) => Regex.IsMatch(name, @"^\s*multi[- ]?(?:attack|action)\b", RegexOptions.IgnoreCase);
    private static string FullText(StatBlockEntry e) => string.Join(" ", new[] { e.Description, e.AdditionalText }.Concat(e.Options.Concat(e.Subentries).Concat(e.Bullets).Select(FullText)));
    private static string OwnText(StatBlockEntry e) => string.Join(" ", new[] { e.Description, e.AdditionalText }.Concat(e.Bullets.Select(FullText)).Concat(e.Options.Concat(e.Subentries).Where(x => string.IsNullOrWhiteSpace(x.Name)).Select(FullText)));
    public static IReadOnlyList<Effect> Find(StatBlockData data)
    {
        var metadata = MonsterMechanicsEngine.Read(data);
        if (metadata is not null)
        {
            // The live text is retained for legacy routine fallback and display only.
            // Attack/save recognition normally comes straight from mechanical metadata.
            var texts = new Dictionary<(string Section, string Name), string>();
            void Visit(StatBlockEntry entry, string section, string prefix)
            {
                if (string.IsNullOrWhiteSpace(entry.Name)) return;
                var name = prefix + entry.Name.Trim();
                texts.TryAdd((section, name), FullText(entry));
                foreach (var child in entry.Options.Concat(entry.Subentries)) Visit(child, section, name + " / ");
            }
            void Add(IEnumerable<StatBlockEntry> entries, string section)
            { foreach (var entry in entries) Visit(entry, section, ""); }
            Add(data.Actions, "Action"); Add(data.BonusActions, "Bonus action"); Add(data.Reactions, "Reaction");
            Add(data.LegendaryActions.Entries, "Legendary action"); Add(data.LegendaryReactions.Entries, "Legendary reaction");
            Add(data.MythicActions.Entries, "Mythic action"); Add(data.LairActions.Entries, "Lair action"); Add(data.Traits, "Trait");
            var effects = metadata.Effects.Where(e => e.AttackRoll || e.ForcesSave).ToList();
            if (effects.All(e => texts.ContainsKey((e.Section, e.Name))) &&
                effects.Select(e => e.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == effects.Count)
                return effects.Select(e => new Effect(e.Name, e.Section, e.AttackRoll, e.ForcesSave, e.Section == "Action")
                    { Text = texts[(e.Section, e.Name)], RollPatterns = e.AttackRollPatterns, DefaultRollPattern = e.DefaultRollPattern }).ToList();
        }
        return FindFromText(data);
    }

    private static IReadOnlyList<Effect> FindFromText(StatBlockData data)
    {
        var result = new List<Effect>();
        void Visit(StatBlockEntry e, string section, string prefix, bool primary)
        {
            if (string.IsNullOrWhiteSpace(e.Name) || IsMulti(e.Name) || e.Name.Equals("Poise Generation", StringComparison.OrdinalIgnoreCase)) return;
            var name = prefix + e.Name.Trim();
            var own = OwnText(e);
            var attack = AttackPattern.IsMatch(own);
            var save = SavePattern.IsMatch(own);
            if (attack || save)
            {
                // The parent is already an effect: nested text modifies it, not its count.
                var text = FullText(e);
                result.Add(new(name, section, AttackPattern.IsMatch(text), SavePattern.IsMatch(text), primary) { Text = text });
                return;
            }
            foreach (var child in e.Options.Concat(e.Subentries))
                Visit(child, section, name + " / ", primary);
        }
        void Add(IEnumerable<StatBlockEntry> entries, string section, bool primary = false)
        { foreach (var entry in entries) Visit(entry, section, "", primary); }
        Add(data.Actions, "Action", true);
        Add(data.BonusActions, "Bonus action");
        Add(data.Reactions, "Reaction");
        Add(data.LegendaryActions.Entries, "Legendary action");
        Add(data.LegendaryReactions.Entries, "Legendary reaction");
        Add(data.MythicActions.Entries, "Mythic action");
        Add(data.LairActions.Entries, "Lair action");
        Add(data.Traits, "Trait");
        return result.GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.Count() == 1 ? g.First() : g.First() with { Attack = g.Any(x => x.Attack), Save = g.Any(x => x.Save) }).ToList();
    }
    private const string Number = @"(?:\d+|one|two|three|four|five|six|seven|eight|nine|ten|once|twice|thrice)";
    private static int ParseCount(string value) => int.TryParse(value, out var n) ? Math.Clamp(n, 0, 10) : value.ToLowerInvariant() switch { "once" => 1, "twice" => 2, "thrice" => 3, "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10, _ => 0 };
    private static string AttackName(Effect e) => Regex.Replace(e.Name.Split(" / ").Last(), @"\s*(?:\([^)]*\)|,\s*\+\d+|[.*])\s*$", "").Trim();
    private static string NamePattern(Effect e)
    {
        var name = AttackName(e);
        var stem = name.EndsWith("s", StringComparison.OrdinalIgnoreCase) && !name.EndsWith("ss", StringComparison.OrdinalIgnoreCase) ? name[..^1] : name;
        return $@"(?<![\w]){Regex.Escape(stem)}s?(?![\w])";
    }
    private static bool Mentions(string text, Effect e) => Regex.IsMatch(text, NamePattern(e), RegexOptions.IgnoreCase);
    private static int CountBefore(string text, Effect e)
    {
        var name = NamePattern(e);
        var match = Regex.Match(text, $@"\b({Number}|a|an|second|third)\s+(?:times?\s+)?(?:attacks?\s+)?(?:each\s+)?(?:(?:with|using)\s+)?(?:either\s+)?(?:(?:its|his|her|their)\s+)?{name}", RegexOptions.IgnoreCase);
        if (match.Success) return Regex.IsMatch(match.Groups[1].Value, @"^(a|an|second|third)$", RegexOptions.IgnoreCase) ? 1 : ParseCount(match.Groups[1].Value);
        match = Regex.Match(text, $@"{name}\s+(?:attacks?\s+)?(?:(once|twice|thrice)\b|({Number})\s+times?\b)", RegexOptions.IgnoreCase);
        return match.Success ? ParseCount(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value) : 0;
    }
    private static int GenericCount(string text)
    {
        var match = Regex.Match(text, $@"\b({Number}|a|an|second|third)\s+(?:(?:melee|ranged|weapon|weapons|spell)\s+)*attacks?\b|\battacks?\s+({Number})(?:\s+times?)?\b", RegexOptions.IgnoreCase);
        if (!match.Success) return 0;
        var value = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
        return Regex.IsMatch(value, @"^(a|an|second|third)$", RegexOptions.IgnoreCase) ? 1 : ParseCount(value);
    }
    private static bool IsWeapon(Effect e) => !Regex.IsMatch(e.Text, @"\b(?:melee|ranged)\s+spell\s+attack\b", RegexOptions.IgnoreCase);
    private static bool HasAttackType(Effect e, string type) => Regex.IsMatch(e.Text, $@"\b{type}\b[^.!?]{{0,45}}\battack\b", RegexOptions.IgnoreCase);
    private static List<Effect> Eligible(string text, List<Effect> primary)
    {
        var named = primary.Where(e => Mentions(text, e)).GroupBy(AttackName, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderBy(e => e.Name.Length).First()).ToList();
        if (named.Count > 0 && !Regex.IsMatch(text, @"\bmust include\b", RegexOptions.IgnoreCase)) return named;
        var pool = primary.Where(e => !Regex.IsMatch(e.Name, @"\b(?:Recharge|Mythic|\d+\s*/\s*(?:Day|Rest|Week|Turn))\b", RegexOptions.IgnoreCase));
        if (Regex.IsMatch(text, @"\bweapons? attacks?\b", RegexOptions.IgnoreCase)) pool = pool.Where(IsWeapon);
        if (Regex.IsMatch(text, @"\bmelee (?:weapon )?attacks?\b", RegexOptions.IgnoreCase)) pool = pool.Where(e => HasAttackType(e, "melee"));
        if (Regex.IsMatch(text, @"\branged (?:weapon )?attacks?\b", RegexOptions.IgnoreCase)) pool = pool.Where(e => HasAttackType(e, "ranged"));
        return pool.ToList();
    }
    private static double Score(IEnumerable<Effect> plan, Func<Effect, double> gain) => plan.Sum(gain);
    private static List<Effect> Best(IEnumerable<List<Effect>> plans, Func<Effect, double> gain) => plans.OrderByDescending(p => Score(p, gain)).ThenByDescending(p => p.Count).FirstOrDefault() ?? new();
    internal static int Limit(string text, Effect e, int fallback)
    {
        var name = NamePattern(e);
        var match = Regex.Match(text, $@"{name}\s+(?:attacks?\s+)?(?:(?:can|may)\s+(?:be used\s+)?|is used\s+)?(?:only|at most|no more than)\s+({Number})\b|\b(?:only|at most|no more than|up to)\s+(?:(?:make|use)\s+)?({Number})\s+(?:attacks?\s+with\s+)?(?:(?:its|his|her|their)\s+)?{name}", RegexOptions.IgnoreCase);
        if (match.Success) return ParseCount(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value);
        if (Regex.IsMatch(text, $@"{name}\s+(?:attack\s+)?(?:can (?:only )?be used|may (?:only )?be used)\s+(?:only\s+)?once\b", RegexOptions.IgnoreCase)) return 1;
        if (Regex.IsMatch(text, $@"\b(?:use|make)\s+(?:(?:its|his|her|their)\s+)?{name}\s+(?:attacks?\s+)?(?:only\s+)?once\s+per\s+(?:turn|round|multiattack)\b", RegexOptions.IgnoreCase)) return 1;
        if (Regex.IsMatch(e.Text, @"\b(?:can|may) (?:only )?use this (?:attack|action) (?:only )?once per (?:turn|round)\b", RegexOptions.IgnoreCase)) return 1;
        return fallback;
    }
    private static List<Effect> Fill(List<Effect> plan, int total, List<Effect> pool, string text, Func<Effect,double> gain)
    {
        foreach (var e in pool.OrderByDescending(gain))
        {
            var room = Math.Min(total - plan.Count, Limit(text, e, total) - plan.Count(x => x == e));
            if (room > 0) plan.AddRange(Enumerable.Repeat(e, room));
            if (plan.Count >= total) break;
        }
        return plan;
    }
    private static List<Effect> ParseClause(string text, List<Effect> primary, Func<Effect,double> gain, string restrictions = "")
    {
        text = Regex.Split(text, @",\s*(?:and\s+)?(?:if|one of which|each of which|either of which|up to \w+ of which|as well as one additional)\b|\s*\((?:or freely replace|choosing between melee or ranged)[^)]*\)", RegexOptions.IgnoreCase)[0];
        if (Regex.IsMatch(text, @"\b(?:if|available|charged|activated|spending)\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(text, @"^\s*(?:if[^,]*,)", RegexOptions.IgnoreCase)) return new();
        var pool = Eligible(text, primary);
        var named = primary.Where(e => Mentions(text,e)).GroupBy(AttackName, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderBy(e => e.Name.Length).First()).ToList();
        var generic = GenericCount(text);
        // A generic heading followed by a specification is a single budget, not extra attacks.
        var colon = text.IndexOf(':');
        if (colon >= 0 && generic > 0) text = text[(colon+1)..];
        // Counted alternatives are complete competing routines, not additive attacks.
        var parts = Regex.Split(text, @"\s*,?\s+or\s+", RegexOptions.IgnoreCase);
        if (parts.Length > 1 && parts.All(t => GenericCount(t) > 0 || named.Any(e => CountBefore(t,e) > 0) || Regex.IsMatch(t, @"\b(?:each once|once each|one (?:attack )?each)\b", RegexOptions.IgnoreCase)))
        {
            var alternatives = parts.Select(t => Regex.IsMatch(t, @"\beach once\b", RegexOptions.IgnoreCase)
                ? primary.Where(e => Mentions(t,e)).ToList() : ParseClause(t,primary,gain,restrictions)).ToList();
            return Best(alternatives,gain);
        }
        // "uses its A or B twice" shares one frequency between the alternatives.
        if (generic == 0 && named.Count > 1 && Regex.IsMatch(text, @"\b(?:or|either)\b", RegexOptions.IgnoreCase)
            && !Regex.IsMatch(text, @"\b(?:each once|once each)\b", RegexOptions.IgnoreCase))
        {
            var counts = named.Select(e => CountBefore(text,e)).Where(n => n > 0).ToList();
            if (counts.Count == 1) return Fill(new(), counts[0], named, text + " " + restrictions, gain);
        }
        var plan = new List<Effect>();
        bool each = Regex.IsMatch(text, @"\b(?:one (?:attack )?each|once each|each once|each one)\b", RegexOptions.IgnoreCase);
        bool choice = Regex.IsMatch(text, @"\b(?:choosing|choose|either|or)\b", RegexOptions.IgnoreCase);
        foreach (var e in named.OrderBy(e => Regex.Match(text, NamePattern(e), RegexOptions.IgnoreCase).Index))
        {
            var count = CountBefore(text,e);
            if (each && !choice) count = 1;
            if (count > 0) plan.AddRange(Enumerable.Repeat(e, Math.Min(count,10-plan.Count)));
        }
        if (generic > 0)
        {
            if (choice && named.Count > 1 && !Regex.IsMatch(text, @"\b(?:must include|each once|once each|one (?:attack )?each)\b", RegexOptions.IgnoreCase) && plan.Select(e => e.Name).Distinct().Count() == 1)
                plan.Clear();
            // "two attacks with its Bite" is counted once; named requirements reserve slots.
            if (plan.Count > generic) return plan;
            if (plan.Count < generic) Fill(plan,generic,pool,text + " " + restrictions,gain);
        }
        else if (choice && named.Count > 1 && plan.Select(e => e.Name).Distinct().Count() == 1 && !each)
        {
            // A shared frequency applies to the best of the alternatives.
            plan = Fill(new(), plan.Count, named, text + " " + restrictions, gain);
        }
        else if (plan.Count == 0 && named.Count > 0)
        {
            // An unquantified named use is one attack, choosing the best if alternatives exist.
            plan.AddRange(choice ? named.OrderByDescending(gain).Take(1) : named);
        }
        return plan;
    }
    public sealed record AttackPlan(IReadOnlyList<Effect> Attacks, string? Notice);
    public static AttackPlan PlanAttacks(StatBlockData data, IReadOnlyList<Effect> effects, Func<Effect,double> gain, Func<MonsterMechanicalEffect,bool>? available = null, Func<Effect,int>? rollCount = null)
    {
        rollCount ??= _ => 1;
        var primary = effects.Where(e => e.Attack && e.Primary).ToList();
        var byName = primary.ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
        var structured = MonsterMechanicsEngine.Select(data, e => e.AttackRoll && byName.TryGetValue(e.Name, out var action) ? gain(action) : 0, available, e => e.AttackRoll && byName.TryGetValue(e.Name, out var action) ? rollCount(action) : 0);
        if (structured is not null && structured.Uses.Where(e => e.AttackRoll).All(e => byName.ContainsKey(e.Name)))
        {
            var attacks = structured.Uses.Where(e => e.AttackRoll).Select(e => byName[e.Name]).ToList();
            var notice = attacks.Sum(rollCount) > 10 ? "Multiattack exceeds the ten-attack calculator limit." : null;
            return new(attacks.Take(10).ToList(), notice);
        }
        var fallback = PlanAttacksFromText(data, primary, gain);
        if (data.Mechanics is not null)
        {
            var note = "Structured routine needs review or is out of date; using the legacy estimate.";
            fallback = fallback with { Notice = string.IsNullOrWhiteSpace(fallback.Notice) ? note : note + " " + fallback.Notice };
        }
        return fallback;
    }

    private static AttackPlan PlanAttacksFromText(StatBlockData data, List<Effect> primary, Func<Effect,double> gain)
    {
        var multi = data.Actions.FirstOrDefault(e => IsMulti(e.Name));
        if (primary.Count == 0) return new(new List<Effect>(), null);
        if (multi is null) return new(primary.OrderByDescending(gain).Take(1).ToList(), null);
        var source = FullText(multi);
        var reviewed = MonsterPoiseRoutineOverrides.Resolve(data.Title, multi.Description, primary, gain);
        if (reviewed is not null) return reviewed;
        // Conditional riders and extra attacks requiring a resource are not assumed to occur every round.
        var sentences = Regex.Split(source, @"(?<=[.!?])\s+");
        var main = sentences[0];
        var baseMain = Regex.Split(main, @"(?:,|:)\s*(?:(?:one|two|three|four|five|either|each|any|up to two)\s+of (?:which|them)|(?:each|either) of which|(?:it|he|she|they) can replace)\b", RegexOptions.IgnoreCase)[0];
        var alternatives = new List<List<Effect>>();
        // Multiattack sometimes contains a bulleted menu of mutually exclusive routines.
        if (Regex.IsMatch(source, @"\b(?:chooses? one of|one of (?:two|three|the following) options)\b", RegexOptions.IgnoreCase) && (source.Contains('•') || multi.Bullets.Count > 0 || multi.Options.Count > 0))
        {
            var options = source.Contains('•') ? Regex.Split(source, @"•").Skip(1) : multi.Bullets.Concat(multi.Options).Select(FullText);
            foreach (var b in options) alternatives.Add(ParseClause(b,primary,gain,source));
        }
        else
        {
            var plan = new List<Effect>();
            foreach (var clause in Regex.Split(baseMain, @"\s*,?\s*\bthen\b\s+|\s*,\s*(?:and\s+)?(?=uses?\s+|attacks?\s+(?:once|twice|thrice)\b)", RegexOptions.IgnoreCase))
                plan.AddRange(ParseClause(clause,primary,gain,source));
            alternatives.Add(plan);
            foreach (var sentence in sentences.Skip(1))
            {
                if (Regex.IsMatch(sentence, @"^\s*Alternatively\b", RegexOptions.IgnoreCase)) alternatives.Add(ParseClause(sentence,primary,gain,source));
                else if (Regex.IsMatch(sentence, @"^\s*(?:(?:It|He|She|They)\s+then\b|In addition,\s+the creature makes\b)", RegexOptions.IgnoreCase))
                    foreach (var routine in alternatives) routine.AddRange(ParseClause(sentence,primary,gain,source));
            }
        }
        // Apply explicit, unconditional named substitutions, one or more as specified.
        // Conditional recharge/hit/mythic substitutions remain excluded from the baseline.
        foreach (var sentence in sentences.Skip(1).Concat(new[]{main.Contains("replace", StringComparison.OrdinalIgnoreCase) ? main[(main.IndexOf("replace",StringComparison.OrdinalIgnoreCase))..] : ""}))
        {
            if (!Regex.IsMatch(sentence, @"\breplace\b", RegexOptions.IgnoreCase) || Regex.IsMatch(sentence, @"\b(?:if|available|charged|activated)\b", RegexOptions.IgnoreCase)) continue;
            var m = Regex.Match(sentence, @"\breplace\s+(.*?)\s+with\s+(.*)", RegexOptions.IgnoreCase);
            if (!m.Success) continue;
            var from = m.Groups[1].Value; var to = m.Groups[2].Value;
            var targets = primary.Where(e => Mentions(to,e)).OrderByDescending(gain).ToList();
            if (targets.Count == 0) continue;
            var nmatch = Regex.Match(from, $@"\b({Number})\b", RegexOptions.IgnoreCase);
            var prefix = Regex.Match(main, $@"\b({Number})\s+of which\b[^.!?]{{0,40}}\breplace\b", RegexOptions.IgnoreCase);
            int limit = nmatch.Success ? ParseCount(nmatch.Groups[1].Value) : prefix.Success ? ParseCount(prefix.Groups[1].Value) : Regex.IsMatch(from,@"\b(?:each|all)\b",RegexOptions.IgnoreCase) ? 10 : 1;
            var fromNamed = primary.Where(e => Mentions(from,e)).ToList();
            foreach (var routine in alternatives.ToList())
            {
                var revised = routine.ToList();
                var indices = Enumerable.Range(0,revised.Count).Where(i => fromNamed.Count == 0 || fromNamed.Contains(revised[i])).OrderBy(i => gain(revised[i])).Take(limit).ToList();
                foreach (var i in indices) if (gain(targets[0]) > gain(revised[i])) revised[i] = targets[0];
                alternatives.Add(revised);
            }
        }
        var best = Best(alternatives.Where(a => a.Count > 0),gain);
        if (best.Count == 0) return new(primary.OrderByDescending(gain).Take(1).ToList(), "Multiattack could not be fully recognised; one permitted action attack is estimated.");
        var notice = best.Count > 10 ? "Multiattack exceeds the ten-attack calculator limit." : null;
        if (notice is null && Regex.IsMatch(source, @"\b(?:additional (?:weapon )?attacks?|if (?:it|its|both|one|the|she|he|they)|can be replaced|can replace|may replace|can exchange|in place of)\b", RegexOptions.IgnoreCase))
            notice = "Baseline routine; conditional or resource-dependent attacks may not be included.";
        return new(best.Take(10).ToList(),notice);
    }
    public static Dictionary<string,int> DefaultAttacks(StatBlockData data, IReadOnlyList<Effect> effects)
    {
        var plan = PlanAttacks(data,effects,_ => 0);
        return effects.Where(e => e.Attack).ToDictionary(e => e.Name,e => plan.Attacks.Count(a => a.Name.Equals(e.Name,StringComparison.OrdinalIgnoreCase)),StringComparer.OrdinalIgnoreCase);
    }
}
