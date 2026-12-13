using Website_of_Everything.Models;

namespace Website_of_Everything.Services;

/// <summary>Shared metadata reader and ordered, constrained action routine optimiser.
/// Text parsing belongs in migration/legacy fallback, not in the normal optimiser.</summary>
public static class MonsterMechanicsEngine
{
    public sealed record RoutinePlan(IReadOnlyList<MonsterMechanicalEffect> Uses, double Score);

    public static MonsterMechanics? Read(StatBlockData data)
    {
        var m = data.Mechanics;
        if (m is null || m.Version != 1 || m.Effects is null || m.Routines is null ||
            m.Effects.Any(e => e is null || string.IsNullOrWhiteSpace(e.Id) || string.IsNullOrWhiteSpace(e.Name)) ||
            m.Effects.Select(e => e.Id).Distinct(StringComparer.Ordinal).Count() != m.Effects.Count)
            return null;
        return m;
    }

    // Generated metadata is tied to the Multiattack wording that was migrated.
    // A hand-authored routine uses its structured metadata as the source of truth.
    public static bool CanPlan(StatBlockData data, MonsterMechanics metadata)
    {
        if (metadata.RoutineStatus is not ("generated" or "reviewed_baseline" or "manual") || metadata.Routines.Count == 0)
            return false;
        var current = data.Actions.FirstOrDefault(e => MonsterPoiseCatalog.IsMulti(e.Name));
        return metadata.RoutineStatus == "manual" || string.Equals(current?.Description, metadata.MultiattackSource, StringComparison.Ordinal);
    }

    /// <summary>Choose the highest-scoring complete legal routine. All uses consume
    /// their slot even when they are not attack rolls. Caps apply to an effect across
    /// the whole routine, including mandatory slots. Scores are supplied by the caller; an optional ordered state transition
    /// and terminal score support effects that reset or accumulate between uses.</summary>
    public static RoutinePlan? Select(StatBlockData data, Func<MonsterMechanicalEffect, double> score, Func<MonsterMechanicalEffect, bool>? available = null, Func<MonsterMechanicalEffect, int>? rollCount = null, Func<MonsterMechanicalEffect, bool>? activatesOnce = null, double onceBonus = 0, Func<MonsterMechanicalEffect,int>? parityCount = null, int onceParity = 0, int initialParity = 0, double oddBonus = 0, Func<MonsterMechanicalEffect,bool>? activatesSecondary = null, double secondaryBonus = 0, Func<MonsterMechanicalEffect,int,(int State,double Score)>? orderedStep = null, Func<int,double>? orderedFinish = null, Func<MonsterMechanicalEffect,int>? tiePreference = null)
    {
        available ??= e => string.IsNullOrEmpty(e.Availability);
        rollCount ??= e => e.AttackRoll ? 1 : 0;
        var metadata = Read(data);
        if (metadata is null || !CanPlan(data, metadata)) return null;
        var byId = metadata.Effects.ToDictionary(e => e.Id, StringComparer.Ordinal);
        RoutinePlan? best = null;
        foreach (var routine in metadata.Routines)
        {
            if (routine?.Slots is null || routine.Slots.Any(s => s is null || s.Count < 1 || s.Count > 20 || s.Choices is null || s.Choices.Count == 0) ||
                routine.Slots.Sum(s => (long)s.Count) > 20) return null;
            var expanded = new List<MonsterRoutineSlot>();
            var caps = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var slot in routine.Slots)
            {
                foreach (var choice in slot.Choices)
                {
                    if (choice is null || string.IsNullOrWhiteSpace(choice.EffectId) || !byId.TryGetValue(choice.EffectId, out var effect) ||
                        choice.MaxUses is < 0 || effect.MaxUsesPerTurn is < 0) return null;
                    int cap = Math.Min(choice.MaxUses ?? 20, effect.MaxUsesPerTurn ?? 20);
                    if (cap < 20) caps[effect.Id] = Math.Min(caps.GetValueOrDefault(effect.Id, 20), cap);
                }
                for (int i = 0; i < slot.Count; i++) expanded.Add(slot);
            }
            var keys = caps.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
            var used = new Dictionary<string, int>(StringComparer.Ordinal);
            var memo = new Dictionary<string, RoutinePlan?>();
            // Memoise only constrained effects; unconstrained choices do not affect later slots.
            RoutinePlan? Solve(int position, bool activated = false, int parity = 0, bool secondaryActivated = false, int orderedState = 0)
            {
                if (position == expanded.Count) return new(Array.Empty<MonsterMechanicalEffect>(), (parity==1 ? oddBonus : 0) + (orderedFinish?.Invoke(orderedState) ?? 0));
                var key = position + ":" + orderedState + ":" + parity + ":" + (secondaryActivated ? "1:" : "0:") + (activated ? "1:" : "0:") + string.Join(",", keys.Select(k => used.GetValueOrDefault(k)));
                if (memo.TryGetValue(key, out var cached)) return cached;
                RoutinePlan? result = null;
                foreach (var id in expanded[position].Choices.Select(c => c.EffectId).Distinct(StringComparer.Ordinal))
                {
                    if (!available(byId[id])) continue;
                    bool limited = caps.TryGetValue(id, out var cap);
                    int n = used.GetValueOrDefault(id);
                    if (limited && n >= cap) continue;
                    if (limited) used[id] = n + 1;
                    bool first = !activated && onceBonus > 0 && activatesOnce?.Invoke(byId[id]) == true;
                    var nextParity = (parity + (parityCount?.Invoke(byId[id]) ?? 0) + (first ? onceParity : 0)) & 1;
                    bool secondaryFirst = !secondaryActivated && secondaryBonus > 0 && activatesSecondary?.Invoke(byId[id]) == true;
                    var step = orderedStep?.Invoke(byId[id],orderedState) ?? (State:orderedState,Score:0d);
                    var rest = Solve(position + 1, activated || first, nextParity, secondaryActivated || secondaryFirst, step.State);
                    if (limited) used[id] = n;
                    if (rest is null) continue;
                    var e = byId[id];
                    var candidate = new RoutinePlan(new[] { e }.Concat(rest.Uses).ToArray(), score(e) + step.Score + rest.Score + (first ? onceBonus : 0) + (secondaryFirst ? secondaryBonus : 0));
                    if (Better(candidate, result, rollCount, tiePreference)) result = candidate;
                }
                memo[key] = result;
                return result;
            }
            var selected = Solve(0, false, initialParity & 1);
            // A branch can be unavailable in the selected phase/recharge scenario.
            if (selected is null) continue;
            if (Better(selected, best, rollCount, tiePreference)) best = selected;
        }
        return best;
    }

    private static bool Better(RoutinePlan? a, RoutinePlan? b, Func<MonsterMechanicalEffect, int> rollCount, Func<MonsterMechanicalEffect,int>? tiePreference)
    {
        if(a is null) return false;
        if(b is null || a.Score > b.Score + 1e-9) return true;
        if(Math.Abs(a.Score-b.Score)>1e-9) return false;
        if(tiePreference is not null)
        {
            var preference=a.Uses.Sum(tiePreference).CompareTo(b.Uses.Sum(tiePreference));
            if(preference!=0) return preference>0;
        }
        return a.Uses.Sum(rollCount)>b.Uses.Sum(rollCount);
    }
}
