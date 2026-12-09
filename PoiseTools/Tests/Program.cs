using Website_of_Everything.Models;
using Website_of_Everything.Services;

static void Near(double actual, double expected, string label)
{
    if (Math.Abs(actual - expected) > 1e-8) throw new Exception($"{label}: expected {expected}, got {actual}");
}
static PoiseSettings Settings(int n) => new() { Attacks = Enumerable.Range(0, n).Select(_ => new PoiseAttackSlot()).ToList() };
var p = Settings(4); p.Start = 2; Near(MonsterPoise.Evaluate(p, 5).SelfDpr, 3.927040931859444, "Original start");
p.Start = 0; p.Attack = 2; Near(MonsterPoise.Evaluate(p, 5).SelfDpr, 10.332896167496932, "Original attack");
p.Attack = 0; p.Hit = 2; Near(MonsterPoise.Evaluate(p, 5).SelfDpr, 6.305466743356923, "Original hit");
p = Settings(10); p.Attack = 12; Near(MonsterPoise.Evaluate(p, 5).SelfDpr, 52.5, "Ten attacks");
p.CriticalMinimum = 19; Near(MonsterPoise.Evaluate(p, 5).SelfDpr, 63, "Expanded crit");
p = Settings(3); p.Attack = 2; p.Hit = 3;
p.Attacks[0].OnHit = false; p.Attacks[1].OnAttack = false; p.Attacks[2].OnAttack = p.Attacks[2].OnHit = false;
Near(MonsterPoise.Evaluate(p, 5).SelfDpr, 4.754950442213221, "Selective attacks");
p = Settings(2); p.Save = 4; p.Saves.Add(new() { Kind = PoiseSaveKind.SucceedsSave, AfterAttack = 0, SuccessPercent = 60 }); p.Saves.Add(new() { Kind = PoiseSaveKind.TargetFails, AfterAttack = 1, SuccessPercent = 60 });
Near(MonsterPoise.Evaluate(p, 5).SelfDpr, 4.067576296875002, "Save timing and probability");
p = Settings(4); p.All = p.Allies = 2; p.AllyCount = p.EnemyCount = 10;
var both = MonsterPoise.Evaluate(p, 5); p.All = 0; p.Allies = 4; var alliesOnly = MonsterPoise.Evaluate(p, 5);
Near(both.AllyDpr, alliesOnly.AllyDpr, "Stacking grants"); Near(both.SelfDpr, alliesOnly.SelfDpr, "Self stacking grants"); Near(alliesOnly.EnemyHpLoss, 0, "Enemies excluded");
p = Settings(0); p.Save = 12; p.Saves.Add(new()); Near(MonsterPoise.Evaluate(p, 5).SelfDpr, 0, "No attack rolls");
p = Settings(10); p.Attack = 12; var original = new StatBlockData { ChallengeRating = "5 (1,800 XP)", HitPoints = "100" };
var a = MonsterPoise.Apply(original, p); if (original.Traits.Count != 0 || a.Data.Traits.Count != 1 || a.Data.HitPoints != original.HitPoints || original.ChallengeRating != "5 (1,800 XP)") throw new Exception("Original stat block was changed");
if (MonsterPoise.Simulate(p) != MonsterPoise.Simulate(p)) throw new Exception("Seeded trials not reproducible");
p = Settings(10); p.Attack = 99; p.Start = -3; p.AllyCount = 99; p.EnemyCount = -1;
if (p.Attack != 12 || p.Start != 0 || p.AllyCount != 10 || p.EnemyCount != 0) throw new Exception("Input caps not enforced");
Near(MonsterPoise.Evaluate(p, 5).SelfDpr, 52.5, "Capped gain");
// Stat-block discovery: named effects are selectable, bullets belong to their parent.
var catalogMonster = new StatBlockData
{
    Actions = new()
    {
        new() { Name = "Multiattack", Description = "The monster makes one Bite attack and two Claw attacks." },
        new() { Name = "Bite", Description = "Melee Weapon Attack: +7 to hit.", Bullets = new() { new() { Name = "Venom", Description = "The target must make a DC 14 Constitution saving throw." } } },
        new() { Name = "Claw", Description = "Melee Weapon Attack: +7 to hit.", Bullets = new() { new() { Name = "Extra damage", Description = "Melee Weapon Attack: +7 to hit." } } },
        new() { Name = "Breath", Description = "Targets must make a DC 15 Dexterity saving throw.", Bullets = new() { new() { Name = "Failure", Description = "Make a DC 15 Dexterity saving throw." } } },
        new() { Name = "Roar", Description = "The creature roars." },
        new() { Name = "Elemental options", Options = new() { new() { Name = "Lightning", Description = "Targets must make a DC 15 Dexterity saving throw." } } }
    }
};
var found = MonsterPoiseCatalog.Find(catalogMonster);
if (found.Count != 4 || found.Any(e => e.Name is "Multiattack" or "Venom" or "Extra damage" or "Failure" or "Roar") || !found.Single(e => e.Name == "Bite").Save || !found.Single(e => e.Name == "Breath").Save || found.Count(e => e.Attack) != 2) throw new Exception("Stat block effect discovery failed");
var defaultCounts = MonsterPoiseCatalog.DefaultAttacks(catalogMonster, found);
if (defaultCounts["Bite"] != 1 || defaultCounts["Claw"] != 2) throw new Exception("Multiattack defaults failed");
Console.WriteLine("Poise smoke tests passed.");

