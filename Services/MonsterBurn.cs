using System.Globalization;
using System.Text.RegularExpressions;
using Website_of_Everything.Models;

namespace Website_of_Everything.Services;

public sealed class BurnVariantSettings
{
    public int TraitCount { get; set; }
    public bool EveryDamage { get; set; }
    public Dictionary<string,int> Attacks { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string,int> Saves { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string,string> Triggers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string FirstBurst { get; set; } = "None";
    public string FirstBurstType { get; set; } = "Burst";
    public Dictionary<string,string> BurstTypes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public BurstSaveSettings BurstSave { get; set; } = new();
    public bool HasChanges => TraitCount > 0 || Attacks.Values.Any(n=>n>0) || Saves.Values.Any(n=>n>0) || Triggers.Values.Any(x=>x!="Default" && x!="None") || FirstBurst!="None" || BurstSave.Enabled;
    public BurnVariantSettings Copy() => new() { TraitCount = TraitCount, EveryDamage = EveryDamage,
        Attacks = new(Attacks, StringComparer.OrdinalIgnoreCase), Saves = new(Saves, StringComparer.OrdinalIgnoreCase), Triggers=new(Triggers,StringComparer.OrdinalIgnoreCase), BurstTypes=new(BurstTypes,StringComparer.OrdinalIgnoreCase), FirstBurst=FirstBurst, FirstBurstType=FirstBurstType, BurstSave=BurstSave.Copy() };
}
public sealed class BurstSaveSettings
{
    public bool Enabled { get; set; }
    public bool BonusAction { get; set; }
    public bool AllTargets { get; set; }
    public int Radius { get; set; } = 30;
    public string AreaShape { get; set; } = "Radius";
    public int LineWidth { get; set; } = 5;
    public string Ability { get; set; } = "Constitution";
    public int Dc { get; set; } = 15;
    public int TargetSaveBonus { get; set; } = 2;
    public int TargetCount { get; set; } = 2;
    public int ExternalTremor { get; set; } = 0;
    public int UsesInThreeRounds { get; set; } = 1;
    public string BurstType { get; set; } = "Burst";
    public BurstSaveSettings Copy() => (BurstSaveSettings)MemberwiseClone();
    public double FailChance => Math.Clamp((Dc - (double)TargetSaveBonus - 1)/20,0,1);
    public double GrossDpr => Enabled ? Math.Clamp(UsesInThreeRounds,0,3)/3.0 * (AllTargets ? Math.Clamp(TargetCount,1,10):1) * Math.Max(0,ExternalTremor) * 2.5 * FailChance : 0;
}
public sealed class BurnSettings
{
    public MonsterScalingStyle Style { get; set; } = MonsterScalingStyle.DnD;
    public bool MythicActive { get; set; }
    public bool RechargeAvailable { get; set; }
    public Dictionary<string,BurnVariantSettings> Variants { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    // Only additional events outside the main action routine are manually modelled.
    public Dictionary<string,int> ExtraUses { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string,bool> SaveDamage { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public BurnVariantSettings For(string name)
    {
        if (!Variants.TryGetValue(name, out var value)) Variants[name] = value = new();
        return value;
    }
    public BurnSettings Copy() => new() { Style = Style, MythicActive = MythicActive, RechargeAvailable = RechargeAvailable,
        Variants = Variants.ToDictionary(x => x.Key, x => x.Value.Copy(), StringComparer.OrdinalIgnoreCase),
        ExtraUses = new(ExtraUses, StringComparer.OrdinalIgnoreCase), SaveDamage = new(SaveDamage, StringComparer.OrdinalIgnoreCase) };
    public bool HasChanges => Variants.Values.Any(v => v.HasChanges);
    public bool HasFamily(string family) => Variants.Any(x=>MonsterBurn.Family(x.Key)==family && x.Value.HasChanges);
    public BurnSettings Without(string family) { var copy=Copy(); foreach(var key in copy.Variants.Keys.Where(k=>MonsterBurn.Family(k)==family).ToList()) copy.Variants.Remove(key); return copy; }
}

public static class MonsterBurn
{
    public sealed record Variant(string Name, string DamageType);
    public static readonly Variant[] Variants = { new("Burn","Fire"), new("Immolation","Radiant"), new("Dissolution","Acid"), new("Frostbite","Cold"), new("Crush","Bludgeoning"), new("Aether","Force"), new("Volt","Lightning"), new("Rot","Necrotic"), new("Venom","Poison"), new("Horror","Psychic"), new("Resonance","Thunder"), new("Rupture","Rupture damage"), new("Tremor","Thunder"), new("Bleed","Bleed damage") };
    public static readonly string[] Families = { "Burn", "Rupture", "Tremor", "Bleed" };
    public static readonly string[] DamageTypes = { "Acid", "Bludgeoning", "Cold", "Fire", "Force", "Lightning", "Necrotic", "Piercing", "Poison", "Psychic", "Radiant", "Slashing", "Thunder" };
    public static string Family(string name) => name is "Rupture" or "Tremor" or "Bleed" ? name : "Burn";
    public static int ReadPb(StatBlockData data,double cr) {
        var p=data.ProficiencyBonus;
        if(p.ValueKind==System.Text.Json.JsonValueKind.Number && p.TryGetInt32(out var n)) return n;
        if(p.ValueKind==System.Text.Json.JsonValueKind.String && int.TryParse(p.GetString(),out n)) return n;
        return MonsterScalingCurves.Proficiency(cr);
    }
    public static double RuptureDie(int pb) => pb switch { <=2=>2.5,3=>3.5,4=>4.5,5=>5.5,6=>6.5,_=>7 };
    public static string RuptureDice(int pb) => pb switch { <=2=>"d4",3=>"d6",4=>"d8",5=>"d10",6=>"d12",_=>"2d6" };
    public static double RuptureDamage(double count,int pb) => Math.Ceiling(Math.Max(0,count)/2)*RuptureDie(pb);
    private static double Weight(string name,int pb) => name switch { "Rupture"=>0, "Tremor"=>2.5, "Bleed"=>0, _=>DamagePerCount };
    // Flat Bleed budget; CR 0–4 = 1d6, CR 5–9 = 2d6, etc.
    public static int BleedDice(double cr) => 1 + (int)Math.Floor(Math.Max(0,cr)/5);
    public static double BleedDamage(double count,double cr) => count > 0 ? 3.5 * BleedDice(cr) : 0;
    public const double DamagePerCount = 2 * 2.5;
    public sealed record VariantImpact(string Name, string DamageType, double TraitAttackCount, double AttackCount, double SaveCount, int Pb=2, double BurstDpr=0, double BaseCr=0, double RuptureDpr=0)
    { public double Total => TraitAttackCount + AttackCount + SaveCount; public double Dpr => (Name=="Rupture" ? RuptureDpr : Name=="Bleed" ? BleedDamage(Total,BaseCr) : Total*Weight(Name,Pb)) + BurstDpr; }
    public sealed record Estimate(IReadOnlyList<VariantImpact> Variants, IReadOnlyDictionary<string,int> Uses, int MaxAttacks, string? Notice, double DeltaCr, double TargetCr, double RoundedCr)
    { public double Dpr => Variants.Sum(v => v.Dpr); public double TotalCount => Variants.Sum(v => v.Total); }
    public sealed record Application(StatBlockData Data, BurnSettings Settings, Estimate Estimate);
    public static string Key(MonsterPoiseCatalog.Effect e) => e.Section + "|" + e.Name;
    public static bool DefaultSaveDamage(MonsterPoiseCatalog.Effect e) => e.Save && !e.Attack && Regex.IsMatch(e.Text, @"\b(?:\d+\s*\([^)]*\)|\d+d\d+(?:\s*[+-]\s*\d+)?|\d+)\s+(?:(?:\w+\s+){0,3})damage\b", RegexOptions.IgnoreCase);
    public static bool DamagingSave(BurnSettings p, MonsterPoiseCatalog.Effect e) => p.SaveDamage.GetValueOrDefault(Key(e), DefaultSaveDamage(e));
    public static int Rolls(MonsterPoiseCatalog.Effect e) => !e.Attack ? 0 : e.DefaultRollPattern.Count > 0 ? e.DefaultRollPattern.Count : 1;
    private static int Get(Dictionary<string,int> values, string key) => Math.Max(0, values.GetValueOrDefault(key));
    private static bool Available(BurnSettings p, MonsterMechanicalEffect e) => e.Availability switch { "mythic" => p.MythicActive, "recharge" => p.RechargeAvailable, null or "" => true, _ => false };
    private static double EffectCount(BurnVariantSettings v, MonsterPoiseCatalog.Effect e, BurnSettings p)
    {
        var key = Key(e);
        var rolls = Rolls(e);
        var trait = v.EveryDamage ? Math.Max(0,v.TraitCount) : 0;
        return (e.Attack ? ((double)Get(v.Attacks,key)+trait)*rolls : 0) +
            (e.Save ? (double)Get(v.Saves,key) + (DamagingSave(p,e) ? trait : 0) : 0);
    }
    public static Estimate Evaluate(StatBlockData planning, BurnSettings p, double cr, int? proficiency=null)
    {
        var pb=proficiency ?? ReadPb(planning,cr);
        var effects = MonsterPoiseCatalog.Find(planning);
        var byKey = effects.ToDictionary(Key, StringComparer.OrdinalIgnoreCase);
        var metadata = MonsterMechanicsEngine.Read(planning);
        bool CanUse(MonsterPoiseCatalog.Effect e)
        {
            var m = metadata?.Effects.FirstOrDefault(x => x.Name == e.Name && x.Section == e.Section);
            if (m is not null && !Available(p,m)) return false;
            return p.RechargeAvailable || !Regex.IsMatch(e.Name + " " + e.Text,@"\brecharge\b",RegexOptions.IgnoreCase);
        }
        MonsterPoiseCatalog.Effect? Find(MonsterMechanicalEffect e) => byKey.GetValueOrDefault(e.Section + "|" + e.Name);
        bool CanUseMetadata(MonsterMechanicalEffect e) => Available(p,e) && (Find(e) is not { } f || CanUse(f));
        bool Damage(MonsterPoiseCatalog.Effect e) => e.Attack || DamagingSave(p,e);
        var active = Variants.Where(v => p.Variants.ContainsKey(v.Name)).ToArray();
        double EffectScore(MonsterPoiseCatalog.Effect e) => active.Sum(v => EffectCount(p.Variants[v.Name],e,p)*Weight(v.Name,pb));
        p.Variants.TryGetValue("Rupture",out var rupture);
        // Rupture is credited per consumed group, not per round's total. A hit
        // clears the previous group before applying its own new counts. Only an
        // explicitly non-triggering hit can extend the outstanding hit group.
        // State bit 0 = odd outstanding count; bit 1 = first-damage trait used.
        // Each count contributes half a die; closing an odd group adds half a die.
        // This is exact and keeps the routine optimiser's state small.
        (int State,double Score) RuptureStep(MonsterPoiseCatalog.Effect e,int state)
        {
            if(rupture is null) return (state,0);
            var key=Key(e);
            var parity=state&1;
            var used=(state&2)!=0;
            var die=RuptureDie(pb);
            double score=0;
            int Trait(bool damage)
            {
                if(!damage) return 0;
                var amount=rupture.EveryDamage || !used ? Math.Max(0,rupture.TraitCount) : 0;
                used=true;
                return amount;
            }
            void Close()
            {
                if(parity!=0) score+=die/2;
                parity=0;
            }
            void Add(int count)
            {
                score+=count*die/2;
                parity=(parity+count)&1;
            }
            var rolls=Rolls(e);
            var triggers=rupture.Triggers.GetValueOrDefault(key,"Default")!="No";
            for(int i=0;i<rolls;i++)
            {
                if(triggers) Close();
                Add(Get(rupture.Attacks,key)+Trait(true));
            }
            if(e.Save)
            {
                var count=Get(rupture.Saves,key)+Trait(DamagingSave(p,e));
                if(rolls>0) Add(count); // failed-save rider belongs to the last hit
                else score+=RuptureDamage(count,pb); // separate save-only infliction budget
            }
            return ((used?2:0)|parity,score);
        }
        double RuptureFinish(int state) => rupture is not null && (state&1)!=0 ? RuptureDie(pb)/2 : 0;
        double RuptureScore(IEnumerable<MonsterPoiseCatalog.Effect> plan,int state=0)
        {
            double score=0;
            foreach(var e in plan)
            {
                var step=RuptureStep(e,state);
                state=step.State;
                score+=step.Score;
            }
            // Retain the existing eventual-trigger assumption for remaining stacks.
            return score+RuptureFinish(state);
        }
        var extra = effects.Where(e => !e.Primary && CanUse(e)).SelectMany(e => Enumerable.Repeat(e,Math.Clamp(p.ExtraUses.GetValueOrDefault(Key(e)),0,10))).ToList();
        double once = active.Sum(v => p.Variants[v.Name].EveryDamage ? 0d : Math.Max(0,p.Variants[v.Name].TraitCount)*Weight(v.Name,pb));
        bool extraDamage = extra.Any(Damage);
        p.Variants.TryGetValue("Bleed",out var bleed);
        bool InflictsBleed(MonsterPoiseCatalog.Effect e) => bleed is not null &&
            (EffectCount(bleed,e,p)>0 || (!bleed.EveryDamage && bleed.TraitCount>0 && Damage(e)));
        bool extraBleed = extra.Any(InflictsBleed);
        double bleedBonus = bleed is null || extraBleed ? 0 : BleedDamage(1,cr);
        double Score(IEnumerable<MonsterPoiseCatalog.Effect> plan) {
            var list=plan.ToList(); var activates=extraDamage||list.Any(Damage);
            return list.Sum(EffectScore)+(activates?once:0)+RuptureScore(list.Concat(extra))+(list.Any(InflictsBleed)?bleedBonus:0);
        }
        int NonTriggeringRolls(MonsterPoiseCatalog.Effect e) => rupture?.Triggers.GetValueOrDefault(Key(e),"Default")=="No" ? Rolls(e) : 0;
        bool BetterPlan(IEnumerable<MonsterPoiseCatalog.Effect> candidate,IEnumerable<MonsterPoiseCatalog.Effect> current)
        {
            var difference=Score(candidate)-Score(current);
            return difference>1e-9 || (Math.Abs(difference)<=1e-9 && candidate.Sum(NonTriggeringRolls)<current.Sum(NonTriggeringRolls));
        }
        var maxPlan = MonsterMechanicsEngine.Select(planning, e => Find(e) is { } f ? Rolls(f) : 0, CanUseMetadata, e => Find(e) is { } f ? Rolls(f) : 0);
        var specificPlan = MonsterMechanicsEngine.Select(planning, e => Find(e) is { } f ? EffectScore(f) : 0, CanUseMetadata,
            e => Find(e) is { } f ? Rolls(f) : 0, e => Find(e) is { } f && Damage(f), extraDamage ? 0 : once,
            activatesSecondary:e=>Find(e) is { } f && InflictsBleed(f), secondaryBonus:bleedBonus,
            orderedStep: rupture is null ? null : (e,state)=>Find(e) is { } f ? RuptureStep(f,state) : (state,0d),
            orderedFinish: rupture is null ? null : state=>RuptureScore(extra,state),
            tiePreference: rupture is null ? null : e=>Find(e) is { } f ? -NonTriggeringRolls(f) : 0);
        string? notice = null;
        List<MonsterPoiseCatalog.Effect> chosen;
        int maxAttacks;
        if (maxPlan is not null && specificPlan is not null)
        {
            maxAttacks = maxPlan.Uses.Sum(e => Find(e) is { } f ? Rolls(f) : 0);
            chosen = specificPlan.Uses.Select(Find).OfType<MonsterPoiseCatalog.Effect>().ToList();
        }
        else
        {
            var eligible = effects.Where(CanUse).ToList();
            var max = MonsterPoiseCatalog.PlanAttacks(planning,eligible,e => Rolls(e),CanUseMetadata,Rolls);
            double LegacyScore(MonsterPoiseCatalog.Effect e) => EffectScore(e)+RuptureScore(new[]{e},2);
            var specific = MonsterPoiseCatalog.PlanAttacks(planning,eligible,LegacyScore,CanUseMetadata,Rolls);
            maxAttacks = max.Attacks.Sum(Rolls);
            chosen = specific.Attacks.ToList();
            if(bleedBonus>0)
            {
                var alternative = MonsterPoiseCatalog.PlanAttacks(planning,eligible,e=>LegacyScore(e)+(InflictsBleed(e)?bleedBonus:0),CanUseMetadata,Rolls);
                if(BetterPlan(alternative.Attacks,chosen)) chosen=alternative.Attacks.ToList();
            }
            if(rupture is not null)
            {
                // The legacy parser accepts only additive scores. Compare legal
                // candidates with the true ordered score rather than pooling them.
                var byCounts=MonsterPoiseCatalog.PlanAttacks(planning,eligible,e=>EffectScore(e)+EffectCount(rupture,e,p)*RuptureDie(pb)/2,CanUseMetadata,Rolls);
                if(BetterPlan(byCounts.Attacks,chosen)) chosen=byCounts.Attacks.ToList();
                if(BetterPlan(max.Attacks,chosen)) chosen=max.Attacks.ToList();
            }
            notice = "Legacy routine estimate; conditional action combinations may require review.";
        }
        // Standalone actions remain alternatives to Multiattack, never additional uses.
        foreach(var standalone in effects.Where(e=>e.Primary && CanUse(e)))
        {
            var candidate = new List<MonsterPoiseCatalog.Effect>{standalone};
            if(BetterPlan(candidate,chosen)) chosen=candidate;
        }
        maxAttacks = Math.Max(maxAttacks,effects.Where(e=>e.Primary && CanUse(e)).Select(Rolls).DefaultIfEmpty(0).Max());
        maxAttacks += extra.Sum(Rolls);
        chosen.AddRange(extra);
        var attackRolls=chosen.Sum(Rolls);
        var damagingSaves=chosen.Count(e=>DamagingSave(p,e));
        var impacts = active.Select(v => {
            var s = p.Variants[v.Name];
            double trait = Math.Max(0,s.TraitCount);
            return new VariantImpact(v.Name,v.DamageType, s.EveryDamage ? trait*attackRolls : attackRolls>0 ? trait : 0,
                chosen.Sum(e => e.Attack ? (double)Get(s.Attacks,Key(e))*Rolls(e) : 0),
                chosen.Sum(e => e.Save ? (double)Get(s.Saves,Key(e)) : 0) +
                    (s.EveryDamage ? trait*damagingSaves : attackRolls==0 && damagingSaves>0 ? trait : 0),pb,BaseCr:cr,RuptureDpr:v.Name=="Rupture"?RuptureScore(chosen):0);
        }).ToList();
        // Existing infliction is budgeted once, irrespective of how it is burst.
        // The additional save only receives credit for separate, externally supplied Tremor.
        var tremorIndex=impacts.FindIndex(v=>v.Name=="Tremor");
        if(tremorIndex>=0 && p.Variants["Tremor"].BurstSave is { Enabled:true } burst)
        {
            var fraction=Math.Clamp(burst.UsesInThreeRounds,0,3)/3.0;
            var gross=burst.GrossDpr;
            var opportunity=burst.BonusAction ? 0 : fraction*(MonsterScalingCurves.At(cr,p.Style).Dpr+impacts.Sum(x=>x.Dpr));
            impacts[tremorIndex]=impacts[tremorIndex] with { BurstDpr=Math.Max(0,gross-opportunity) };
        }
        var dpr = impacts.Sum(x => x.Dpr);
        var rate = Rate(cr,p.Style,dpr,0);
        return new(impacts,chosen.GroupBy(Key,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.OrdinalIgnoreCase),maxAttacks,notice,rate.Delta,rate.Target,rate.Rounded);
    }
    public static (double Delta,double Target,double Rounded) Rate(double cr, MonsterScalingStyle style, double dpr, double hpLoss)
    {
        double Inverse(double value, Func<MonsterScalingCurves.Point,double> metric)
        {
            var points = MonsterScalingCurves.Ratings.Select(r => MonsterScalingCurves.At(r,style)).ToArray();
            if (value <= metric(points[0])) return 0;
            for (var i=1;i<points.Length;i++) if(value<=metric(points[i]))
                return points[i-1].Cr+(points[i].Cr-points[i-1].Cr)*(value-metric(points[i-1]))/(metric(points[i])-metric(points[i-1]));
            return 30;
        }
        var b = MonsterScalingCurves.At(cr,style);
        var delta = style == MonsterScalingStyle.DnD && cr >= 1 && cr <= 19 ? dpr/12-hpLoss/30 :
            ((dpr == 0 ? 0 : Inverse(b.Dpr+dpr,x=>x.Dpr)-cr)+(hpLoss == 0 ? 0 : Inverse(Math.Max(0,b.Hp-hpLoss),x=>x.Hp)-cr))/2;
        var target = Math.Clamp(cr+delta,0,30);
        return (delta,target,MonsterScalingCurves.Ratings.OrderBy(x=>Math.Abs(x-target)).ThenByDescending(x=>x).First());
    }
    public static string Trait(BurnSettings p,string family="Burn")
    {
        var parts = new List<string>();
        foreach (var every in new[]{false,true})
        {
            var gains = Gains(p,v => v.EveryDamage == every ? v.TraitCount : 0,family);
            if(gains.Length>0) parts.Add((every ? "Whenever the creature deals damage" : "The first time the creature deals damage on a turn") + ", each creature damaged gains " + gains + ".");
        }
        if(family=="Tremor" && p.Variants.TryGetValue("Tremor",out var t) && t.FirstBurst!="None")
            parts.Add("The first time the creature deals damage on a turn, it " + BurstVerb(t.FirstBurst,t.FirstBurstType) + " on each creature damaged.");
        return string.Join(" ",parts);
    }
    public static string BurstName(string type) => type=="Burst" ? "[[Status|Tremor Burst]]" : "[[Status|Amplitude Conversion("+type+")]]";
    private static string BurstVerb(string mode,string type) => (mode=="May"?"may trigger ":"triggers ")+BurstName(type);
    public static string BurstSaveText(BurstSaveSettings b)
    {
        var feet=Math.Clamp(b.Radius,0,10000);
        var area=b.AreaShape switch {
            "Cone"=>$"in a {feet}-foot cone originating from the creature",
            "Line"=>$"in a {feet}-foot line, {Math.Clamp(b.LineWidth,5,10000)} feet wide, originating from the creature",
            _=>$"within {feet} feet of the creature"
        };
        return (b.AllTargets ? "Each other creature " : "One other creature of the attacker’s choice ") + area + $" must succeed on a DC {Math.Clamp(b.Dc,1,40)} {b.Ability} saving throw or suffer " + BurstName(b.BurstType) + ".";
    }
    private static string Gains(BurnSettings p, Func<BurnVariantSettings,int> amount,string? family=null) => string.Join(" and ",Variants.Where(v=>(family is null || Family(v.Name)==family) && p.Variants.TryGetValue(v.Name,out var s)&&amount(s)>0).Select(v=>$"{amount(p.Variants[v.Name])} count{(amount(p.Variants[v.Name])==1?"":"s")} of [[Status|{v.Name}]]"+(Family(v.Name)=="Burn"?$" ({v.DamageType.ToLowerInvariant()})":"")));
    public static string EntryText(BurnSettings p, string key, string? family=null)
    {
        var hit = Gains(p,v=>Get(v.Attacks,key),family); var save = Gains(p,v=>Get(v.Saves,key),family);
        var parts=new List<string>();
        if(hit.Length>0) parts.Add("On a hit, the target also gains "+hit+".");
        if(save.Length>0) parts.Add("On a failed saving throw, the target also gains "+save+".");
        if((family is null || family=="Rupture") && p.Variants.TryGetValue("Rupture",out var r) && r.Triggers.TryGetValue(key,out var trigger) && trigger!="Default")
            parts.Add(trigger=="No" ? "This attack does not trigger [[Status|Rupture]] on a hit." : "On a hit, this attack triggers [[Status|Rupture]] already on the target before any new Rupture is inflicted.");
        if((family is null || family=="Tremor") && p.Variants.TryGetValue("Tremor",out var t) && t.Triggers.TryGetValue(key,out var mode) && mode!="None")
            parts.Add("On a hit, the creature "+BurstVerb(mode,t.BurstTypes.GetValueOrDefault(key,"Burst"))+" on the target.");
        return string.Join(" ",parts);
    }
    public static Application Apply(StatBlockData original, StatBlockData planning, BurnSettings settings, MonsterPoise.Application? poise = null, MonsterScalingStyle? combinedStyle = null)
    {
        var p = settings.Copy();
        p.Style=combinedStyle??poise?.Settings.Style??p.Style;
        if (!p.HasChanges) throw new ArgumentException("Select at least one status effect.");
        if (!MonsterStatBlockAlteration.TryReadCr(original.ChallengeRating,out var cr)) throw new ArgumentException("Unsupported CR.");
        var estimate = Evaluate(planning,p,cr,ReadPb(original,cr));
        var source = poise?.Data ?? original;
        var clone = source.CopyForAlteration();
        var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        StatBlockEntry Copy(StatBlockEntry e,string section,string prefix,bool annotate)
        {
            var name = prefix+e.Name.Trim(); var key = section+"|"+name;
            var text = annotate ? EntryText(p,key) : "";
            if(text.Length>0) matched.Add(key);
            return new StatBlockEntry { Name=e.Name, NameFormat=e.NameFormat, Cost=e.Cost, Description=e.Description,
                AdditionalText=string.Join(" ",new[]{e.AdditionalText,text}.Where(x=>!string.IsNullOrWhiteSpace(x))), InlineFormatting=new(e.InlineFormatting,StringComparer.OrdinalIgnoreCase), Spellcasting=e.Spellcasting,
                Options=e.Options.Select(x=>Copy(x,section,name+" / ",annotate)).ToList(), Subentries=e.Subentries.Select(x=>Copy(x,section,name+" / ",annotate)).ToList(), Bullets=e.Bullets.Select(x=>Copy(x,section,name+" / ",false)).ToList() };
        }
        List<StatBlockEntry> List(IEnumerable<StatBlockEntry> entries,string section)=>entries.Select(e=>Copy(e,section,"",true)).ToList();
        StatBlockLegendaryActions Section(StatBlockLegendaryActions s,string name)=>new(){ Header=s.Header, Intro=s.Intro, Uses=s.Uses, UsesText=s.UsesText, ActionsPerRound=s.ActionsPerRound, Entries=List(s.Entries,name) };
        clone.Traits=List(source.Traits,"Trait"); clone.Actions=List(source.Actions,"Action"); clone.BonusActions=List(source.BonusActions,"Bonus action"); clone.Reactions=List(source.Reactions,"Reaction");
        clone.LegendaryActions=Section(source.LegendaryActions,"Legendary action"); clone.LegendaryReactions=Section(source.LegendaryReactions,"Legendary reaction"); clone.MythicActions=Section(source.MythicActions,"Mythic action"); clone.LairActions=Section(source.LairActions,"Lair action");
        var missing=p.Variants.Values.SelectMany(v=>v.Attacks.Concat(v.Saves)).Where(x=>x.Value>0&&!matched.Contains(x.Key)).Select(x=>x.Key).Concat(p.Variants.Values.SelectMany(v=>v.Triggers).Where(x=>x.Value!="Default" && x.Value!="None" && !matched.Contains(x.Key)).Select(x=>x.Key)).Distinct().ToList();
        if(missing.Count>0) throw new ArgumentException("Missing status abilities: "+string.Join(", ",missing));
        foreach(var family in Families) { var trait=Trait(p,family); if(trait.Length>0) clone.Traits.Add(new(){Name=family+" Infliction",NameFormat="bold_italic",Description=trait}); }
        if(p.Variants.TryGetValue("Tremor",out var t) && t.BurstSave.Enabled) {
            var entries=t.BurstSave.BonusAction?clone.BonusActions:clone.Actions;
            entries.Add(new(){Name=t.BurstSave.BurstType=="Burst"?"Tremor Burst":"Amplitude Conversion ("+t.BurstSave.BurstType+")",NameFormat="bold_italic",Description=BurstSaveText(t.BurstSave)});
        }
        var rate=Rate(cr,combinedStyle??poise?.Settings.Style??p.Style,estimate.Dpr+(poise?.Estimate.FriendlyDpr??0),poise?.Estimate.EnemyHpLoss??0);
        if(rate.Rounded!=cr)
        {
            var plus=Regex.IsMatch(original.ChallengeRating,@"^\s*(?:CR\s*)?[\d./]+\+");
            var oldXp=Regex.Match(original.ChallengeRating,@"([\d,]+)\s*XP",RegexOptions.IgnoreCase);
            var factor=plus?1.5:1.0;
            if(oldXp.Success&&int.TryParse(oldXp.Groups[1].Value.Replace(",",""),out var xp)&&Math.Abs(xp/(double)MonsterScalingCurves.Experience(cr)-1.5)<.05) factor=1.5;
            clone.ChallengeRating=$"{MonsterScalingCurves.Label(rate.Rounded)}{(plus?"+":"")} ({Math.Round(MonsterScalingCurves.Experience(rate.Rounded)*factor,MidpointRounding.AwayFromZero).ToString("N0",CultureInfo.InvariantCulture)} XP)";
        }
        else clone.ChallengeRating=original.ChallengeRating;
        return new(clone,p,estimate with { DeltaCr=rate.Delta,TargetCr=rate.Target,RoundedCr=rate.Rounded });
    }
}
