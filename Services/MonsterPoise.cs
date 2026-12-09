using System.Globalization;
using System.Text.RegularExpressions;
using Website_of_Everything.Models;

namespace Website_of_Everything.Services;

public enum PoiseSaveKind { MakesSave, SucceedsSave, FailsSave, ForcesSave, TargetSucceeds, TargetFails }

public sealed class PoiseAttackSlot
{
    public string Name { get; set; } = "";
    public string Section { get; set; } = "";
    public bool OnAttack { get; set; } = true;
    public bool OnHit { get; set; } = true;
    // Null retains compatibility with settings that used one global amount per trigger.
    // Explicit zero disables this trigger for this attack only.
    private int? attackGain;
    private int? hitGain;
    public int? AttackGain { get => attackGain; set => attackGain = value.HasValue ? Math.Clamp(value.Value, 0, 12) : null; }
    public int? HitGain { get => hitGain; set => hitGain = value.HasValue ? Math.Clamp(value.Value, 0, 12) : null; }
    public int EffectiveAttackGain(int legacy) => AttackGain ?? (OnAttack ? Math.Clamp(legacy, 0, 12) : 0);
    public int EffectiveHitGain(int legacy) => HitGain ?? (OnHit ? Math.Clamp(legacy, 0, 12) : 0);
    // A consolidated roll can represent several projectiles. The per-effect gain stays 0–12;
    // multiple generation events may accumulate before/after the one actual roll.
    public int TriggerMultiplier { get; set; } = 1;
    public int RollPatternIndex { get; set; } = -1;
    public bool PerProjectile { get; set; }
    public PoiseAttackSlot Copy() => (PoiseAttackSlot)MemberwiseClone();
}

public sealed class PoiseSaveSlot
{
    public string Name { get; set; } = "";
    public string Section { get; set; } = "";
    public PoiseSaveKind Kind { get; set; }
    // 0 = before first attack, n = after attack n; order in list breaks ties.
    public int AfterAttack { get; set; }
    public int SuccessPercent { get; set; } = 60;
    public PoiseSaveSlot Copy() => (PoiseSaveSlot)MemberwiseClone();
}

public sealed class PoiseSettings
{
    private int startGain;
    public int Start { get => startGain; set => startGain = Math.Clamp(value, 0, 12); }
    private int attackGain;
    public int Attack { get => attackGain; set => attackGain = Math.Clamp(value, 0, 12); }
    private int hitGain;
    public int Hit { get => hitGain; set => hitGain = Math.Clamp(value, 0, 12); }
    private int allGain;
    public int All { get => allGain; set => allGain = Math.Clamp(value, 0, 12); }
    private int alliesGain;
    public int Allies { get => alliesGain; set => alliesGain = Math.Clamp(value, 0, 12); }
    private int saveGain;
    public int Save { get => saveGain; set => saveGain = Math.Clamp(value, 0, 12); }
    private int radius = 30;
    public int Radius { get => radius; set => radius = Math.Clamp(value, 0, 10000); }
    private int allyCount = 1;
    public int AllyCount { get => allyCount; set => allyCount = Math.Clamp(value, 0, 10); }
    private int enemyCount = 4;
    public int EnemyCount { get => enemyCount; set => enemyCount = Math.Clamp(value, 0, 10); }
    private int allyAttacks = 4;
    public int AllyAttacks { get => allyAttacks; set => allyAttacks = Math.Clamp(value, 0, 10); }
    private int enemyAttacks = 2;
    public int EnemyAttacks { get => enemyAttacks; set => enemyAttacks = Math.Clamp(value, 0, 10); }
    public bool MythicActive { get; set; }
    public bool RechargeAvailable { get; set; }
    public int CriticalMinimum { get; set; } = 20;
    public MonsterScalingStyle Style { get; set; } = MonsterScalingStyle.DnD;
    public List<PoiseAttackSlot> Attacks { get; set; } = new() { new() };
    // All selected named triggers, including legal attacks not used in the estimated routine.
    public List<PoiseAttackSlot> AttackSelections { get; set; } = new();
    public List<PoiseSaveSlot> Saves { get; set; } = new();
    public PoiseSettings Copy() => new()
    {
        Start = Start, Attack = Attack, Hit = Hit, All = All, Allies = Allies, Save = Save,
        Radius = Radius, AllyCount = AllyCount, EnemyCount = EnemyCount, AllyAttacks = AllyAttacks,
        EnemyAttacks = EnemyAttacks, CriticalMinimum = CriticalMinimum, Style = Style, MythicActive = MythicActive, RechargeAvailable = RechargeAvailable,
        Attacks = Attacks.Select(x => x.Copy()).ToList(), AttackSelections = AttackSelections.Select(x => x.Copy()).ToList(), Saves = Saves.Select(x => x.Copy()).ToList()
    };
    public int Get(int method) => method switch { 0 => Start, 1 => Attack, 2 => Hit, 3 => All, 4 => Allies, 5 => Save, _ => throw new ArgumentOutOfRangeException(nameof(method)) };
    public void Set(int method, int value)
    {
        switch (method) { case 0: Start = value; break; case 1: Attack = value; break; case 2: Hit = value; break; case 3: All = value; break; case 4: Allies = value; break; case 5: Save = value; break; default: throw new ArgumentOutOfRangeException(nameof(method)); }
    }
}

