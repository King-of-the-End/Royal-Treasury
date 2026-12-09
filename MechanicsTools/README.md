# Royal Treasury mechanical metadata — version 1

## Purpose

`mechanics` is an optional, invisible object on each individual object in a monster document's `Stat Blocks` array. Descriptions and all existing presentation fields remain unchanged. The `StatBlock` renderer does not read the new object. The stat-block alteration services can instead use explicit effect IDs and legal routine slots. There is one metadata object per variant, not per monster family.

The runtime only requires the updated JSON, models and services. This directory is excluded from the web build and is for development, migration, documentation and validation.

## Example

A fixed Bite/Claw combination with a flexible third slot, and a once-per-turn Bite cap:

```json
{
  "version": 1,
  "origin": "manual",
  "multiattack_source": "The creature makes three attacks, one of which must be its Bite.",
  "routine_status": "manual",
  "effects": [
    {
      "id": "action-bite",
      "name": "Bite",
      "section": "Action",
      "source_path": ["actions", 1],
      "attack_roll": true,
      "forces_save": false,
      "attack_types": ["melee"],
      "attack_kind": "weapon_or_other",
      "saving_throws": [],
      "limited_use": false,
      "max_uses_per_turn": 1
    },
    {
      "id": "action-claw",
      "name": "Claw",
      "section": "Action",
      "source_path": ["actions", 2],
      "attack_roll": true,
      "forces_save": false,
      "attack_types": ["melee"],
      "attack_kind": "weapon_or_other",
      "saving_throws": [],
      "limited_use": false,
      "max_uses_per_turn": null
    }
  ],
  "routines": [
    {
      "slots": [
        { "count": 1, "choices": [{ "effect_id": "action-bite" }] },
        { "count": 2, "choices": [{ "effect_id": "action-bite" }, { "effect_id": "action-claw" }] }
      ]
    }
  ]
}
```

- IDs are unique and stable within a stat block; keep an ID when renaming an action and update its `name` and `source_path` accordingly.
- `source_path` is diagnostic and resolves to the actual named entry, never a bullet. Bullet text is part of the enclosing effect. Named nested options may be independent effects where their parent is only a container.
- `attack_roll` and `forces_save` are independent flags. `saving_throws` lists explicit DC/ability pairs found in the source, not an event count. A save-only action may occupy a slot without making an attack roll. Unspecified DCs or conditional saves are not inferred.
- A routine is an ordered sequence of mandatory slots. Each `count` is the number of uses drawn from that slot's `choices`. Multiple routines represent mutually exclusive alternatives. An empty slot list represents no modelled uses. `max_uses` on a choice is a per-routine cap, applied globally alongside the effect's `max_uses_per_turn` (not just within one slot). A fixed action is a single-choice slot. The optimiser compares complete legal routines rather than greedily filling slots.
- `origin: manual` protects hand-maintained metadata from the migration script. Use `routine_status: manual` after verifying the structured routine. Generated routines retain the source description for a stale-text check; the renderer still reads the original description.
- The engine uses a caller-provided additive score. Poise scores selected on-attack gain plus 60% of on-hit gain, respecting fixed slots, alternatives and caps. A non-attack use scores zero in the attack-only Poise calculation. The Poise calculator still caps attack rolls at ten.

## Current coverage and limitations

- All 426 CR-folder monster documents (439 stat blocks) has metadata. The six unresolved routines are listed in `migration_report.json`; these use the pre-existing text-based fallback, with a notice in the Poise editor.
- `generated`: a simple structured baseline extracted using a conservative grammar (or a standalone action choice where Multiattack is absent). `reviewed_baseline`: an imported or specifically reviewed baseline, **not** a full combat rules interpreter. Recharge, spellcasting, resource, target, mythic and other conditional rules may not be represented. Named save effects and DCs were extracted heuristically, and should be reviewed when an ability has unusual wording. No combat simulation of spell lists is implied.
- Poise uses explicit metadata for its catalog and attack routines when valid. Save event counts and timing remain configurable in Poise; the new metadata does not yet automatically schedule all saves. Off-turn attacks are not added to the main routine. Simple CR Alteration uses fixed metadata combinations within its existing safe-rewrite checks. After CR scaling, it discards the old annotation on the temporary copy so changed attacks and DCs cannot be paired with stale metadata. Rebuilding structured metadata for altered previews is a later phase.
- The legacy parser and reviewed override file remain as compatibility fallbacks. This release does not add structured damage formulas, resources, duration, status application, recharge probabilities or complete conditional mechanics; those belong in future schema versions.

## Updating and validating

From the repository root, using Python 3 and `jsonschema` (for validation):

```bash
python MechanicsTools/migrate.py --dry-run
python MechanicsTools/migrate.py
python MechanicsTools/migrate.py --replace-generated
python MechanicsTools/validate.py
```

The default migration only adds missing metadata. `--replace-generated` regenerates metadata marked `origin: generated` and preserves manual annotations. Use it after changing visible action text or adding/removing attacks, or update the metadata manually. Never mark a routine `manual` without reviewing it. The generator reads the earlier baseline overrides in `Services/MonsterPoiseRoutineOverrides.cs` and additional exact-description-keyed mappings in `baseline_overrides.json`. It never modifies descriptions. Use `validate.py --original path/to/pre-migration.zip` to verify existing JSON data was not changed, ignoring the added `mechanics` field.

The validator checks JSON schema, unique IDs, source links, routine references and cap feasibility, along with selected bestiary regressions. It does not prove every heuristic semantic inference correct. The C# smoke-test project includes additional metadata, global cap, order, JSON round-trip and stale-source tests:

```bash
dotnet run --project PoiseTools/Tests/PoiseTests.csproj
```

## Future extension

Add typed data for damage instances, attack modes, target limits, conditions, save triggers, resource costs and conditional routines in backward-compatible schema versions. Use the shared engine to score those mechanics for additional Undertomes statuses. Keep visible stat-block text and structured metadata consistent via validation; the description remains the presentation source.

## Six reviewed routines and grouped attacks

The six formerly unresolved routines have manually maintained metadata (`origin: manual`,
`routine_status: reviewed_baseline`). `migrate.py --replace-generated` preserves these.
`availability` marks Mythic-only and recharge-dependent effects; the Poise editor selects
a scenario rather than simulating the transition or recharge probability. `routine_spellcasting`
allows a trait to occupy an action slot; unspecified individual spells are not assigned attack rolls.
`attack_roll_patterns` lists permitted groups of projectiles sharing one d20 roll, with
`default_roll_pattern` used when opening the editor. Each consolidated roll can trigger at most
one Posture Critical Hit. In per-projectile mode Poise is generated once per projectile in the
roll group, before that roll or after its hit, while the individual grant remains limited to 12.
Saving throw event frequencies remain individually configurable; they are not automatically
inferred from the selected attack routine, and off-turn actions remain outside baseline planning.

Run `python MechanicsTools/review_six_tests.py` for the reviewed routine regression checks.