// Automatic Multiattack planning; selections change only discretionary slots.
static void Plan(string text, string preferred, params string[] expected)
{
    var monster = new StatBlockData { Actions = new() {
        new() { Name = "Multiattack", Description = text },
        new() { Name = "Bite", Description = "Melee Weapon Attack: +7 to hit." },
        new() { Name = "Claw", Description = "Melee Weapon Attack: +7 to hit." },
        new() { Name = "Bow", Description = "Ranged Weapon Attack: +7 to hit." },
        new() { Name = "Beam", Description = "Ranged Spell Attack: +7 to hit." }
    } };
    var plan = MonsterPoiseCatalog.PlanAttacks(monster, MonsterPoiseCatalog.Find(monster), e => e.Name == preferred ? 4 : 0);
    var actual = plan.Attacks.Select(a => a.Name).ToArray();
    if (!actual.SequenceEqual(expected)) throw new Exception($"Multiattack '{text}': expected {string.Join(", ", expected)}, got {string.Join(", ", actual)}");
}
Plan("The dragon makes one Bite attack and two Claw attacks.", "Bite", "Bite", "Claw", "Claw");
Plan("The dragon makes three attacks: one with its Bite and two with its Claws.", "Bite", "Bite", "Claw", "Claw");
Plan("The monster makes three attacks, choosing between its Bite and Claw.", "Claw", "Claw", "Claw", "Claw");
Plan("The monster makes three weapon attacks.", "Beam", "Bite", "Bite", "Bite");
Plan("The monster makes three Bite attacks or two Bow attacks.", "Bow", "Bow", "Bow");
Plan("The monster makes three melee weapon attacks or two ranged weapon attacks.", "Bow", "Bow", "Bow");
Plan("The monster attacks once each with its Bite and Claws.", "Claw", "Bite", "Claw");
Plan("The monster makes three attacks, choosing between its Bite and Claw. It can only use its Bite once per turn.", "Bite", "Bite", "Claw", "Claw");
Plan("The monster makes three weapon attacks, which must include one Bite and one Claw attack.", "Bow", "Bite", "Claw", "Bow");
Plan("The monster makes one Bite attack and two Claw attacks. It can replace its Bite with its Bow.", "Bow", "Bow", "Claw", "Claw");
Plan("The monster makes two Claw attacks, then one attack with its Bite.", "Bow", "Claw", "Claw", "Bite");
Console.WriteLine("Automatic attack planning smoke tests passed.");

// Regressions for real descriptions in the bundled bestiary.
static void ReviewedPlan(string title, string text, string preferred, string[] expected, params string[] names)
{
    var monster = new StatBlockData { Title = title, Actions = new() { new() { Name = "Multiattack", Description = text } } };
    foreach (var name in names) monster.Actions.Add(new() { Name = name, Description = "Melee Weapon Attack: +7 to hit." });
    var result = MonsterPoiseCatalog.PlanAttacks(monster, MonsterPoiseCatalog.Find(monster), e => e.Name == preferred ? 10 : 0);
    if (!result.Attacks.Select(a => a.Name).SequenceEqual(expected)) throw new Exception($"{title}: {string.Join(", ", result.Attacks.Select(a => a.Name))}");
}
ReviewedPlan("Family Sentinel", "The sentinel makes three attacks: two with its Gunblade and one Shield Bash.", "Gunblade (Trigger)", new[] { "Gunblade", "Gunblade", "Shield Bash" }, "Gunblade", "Gunblade (Trigger)", "Shield Bash");
ReviewedPlan("Family Gunner", "The gunner makes two attacks, either making two with its scoped rifle, or making one each with their revolver and shortsword.", "Revolver", new[] { "Revolver", "Shortsword" }, "Revolver", "Shortsword", "Scoped Rifle");
ReviewedPlan("Family Gunner", "The gunner makes two attacks, either making two with its scoped rifle, or making one each with their revolver and shortsword.", "Scoped Rifle", new[] { "Scoped Rifle", "Scoped Rifle" }, "Revolver", "Shortsword", "Scoped Rifle");
ReviewedPlan("DGR 107 - KHAGAN", "The DGR makes three attacks: two with its Slam, and one with its Laser Stinger or Eidorocket Salvo.", "Eidorocket Salvo", new[] { "Slam", "Slam", "Eidorocket Salvo" }, "Slam", "Laser Stinger", "Eidorocket Salvo");
ReviewedPlan("Ciralakar", "Ciralakar makes three Jasper Slam attacks or two Splinter Arrow attacks.", "Jasper Bark Strike", new[] { "Jasper Bark Strike", "Jasper Bark Strike", "Jasper Bark Strike" }, "Jasper Bark Strike", "Splinter Arrow");
ReviewedPlan("Galadandé", "Galadandé makes two Hoof attacks then one Citrine Horn attack, or makes two Radiant Spear attacks.", "Radiant Spear", new[] { "Radiant Spear", "Radiant Spear" }, "Hoof", "Citrine Horn", "Radiant Spear");
ReviewedPlan("Hadoscrambler", "The capybara makes three attacks: one with its Bite, and two Claw Strikes.", "Bite", new[] { "Bite", "Claw Strikes", "Claw Strikes" }, "Bite", "Claw Strikes", "Leap");
ReviewedPlan("Collective Tribune", "The tribune attacks three times with its Thesite Psychogauntlets, up to two of which can be replaced with using the Dark Road Selection once each. It cannot target the same creature twice in the same turn with Dark Road Selection.", "Dark Road Selection", new[] { "Thesite Psychogauntlets", "Dark Road Selection", "Dark Road Selection" }, "Thesite Psychogauntlets", "Dark Road Selection");
Console.WriteLine("Bestiary routine regression tests passed.");