public static class MonsterPoise
{
    public const int Trials = 300;
    public static readonly string[] Methods = { "Start of turn", "Making an attack", "Hitting with an attack", "Grant all creatures", "Grant allied creatures", "Saving throws" };
    public sealed record Estimate(double SelfDpr, double AllyDpr, double EnemyHpLoss, double OffensiveCr, double DefensiveCr, double DeltaCr, double TargetCr, double RoundedCr)
    {
        public double FriendlyDpr => SelfDpr + AllyDpr;
    }
    public sealed record Sample(double SelfDpr, double AllyDpr, double EnemyHpLoss);
    public sealed record Application(StatBlockData Data, PoiseSettings Settings, Estimate Estimate);
    private sealed record Step(int Pre, int Hit, bool Attack, int Grant, double Chance);
    private static int Cap(int p) => Math.Clamp(p, 0, 12);
    private static int Faces(int p, int criticalMinimum) => p == 0 ? 0 : Math.Min(p + 1, 5) + (20 - criticalMinimum);
    private static double Damage(int p) => p == 0 ? 0 : 3.5 * (2 + Math.Max(0, (p - 4) / 2));
    private static double SaveChance(PoiseSaveSlot s) => s.Kind switch
    {
        PoiseSaveKind.SucceedsSave or PoiseSaveKind.TargetSucceeds => Math.Clamp(s.SuccessPercent, 0, 100) / 100.0,
        PoiseSaveKind.FailsSave or PoiseSaveKind.TargetFails => 1 - Math.Clamp(s.SuccessPercent, 0, 100) / 100.0,
        _ => 1
    };
    private static List<Step> Schedule(PoiseSettings p)
    {
        var steps = new List<Step>();
        for (var i = 0; i <= p.Attacks.Count; i++)
        {
            foreach (var save in p.Saves.Where(s => Math.Clamp(s.AfterAttack, 0, p.Attacks.Count) == i))
                if (p.Save > 0) steps.Add(new(0, 0, false, p.Save, SaveChance(save)));
            if (i < p.Attacks.Count)
                steps.Add(new(p.Attacks[i].EffectiveAttackGain(p.Attack) * Math.Clamp(p.Attacks[i].TriggerMultiplier, 1, 12), p.Attacks[i].EffectiveHitGain(p.Hit) * Math.Clamp(p.Attacks[i].TriggerMultiplier, 1, 12), true, 0, 0));
        }
        return steps;
    }
    private static List<Step> GroupSchedule(int n) => Enumerable.Repeat(new Step(0, 0, true, 0, 0), Math.Clamp(n, 0, 10)).ToList();
    private static double Exact(int start, List<Step> schedule, int crit = 20)
    {
        var states = new double[13]; states[0] = 1;
        double total = 0;
        for (var round = 0; round < 3; round++)
        {
            var next = new double[13];
            for (var k = 0; k <= 12; k++) next[Cap(k + start)] += states[k];
            states = next;
            foreach (var step in schedule)
            {
                next = new double[13];
                for (var k = 0; k <= 12; k++)
                {
                    var weight = states[k]; if (weight == 0) continue;
                    if (!step.Attack)
                    {
                        next[k] += weight * (1 - step.Chance);
                        next[Cap(k + step.Grant)] += weight * step.Chance;
                        continue;
                    }
                    var x = Cap(k + step.Pre); var faces = Faces(x, crit);
                    total += weight * faces / 20 * Damage(x);
                    if (step.Hit > 0)
                    {
                        next[x] += weight * 8 / 20;
                        next[Cap(x + step.Hit)] += weight * (12 - faces) / 20;
                        next[Cap(step.Hit)] += weight * faces / 20;
                    }
                    else
                    {
                        next[x] += weight * (20 - faces) / 20;
                        next[0] += weight * faces / 20;
                    }
                }
                states = next;
            }
        }
        return total;
    }
    private static double Trial(Random rng, int start, List<Step> schedule, int crit)
    {
        int stacks = 0; double damage = 0;
        for (var round = 0; round < 3; round++)
        {
            stacks = Cap(stacks + start);
            foreach (var step in schedule)
            {
                if (!step.Attack) { if (rng.NextDouble() < step.Chance) stacks = Cap(stacks + step.Grant); continue; }
                stacks = Cap(stacks + step.Pre);
                var roll = rng.Next(1, 21);
                if (stacks > 0 && roll > 20 - Faces(stacks, crit)) { damage += Damage(stacks); stacks = 0; }
                if (roll > 8) stacks = Cap(stacks + step.Hit);
            }
        }
        return damage;
    }
    public static Sample Simulate(PoiseSettings p, int seed = 20261209)
    {
        var rng = new Random(seed); var self = Schedule(p); var ally = GroupSchedule(p.AllyAttacks); var enemy = GroupSchedule(p.EnemyAttacks);
        double sd = 0, ad = 0, eh = 0;
        for (var i = 0; i < Trials; i++)
        {
            sd += Trial(rng, p.Start + p.All + p.Allies, self, p.CriticalMinimum);
            for (var j = 0; j < p.AllyCount; j++) ad += Trial(rng, p.All + p.Allies, ally, 20);
            for (var j = 0; j < p.EnemyCount; j++) eh += Trial(rng, p.All, enemy, 20);
        }
        return new(sd / (3 * Trials), ad / (3 * Trials), eh / Trials);
    }
    public static Estimate Evaluate(PoiseSettings p, double cr)
    {
        var self = Exact(p.Start + p.All + p.Allies, Schedule(p), p.CriticalMinimum) / 3;
        var ally = p.AllyCount * Exact(p.All + p.Allies, GroupSchedule(p.AllyAttacks)) / 3;
        var hp = p.EnemyCount * Exact(p.All, GroupSchedule(p.EnemyAttacks));
        double off, def;
        // Preserve the earlier DMG approximation in its stated range; elsewhere use the site's curves.
        if (p.Style == MonsterScalingStyle.DnD && cr >= 1 && cr <= 19)
        { off = (self + ally) / 6; def = -hp / 15; }
        else
        {
            var b = MonsterScalingCurves.At(cr, p.Style);
            off = Inverse(b.Dpr + self + ally, p.Style, x => x.Dpr) - cr;
            def = Inverse(Math.Max(0, b.Hp - hp), p.Style, x => x.Hp) - cr;
        }
        var delta = (off + def) / 2; var target = Math.Clamp(cr + delta, 0, 30);
        var rounded = MonsterScalingCurves.Ratings.OrderBy(x => Math.Abs(x - target)).ThenByDescending(x => x).First();
        return new(self, ally, hp, off, def, delta, target, rounded);
    }
    private static double Inverse(double value, MonsterScalingStyle style, Func<MonsterScalingCurves.Point, double> metric)
    {
        var points = MonsterScalingCurves.Ratings.Select(x => MonsterScalingCurves.At(x, style)).ToArray();
        if (value <= metric(points[0])) return 0;
        for (var i = 1; i < points.Length; i++)
        {
            var a = points[i - 1]; var b = points[i];
            if (value <= metric(b)) return a.Cr + (b.Cr - a.Cr) * (value - metric(a)) / (metric(b) - metric(a));
        }
        return 30;
    }
    public static string SaveLabel(PoiseSaveKind kind) => kind switch
    {
        PoiseSaveKind.MakesSave => "makes a saving throw", PoiseSaveKind.SucceedsSave => "succeeds on a saving throw", PoiseSaveKind.FailsSave => "fails a saving throw", PoiseSaveKind.ForcesSave => "forces a creature to make a saving throw", PoiseSaveKind.TargetSucceeds => "a creature succeeds on a saving throw it forces", _ => "a creature fails a saving throw it forces"
    };
    public sealed record EntryAlteration(string Name, string Section, StatBlockEntry Entry, string Text);
    public sealed record AlterationPreview(string Trait, IReadOnlyList<EntryAlteration> Entries, IReadOnlyList<string> Unmatched)
    {
        public bool HasChanges => !string.IsNullOrWhiteSpace(Trait) || Entries.Count > 0;
    }

