# Spell browser type filters

The **Spells by Type** button on `/spells` offers five broad categories:

- **Damage Dealing**: spells whose rules can inflict damage. Choose **Attack Roll**, **Saving Throw**, or **Any Damage Method**. The broad category also includes damage without either mechanic (such as automatic damage). Spells using both methods appear in both subfilters.
- **Healing**: spells that restore hit points or return a creature to life.
- **Defence**: spells that protect creatures or allies through AC bonuses, resistance, temporary hit points, protective barriers, attack prevention, or similar defensive effects. A spell can also be Damage Dealing, Healing, Utility or Status Condition.
- **Utility**: spells that do not clearly fall into the other categories (for example, travel, reconnaissance, equipment and other support spells). They are not limited by spell school.
- **Status Condition**: spells whose effects apply, lift, or meaningfully interact with a named Status glossary condition. Choose a specific condition from the second dropdown or select All Statuses. The dropdown contains the Status terms that actually occur in classified spells.

Types are **not mutually exclusive**. The type browser combines with class, school, spell-group, level and search filters. Its state is persisted in the `/spells?typeOpen=1&type=...` URL and return links.

## Metadata and upkeep

The 1,263 source spell records remain unchanged. Their type metadata is in `wwwroot/data/spell-type-index.json`, with entries keyed by `level-folder/slug` (for example `3rd/fireball`). `SpellService` attaches this metadata to the in-memory browser data on full-catalogue loading.

To regenerate after editing or adding spells, run:

```sh
python3 GlossaryTools/generate_spell_types.py
```

The Defence classification uses defensive mechanics in the text rather than simply treating every Abjuration spell as defensive. It deliberately has some conservative rules; use manual additions/removals in the override file for spells with unusual or ambiguous wording.

The script reads the current spell JSON and the status terms/aliases in `wwwroot/data/glossary.json`. It attempts a conservative initial classification from spell effects, not just spell school. Explicit `[[Status|...]]` annotations are used to identify supported conditions, and it also looks for clear unannotated core-condition references. Routine concentration requirements do not count as applying a Status condition. The script writes `GlossaryTools/spell_type_report.json`.

**Classification is a rules-text heuristic, not a guarantee of semantic perfection for all 1,263 custom spells.** Inspect unusual multipurpose spells and correct them by adding entries to `wwwroot/data/spell-type-overrides.json`. For example:

```json
{
  "2nd/heat-metal": { "damageMethods": [] },
  "5th/incorporeality": { "types": ["Utility"], "damageMethods": [] }
}
```

Supported fields are `types` (`Damage Dealing`, `Healing`, `Defence`, `Utility`, `Status Condition`), `addTypes` and `removeTypes` (partial changes to inferred types), `damageMethods` (`Attack Roll`, `Saving Throw`), and `statuses` (the exact canonical Status glossary terms). Overrides survive regeneration; invalid status names and inconsistent method/type combinations are rejected. When adding a new spell file without regenerating the index, it temporarily appears under Utility until the metadata is rebuilt.

There is no change to the words or mechanics shown in spell descriptions, and the classifications do not alter glossary links or spell group/ritual settings.

## Defence review

The Defence category is not based on the school of magic. The generator detects direct protective effects and includes hand-reviewed overrides for examples such as Shield, Sanctuary, Death Ward, counterspelling and protective barriers. Offensive spells that only mention another creature’s AC, a resisting enemy, or a saving throw are not classified as Defence merely for those words. The `addTypes`/`removeTypes` overrides are applied after automated classification and persist when the index is regenerated. Defence can overlap with Utility or any other type.