// Metadata takes precedence over prose, retains ordered fixed uses, and enforces
// a global use cap even when a flexible slot precedes a mandatory one.
var structuredMonster = new StatBlockData
{
    Title = "Structured mechanics test",
    Actions = new()
    {
        new() { Name = "Multiattack", Description = "The monster uses its custom routine." },
        new() { Name = "Bite", Description = "Melee Weapon Attack: +7 to hit.", Bullets = new() { new() { Name = "Venom", Description = "DC 14 Constitution saving throw." } } },
        new() { Name = "Claw", Description = "Melee Weapon Attack: +7 to hit." },
        new() { Name = "Roar", Description = "DC 14 Wisdom saving throw." }
    },
    Mechanics = new()
    {
        Version = 1, Origin = "manual", RoutineStatus = "manual",
        Effects = new()
        {
            new() { Id = "action-bite", Name = "Bite", Section = "Action", AttackRoll = true, ForcesSave = true, MaxUsesPerTurn = 1 },
            new() { Id = "action-claw", Name = "Claw", Section = "Action", AttackRoll = true },
            new() { Id = "action-roar", Name = "Roar", Section = "Action", ForcesSave = true }
        },
        Routines = new()
        {
            new() { Slots = new()
            {
                new() { Count = 2, Choices = new() { new() { EffectId = "action-bite" }, new() { EffectId = "action-claw" } } },
                new() { Count = 1, Choices = new() { new() { EffectId = "action-bite" } } },
                new() { Count = 1, Choices = new() { new() { EffectId = "action-roar" } } }
            } }
        }
    }
};
var structuredCatalog = MonsterPoiseCatalog.Find(structuredMonster);
if (structuredCatalog.Count != 3 || !structuredCatalog.Single(e => e.Name == "Bite").Save || structuredCatalog.Any(e => e.Name == "Venom"))
    throw new Exception("Metadata effect discovery failed");
var structuredPlan = MonsterPoiseCatalog.PlanAttacks(structuredMonster, structuredCatalog, e => e.Name == "Bite" ? 12 : 1);
if (!structuredPlan.Attacks.Select(e => e.Name).SequenceEqual(new[] { "Claw", "Claw", "Bite" }))
    throw new Exception("Metadata global cap or mandatory attack order failed");
var fullRoutine = MonsterMechanicsEngine.Select(structuredMonster, e => e.AttackRoll ? 1 : 0);
if (fullRoutine?.Uses.Count != 4 || fullRoutine.Uses[^1].Name != "Roar") throw new Exception("Save-only action was not retained in the routine");
var serialized = "{\"actions\":" + System.Text.Json.JsonSerializer.Serialize(structuredMonster.Actions) +
    ",\"mechanics\":" + System.Text.Json.JsonSerializer.Serialize(structuredMonster.Mechanics) + "}";
var roundtrip = System.Text.Json.JsonSerializer.Deserialize<StatBlockData>(serialized)!;
if (roundtrip.Mechanics?.Effects.Count != 3 || MonsterMechanicsEngine.Select(roundtrip, e => 1)?.Uses.Count != 4)
    throw new Exception("Mechanical JSON round trip failed");
structuredMonster.Mechanics!.RoutineStatus = "generated";
structuredMonster.Mechanics.MultiattackSource = "Earlier text";
if (MonsterMechanicsEngine.Select(structuredMonster, e => 1) is not null) throw new Exception("Stale generated metadata was accepted");
Console.WriteLine("Structured mechanics tests passed.");