    // The same preview is used when applying. Match named abilities by the catalogue's
    // section and qualified name (never by bullet text or the selected routine alone).
    public static AlterationPreview DescribeAlterations(StatBlockData data, PoiseSettings p)
    {
        var trait = new List<string>();
        var self = p.Start + p.All + p.Allies;
        var allied = p.All + p.Allies;
        var start = new List<string>();
        if (self > 0) start.Add($"gains {self} Poise");
        if (allied > 0 && p.AllyCount > 0)
            start.Add($"grants {allied} Poise to up to {p.AllyCount} other {(p.AllyCount == 1 ? "ally" : "allies")} of its choice within {p.Radius} feet");
        if (p.All > 0 && p.EnemyCount > 0)
            start.Add($"grants {p.All} Poise to up to {p.EnemyCount} {(p.EnemyCount == 1 ? "creature" : "creatures")} within {p.Radius} feet, in initiative order starting after the creature (wrapping to the start of the initiative order if necessary)");
        if (start.Count > 0)
        {
            var clauses = start.Count == 1 ? start[0] : string.Join("; ", start.Take(start.Count - 1)) + "; and " + start[^1];
            trait.Add($"At the start of its turn, the creature {clauses}.");
        }

        var targets = new List<(string Name, string Section, StatBlockEntry Entry)>();
        void Visit(StatBlockEntry entry, string section, string prefix)
        {
            if (string.IsNullOrWhiteSpace(entry.Name)) return;
            var name = prefix + entry.Name.Trim();
            targets.Add((name, section, entry));
            foreach (var child in entry.Options.Concat(entry.Subentries)) Visit(child, section, name + " / ");
        }
        void Add(IEnumerable<StatBlockEntry> entries, string section)
        {
            foreach (var entry in entries) Visit(entry, section, "");
        }
        Add(data.Actions, "Action"); Add(data.BonusActions, "Bonus action"); Add(data.Reactions, "Reaction");
        Add(data.LegendaryActions.Entries, "Legendary action"); Add(data.LegendaryReactions.Entries, "Legendary reaction");
        Add(data.MythicActions.Entries, "Mythic action"); Add(data.LairActions.Entries, "Lair action"); Add(data.Traits, "Trait");

        var changes = new Dictionary<StatBlockEntry, EntryAlteration>();
        var unmatched = new List<string>();
        void Attach(string name, string section, string text)
        {
            if (string.IsNullOrWhiteSpace(name)) { trait.Add(text); return; }
            var candidates = targets.Where(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(section) || e.Section.Equals(section, StringComparison.OrdinalIgnoreCase))).ToList();
            if (candidates.Count != 1)
            {
                unmatched.Add(name + (string.IsNullOrWhiteSpace(section) ? "" : $" ({section})"));
                return;
            }
            var target = candidates[0];
            if (changes.TryGetValue(target.Entry, out var previous))
                changes[target.Entry] = previous with { Text = previous.Text + " " + text };
            else changes.Add(target.Entry, new(target.Name, target.Section, target.Entry, text));
        }

