using Website_of_Everything.Models;

namespace Website_of_Everything.Services;

/// <summary>Compose independent, temporary modifiers from the unmodified stat block.
/// Scaling always precedes status application; no previous altered text is reused.</summary>
public static class MonsterAlterationComposer
{
    public static StatBlockData Base(StatBlockData original, MonsterStatBlockAlteration.Result? scaling) => scaling?.Data ?? original;

    // Simple CR scaling deliberately removes stale numerical metadata. If it has
    // retained the action routine, the original structural catalogue is still valid
    // for Poise planning (which does not read attack bonuses or save DCs).
    public static StatBlockData RoutineSource(StatBlockData original, MonsterStatBlockAlteration.Result? scaling) =>
        scaling is { RoutineChanged: true } ? scaling.RoutineProjection ?? scaling.Data : original;

    public static MonsterPoise.Application? ReapplyPoise(StatBlockData original,
        MonsterStatBlockAlteration.Result? scaling, PoiseSettings? previous)
    {
        if (previous is null) return null;
        var settings = previous.Copy();
        ReplanAttacks(RoutineSource(original, scaling), settings);
        foreach (var save in settings.Saves)
            save.AfterAttack = Math.Clamp(save.AfterAttack, 0, settings.Attacks.Count);
        return MonsterPoise.Apply(Base(original, scaling), settings);
    }

    /// <summary>Use the same routine selection for the editor and for rebasing an
    /// already configured modifier. Selections remain intact, including unused attacks.</summary>
    public static MonsterPoiseCatalog.AttackPlan ReplanAttacks(StatBlockData routineData, PoiseSettings settings)
    {
        var catalog = MonsterPoiseCatalog.Find(routineData);
        var selected = settings.AttackSelections.Count > 0 ? settings.AttackSelections : settings.Attacks;
        var selections = new Dictionary<string, PoiseAttackSlot>(StringComparer.OrdinalIgnoreCase);
        var patterns = new Dictionary<string, IReadOnlyList<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var effect in catalog.Where(e => e.Attack))
        {
            var saved = selected.FirstOrDefault(a => a.Name.Equals(effect.Name, StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(a.Section) || a.Section.Equals(effect.Section, StringComparison.OrdinalIgnoreCase)));
            var slot = saved?.Copy() ?? new PoiseAttackSlot { Name = effect.Name, Section = effect.Section, AttackGain = 0, HitGain = 0 };
            slot.Name = effect.Name;
            slot.Section = effect.Section;
            slot.AttackGain = slot.EffectiveAttackGain(settings.Attack);
            slot.HitGain = slot.EffectiveHitGain(settings.Hit);
            slot.OnAttack = slot.AttackGain > 0;
            slot.OnHit = slot.HitGain > 0;
            slot.TriggerMultiplier = 1;
            if (effect.RollPatterns.Count > 0)
            {
                if (slot.RollPatternIndex < 0 || slot.RollPatternIndex >= effect.RollPatterns.Count)
                    slot.RollPatternIndex = Math.Max(0, effect.RollPatterns.ToList().FindIndex(p => p.SequenceEqual(effect.DefaultRollPattern)));
                patterns[effect.Name] = effect.RollPatterns[slot.RollPatternIndex];
            }
            else
            {
                // Never silently discard an active custom consolidated-roll configuration.
                if (saved is not null && saved.RollPatternIndex >= 0 && (slot.OnAttack || slot.OnHit))
                    throw new InvalidOperationException("A configured projectile attack is missing from the revised routine catalogue: " + effect.Name);
                slot.RollPatternIndex = -1;
                slot.PerProjectile = false;
                patterns[effect.Name] = new[] { 1 };
            }
            selections[effect.Name] = slot;
        }
        foreach (var old in selected.Where(a => a.EffectiveAttackGain(settings.Attack) > 0 || a.EffectiveHitGain(settings.Hit) > 0))
            if (!string.IsNullOrWhiteSpace(old.Name) && (!selections.TryGetValue(old.Name, out var matching) ||
                (!string.IsNullOrWhiteSpace(old.Section) && !old.Section.Equals(matching.Section, StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("A configured Poise attack is missing from the revised catalogue: " + old.Name);

        bool Available(MonsterMechanicalEffect e) => e.Availability switch
        {
            "mythic" => settings.MythicActive,
            "recharge" => settings.RechargeAvailable,
            null or "" => true,
            _ => false
        };
        double Gain(MonsterPoiseCatalog.Effect e)
        {
            var a = selections[e.Name];
            var pattern = patterns[e.Name];
            return (a.EffectiveAttackGain(0) + .6 * a.EffectiveHitGain(0)) * (a.PerProjectile ? pattern.Sum() : pattern.Count);
        }
        var plan = MonsterPoiseCatalog.PlanAttacks(routineData, catalog, Gain, Available, e => patterns[e.Name].Count);
        settings.AttackSelections = selections.Values.ToList();
        settings.Attacks = plan.Attacks.SelectMany(e => patterns[e.Name].Select(projectiles =>
        {
            var slot = selections[e.Name].Copy();
            slot.TriggerMultiplier = slot.PerProjectile ? projectiles : 1;
            return slot;
        })).Take(10).ToList();
        settings.Attack = 0;
        settings.Hit = 0;
        return plan;
    }
}
