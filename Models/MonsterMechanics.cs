using System.Text.Json;
using System.Text.Json.Serialization;

namespace Website_of_Everything.Models;

/// <summary>Versioned, non-rendered mechanical annotations for a stat block.
/// Descriptions remain the presentation source; IDs are local to this stat block.</summary>
public sealed class MonsterMechanics
{
    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("origin")] public string Origin { get; set; } = "";
    [JsonPropertyName("effects")] public List<MonsterMechanicalEffect> Effects { get; set; } = new();
    [JsonPropertyName("multiattack_source")] public string? MultiattackSource { get; set; }
    [JsonPropertyName("routine_status")] public string RoutineStatus { get; set; } = "needs_review";
    [JsonPropertyName("routines")] public List<MonsterActionRoutine> Routines { get; set; } = new();
    [JsonPropertyName("review_note")] public string? ReviewNote { get; set; }
}

public sealed class MonsterMechanicalEffect
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("section")] public string Section { get; set; } = "";
    // Diagnostic path to the source entry. IDs, not array positions, are used by routines.
    [JsonPropertyName("source_path")] public List<JsonElement> SourcePath { get; set; } = new();
    [JsonPropertyName("attack_roll")] public bool AttackRoll { get; set; }
    [JsonPropertyName("forces_save")] public bool ForcesSave { get; set; }
    [JsonPropertyName("attack_types")] public List<string> AttackTypes { get; set; } = new();
    [JsonPropertyName("attack_kind")] public string? AttackKind { get; set; }
    [JsonPropertyName("saving_throws")] public List<MonsterMechanicalSave> SavingThrows { get; set; } = new();
    [JsonPropertyName("limited_use")] public bool LimitedUse { get; set; }
    [JsonPropertyName("max_uses_per_turn")] public int? MaxUsesPerTurn { get; set; }
    // Optional scenario restrictions and grouped attack-roll alternatives.
    [JsonPropertyName("availability")] public string? Availability { get; set; }
    [JsonPropertyName("routine_spellcasting")] public bool RoutineSpellcasting { get; set; }
    [JsonPropertyName("attack_roll_patterns")] public List<List<int>> AttackRollPatterns { get; set; } = new();
    [JsonPropertyName("default_roll_pattern")] public List<int> DefaultRollPattern { get; set; } = new();
}

public sealed class MonsterMechanicalSave
{
    [JsonPropertyName("ability")] public string Ability { get; set; } = "";
    [JsonPropertyName("dc")] public int Dc { get; set; }
}

/// <summary>Alternatives are mutually exclusive. Slots are ordered and mandatory;
/// each of Count uses selects one of Choices, respecting per-routine use caps.</summary>
public sealed class MonsterActionRoutine
{
    [JsonPropertyName("slots")] public List<MonsterRoutineSlot> Slots { get; set; } = new();
}

public sealed class MonsterRoutineSlot
{
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("choices")] public List<MonsterRoutineChoice> Choices { get; set; } = new();
}

public sealed class MonsterRoutineChoice
{
    [JsonPropertyName("effect_id")] public string EffectId { get; set; } = "";
    [JsonPropertyName("max_uses")] public int? MaxUses { get; set; }
}