        // Include every configured attack, even when the optimiser does not select it.
        var source = p.AttackSelections.Count > 0 ? p.AttackSelections : p.Attacks;
        foreach (var group in source.GroupBy(a => (Name: a.Name.Trim(), Section: a.Section.Trim())))
        {
            var active = group.Where(a => a.EffectiveAttackGain(p.Attack) > 0 || a.EffectiveHitGain(p.Hit) > 0).ToList();
            if (active.Count == 0) continue;
            // Each named effect must have one consistent configuration. The current editor
            // already guarantees this; reject ambiguous older occurrence-specific settings.
            var configurations = group.Select(a => (Attack: a.EffectiveAttackGain(p.Attack), Hit: a.EffectiveHitGain(p.Hit), a.PerProjectile)).Distinct().ToList();
            if (configurations.Count != 1)
            {
                unmatched.Add((group.Key.Name.Length == 0 ? "Unnamed attack" : group.Key.Name) + " (inconsistent trigger amounts)");
                continue;
            }
            var gain = configurations[0];
            if (gain.Attack > 0)
                Attach(group.Key.Name, group.Key.Section, gain.PerProjectile
                    ? $"Before each attack roll, the creature gains {gain.Attack} Poise for each projectile represented by that roll."
                    : $"Before making each attack roll, the creature gains {gain.Attack} Poise.");
            if (gain.Hit > 0)
                Attach(group.Key.Name, group.Key.Section, gain.PerProjectile
                    ? $"After resolving a hit, the creature gains {gain.Hit} Poise for each projectile that hit, usable from its next attack roll."
                    : $"After resolving a hit, the creature gains {gain.Hit} Poise, usable from its next attack roll.");
        }

        if (p.Save > 0)
        {
            foreach (var group in p.Saves.GroupBy(s => (s.Kind, Name: s.Name.Trim(), Section: s.Section.Trim())))
            {
                var trigger = group.Key.Kind switch
                {
                    PoiseSaveKind.ForcesSave => "When the creature forces a saving throw",
                    PoiseSaveKind.TargetSucceeds => "After a target succeeds on a saving throw forced by the creature",
                    PoiseSaveKind.TargetFails => "After a target fails a saving throw forced by the creature",
                    PoiseSaveKind.MakesSave => "After the creature makes a saving throw",
                    PoiseSaveKind.SucceedsSave => "After the creature succeeds on a saving throw",
                    _ => "After the creature fails a saving throw"
                };
                var limit = group.Count() == 1 ? "once per round" : $"up to {group.Count()} times per round";
                Attach(group.Key.Name, group.Key.Section, $"{trigger}, the creature gains {p.Save} Poise, {limit}.");
            }
        }
        return new(string.Join(" ", trait), changes.Values.ToList(), unmatched.Distinct().ToList());
    }

    private static void ApplyEntryAlterations(StatBlockData original, StatBlockData clone, AlterationPreview preview)
    {
        var changes = preview.Entries.ToDictionary(e => e.Entry, e => e.Text);
        // Copy the complete entry containers before editing them. Bullets are preserved as
        // subordinate content, and are never separate alteration targets.
        StatBlockEntry Copy(StatBlockEntry entry) => new()
        {
            Name = entry.Name, NameFormat = entry.NameFormat, Cost = entry.Cost,
            Description = entry.Description,
            AdditionalText = changes.TryGetValue(entry, out var text)
                ? (string.IsNullOrWhiteSpace(entry.AdditionalText) ? text : entry.AdditionalText.TrimEnd() + " " + text)
                : entry.AdditionalText,
            InlineFormatting = new Dictionary<string, string>(entry.InlineFormatting, StringComparer.OrdinalIgnoreCase),
            Spellcasting = entry.Spellcasting,
            Options = entry.Options.Select(Copy).ToList(),
            Subentries = entry.Subentries.Select(Copy).ToList(),
            Bullets = entry.Bullets.Select(Copy).ToList()
        };
        List<StatBlockEntry> CopyList(IEnumerable<StatBlockEntry> entries) => entries.Select(Copy).ToList();
        StatBlockLegendaryActions CopySection(StatBlockLegendaryActions section) => new()
        {
            Header = section.Header, Intro = section.Intro, Uses = section.Uses, UsesText = section.UsesText,
            ActionsPerRound = section.ActionsPerRound, Entries = CopyList(section.Entries)
        };
        clone.Traits = CopyList(original.Traits);
        clone.Actions = CopyList(original.Actions);
        clone.BonusActions = CopyList(original.BonusActions);
        clone.Reactions = CopyList(original.Reactions);
        clone.LegendaryActions = CopySection(original.LegendaryActions);
        clone.LegendaryReactions = CopySection(original.LegendaryReactions);
        clone.MythicActions = CopySection(original.MythicActions);
        clone.LairActions = CopySection(original.LairActions);
        if (!string.IsNullOrWhiteSpace(preview.Trait))
            clone.Traits.Add(new StatBlockEntry { Name = "Poise Generation", NameFormat = "bold_italic", Description = preview.Trait });
    }
    public static Application Apply(StatBlockData original, PoiseSettings settings)
    {
        var p = settings.Copy();
        if (!MonsterStatBlockAlteration.TryReadCr(original.ChallengeRating, out var cr)) throw new ArgumentException("Unsupported original CR.");
        var preview = DescribeAlterations(original, p);
        if (preview.Unmatched.Count > 0) throw new ArgumentException("Unable to match Poise triggers to abilities: " + string.Join(", ", preview.Unmatched));
        if (!preview.HasChanges) throw new ArgumentException("Select at least one active Poise trigger.");
        var result = Evaluate(p, cr); var clone = original.CopyForAlteration();
        ApplyEntryAlterations(original, clone, preview);
        var plus = Regex.IsMatch(original.ChallengeRating, @"^\s*(?:CR\s*)?[\d./]+\+");
        var oldXp = Regex.Match(original.ChallengeRating, @"([\d,]+)\s*XP", RegexOptions.IgnoreCase);
        var factor = plus ? 1.5 : 1.0;
        if (oldXp.Success && int.TryParse(oldXp.Groups[1].Value.Replace(",", ""), out var xp) && Math.Abs(xp / (double)MonsterScalingCurves.Experience(cr) - 1.5) < .05) factor = 1.5;
        if (result.RoundedCr != cr)
            clone.ChallengeRating = $"{MonsterScalingCurves.Label(result.RoundedCr)}{(plus ? "+" : "")} ({Math.Round(MonsterScalingCurves.Experience(result.RoundedCr) * factor, MidpointRounding.AwayFromZero).ToString("N0", CultureInfo.InvariantCulture)} XP)";
        return new(clone, p, result);
    }
}
