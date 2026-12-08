#!/usr/bin/env python3
"""Build an editable spell-type index for the Spells page.

Uses rules text from wwwroot/data/spells, not spell school or class. Entries can
belong to multiple categories. JSON spell records are never modified.

Run from anywhere: python3 GlossaryTools/generate_spell_types.py
Optionally review/edit wwwroot/data/spell-type-overrides.json to override the
heuristics for spells with unusual mechanics. Overrides survive regeneration.
"""
from __future__ import annotations
import collections
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / 'wwwroot' / 'data'
SPELLS = DATA / 'spells'
OUTPUT = DATA / 'spell-type-index.json'
OVERRIDES = DATA / 'spell-type-overrides.json'
REPORT = ROOT / 'GlossaryTools' / 'spell_type_report.json'

LEVELS = ('cantrips','1st','2nd','3rd','4th','5th','6th','7th','8th','9th')
STRIP_MARK = re.compile(r'\[\[(?:Status|Style)\|([^\]\n]+)\]\]')
STATUS_MARK = re.compile(r'\[\[Status\|([^\]\n]+)\]\]')
DICE = r'(?:\d*d\d+|\d+\s*(?:points?|hit points?))'
DAMAGE = re.compile(r'\bdamag(?:e|es|ed|ing)\b', re.I)
DAMAGE_ACTION = re.compile(
    r'\b(?:takes?|deals?|dealt|suffers?|inflicts?|receives?|causes?|sustains?)\b.{0,105}?\b(?:damage|'+DICE+r')\b', re.I|re.S
)
DAMAGE_ROLL = re.compile(r'\b\d+d\d+\b.{0,35}?\bdamage\b|\b\d+d\d+\s+(?:force|radiant|necrotic|fire|cold|lightning|thunder|poison|acid|psychic|bludgeoning|piercing|slashing)\b',re.I)
DAMAGE_NEGATION = re.compile(r'(?:can.t|cannot|doesn.t|does not|never|without|no|immune to|resistant to|prevent|avoids?|reduce\w*)\s+(?:\w+\s+){0,5}(?:deal|take|cause|suffer|receive|inflict|damage)',re.I)
ATTACK = re.compile(
    r'\b(?:make|makes|perform|performs|roll|rolls|use|uses)\b.{0,65}?\b(?:melee|ranged|spell|weapon)?\s*attacks?\b'
    r'|\b(?:make|makes|roll|rolls)\b.{0,65}?\battack rolls?\b'
    r'|\bon (?:a |an )?hit\b|\bwhen (?:your|the|this) attack hits\b', re.I | re.S
)
SAVE = re.compile(r'\b(?:saving throw|saving throws|succeed on (?:a|an) \w+ save|failed save|successful save)\b', re.I)
HEAL = re.compile(
    r'\b(?:regains?|restores?|recovers?|heals?)\b.{0,95}?\bhit points?\b'
    r'|\bheal(?:ing)?\b.{0,42}?\b(?:wounds?|damage|hit points?)\b', re.I|re.S
)
NO_HEAL = re.compile(r'\b(?:cannot|can.t|unable to|isn.t able to|does not|won.t|prevent\w*|stop\w*)\b.{0,35}?\b(?:regain|heal|restore|recover)\b', re.I)
TEMP_HEALTH_ONLY = re.compile(r'\btemporary hit points?\b',re.I)
CORE_STATUS_APPLIED = re.compile(
    r'\b(?:becomes?|is|are|falls?|turns?|remains?|rendered|inflicts?|causes?|knocked|knocks?|makes?)\b'
    r'.{0,40}?\b(?:blinded|charmed|deafened|frightened|grappled|incapacitated|invisible|paralyzed|petrified|poisoned|prone|restrained|stunned|unconscious)\b',
    re.I
)
INTERACT_CONCENTRATION = re.compile(r'\b(?:break|broken|disrupt|interrupt|end|lose|loses|drop|dropping|force\w*|fail)\b.{0,80}?\bconcentration\b|\bconcentration\b.{0,60}?\b(?:check|saving throw|ends|broken|lost)\b', re.I|re.S)

# The glossary's Context=Status terms and aliases are the authority for the
# Status subfilter; no labels are invented from arbitrary prose.
glossary = json.loads((DATA/'glossary.json').read_text())
statuses = {item['Term']:item for item in glossary if 'Status' in item.get('Contexts', [])}
status_alias = {}
for canonical, item in statuses.items():
    for val in [canonical, *item.get('Aliases',[])]:
        status_alias[re.sub(r'\s+', ' ',val.strip()).casefold()] = canonical
status_order = sorted(statuses, key=str.casefold)


def clean(s: str) -> str:
    return STRIP_MARK.sub(lambda match: match.group(1),s)


def mechanics_text(data):
    sections = [str(data.get('Description') or ''), str(data.get('At Higher Levels') or '')]
    for note in data.get('Special Notes',[]):
        if isinstance(note,dict):
            sections.extend(str(note.get(x) or '') for x in ('Instruction','Text','Description'))
    return '\n'.join(sections)



# Defensive effects are classified from a spell’s rules, not from its school.
# This intentionally remains conservative; site-specific exceptions go in
# spell-type-overrides.json, not the source spell JSON.
DEFENCE_EFFECTS = (
    re.compile('\\b(?:you|the\\s+(?:willing\\s+)?(?:target|creature)|a\\s+(?:willing|friendly|targeted)\\s+creature|your\\s+allies|affected\\s+creatures?|it|they)\\s+(?:\\w+\\s+){0,7}?(?:gains?|receives?|has|have|is\\s+granted)\\s+(?:\\w+\\s+){0,8}?(?:bonus\\s+to\\s+(?:its|their|your)?\\s*(?:AC|armou?r\\s+class)|\\+\\d+\\s+(?:bonus\\s+to\\s+)?(?:AC|armou?r\\s+class))\\b|\\b(?:your|the\\s+target.s|the\\s+creature.s|their)\\s+(?:base\\s+)?(?:AC|armou?r\\s+class)\\s+(?:becomes?|increases?|can.t\\s+be\\s+less\\s+than|cannot\\s+be\\s+less\\s+than|is\\s+set\\s+to|equal(?:s)?\\s+to)\\b|\\b(?:bonus\\s+to\\s+(?:your|their|the\\s+target.s|its)\\s+(?:AC|armou?r\\s+class))\\b', re.I | re.S),  # ac_bonus
    re.compile('\\b(?:add\\s+(?:\\w+\\s+){0,8}?\\bto\\s+(?:your|their|its|the\\s+target.s)\\s+(?:AC|armou?r\\s+class)|\\b(?:your|the\\s+target.s|their|its)\\s+(?:AC|armou?r\\s+class)\\s+(?:\\w+\\s+){0,3}?increases?\\b)', re.I | re.S),  # ac_bonus_2
    re.compile('\\b(?:gains?|receives?|grants?|provides?|bestows?|gets?|gain|receive|grant|provide|bestow)\\s+(?:\\w+\\s+){0,9}?\\btemporary\\s+hit\\s+points\\b', re.I | re.S),  # temp_hp
    re.compile('\\b(?:you|they|the\\s+(?:target|creature)|a\\s+(?:willing|friendly)\\s+creature|your\\s+allies|affected\\s+creatures?)\\s+(?:\\w+\\s+){0,5}?(?:have|has|gain|gains|receive|receives|are\\s+granted)\\s+advantage\\s+on\\s+(?:\\w+\\s+){0,9}?saving\\s+throws?\\b|\\b(?:grants?|provides?|gives?)\\s+(?:\\w+\\s+){0,6}?advantage\\s+on\\s+(?:\\w+\\s+){0,7}?saving\\s+throws?\\b|\\b(?:you|they|the target|the creature|allies)\\s+(?:\\w+\\s+){0,7}?(?:gain|gains|receive|receives|have|has)\\s+(?:a\\s+)?(?:\\+\\d+|\\d+d\\d+)\\s+(?:bonus\\s+)?(?:to|on)\\s+(?:\\w+\\s+){0,3}?saving\\s+throws?\\b', re.I | re.S),  # save_boon
    re.compile('\\b(?:you|they|your\\s+allies|the\\s+(?:target|creature)|allied\\s+creatures?|friendly\\s+creatures?|affected\\s+creatures?)\\s+(?:\\w+\\s+){0,7}?(?:gain|gains|receive|receives|have|has|become|becomes)\\s+(?:\\w+\\s+){0,3}?(?:resistance|immunity)\\s+to\\s+(?:\\w+\\s+){0,7}?(?:damage|bludgeoning|piercing|slashing|fire|cold|force|lightning|thunder|poison|necrotic|radiant|psychic|acid)\\b|\\b(?:you|the\\s+target|the\\s+creature|your\\s+allies)\\s+(?:\\w+\\s+){0,5}?\\b(?:are|is)\\s+(?:resistant|immune)\\s+to\\s+(?:\\w+\\s+){0,6}?(?:damage|bludgeoning|piercing|slashing|fire|cold|force|lightning|thunder|poison|necrotic|radiant|psychic|acid)\\b', re.I | re.S),  # granted_resistance
    re.compile('\\b(?:damage\\s+(?:you|they|the\\s+target|a\\s+creature|an\\s+ally)\\s+(?:would\\s+)?(?:take|takes|receive|receives)\\s+(?:is\\s+)?(?:reduced|halved|prevented)|(?:reduce|reduces|prevent|prevents)\\s+(?:incoming\\s+)?damage\\s+(?:you|the\\s+target|your\\s+allies|they)\\s+(?:would\\s+)?(?:take|takes|receive|receives))', re.I | re.S),  # damage_shield
    re.compile('\\b(?:attacks?|attack\\s+rolls?)\\s+(?:\\w+\\s+){0,11}?\\bagainst\\s+(?:you|the\\s+target|the\\s+protected\\s+creature|them|that\\s+creature|it|your\\s+allies)\\s+(?:\\w+\\s+){0,5}?\\bdisadvantage\\b|\\bdisadvantage\\s+on\\s+(?:\\w+\\s+){0,7}?\\b(?:attacks?|attack\\s+rolls?)\\s+against\\s+(?:you|the\\s+target|that\\s+creature|them|it|your\\s+allies)\\b', re.I | re.S),  # attack_mitigation
    re.compile('\\b(?:provides?|grants?|gains?|has|have)\\s+(?:\\w+\\s+){0,4}?(?:half\\s+cover|three.quarters\\s+cover|total\\s+cover)\\b', re.I | re.S),  # cover_granted
    re.compile('\\b(?:protects?\\s+(?:you|the\\s+target|a\\s+creature|the\\s+creature|your\\s+allies)\\s+from\\s+(?:attacks?|damage|harm|being\\s+hit)|(?:barrier|wall|shield)\\s+(?:\\w+\\s+){0,12}?(?:blocks?|stops?|prevents?)\\s+(?:\\w+\\s+){0,5}?\\b(?:attacks?|projectiles?|incoming\\s+damage|enemy\\s+spells?)\\b)', re.I | re.S),  # barrier
    re.compile('\\b(?:cannot|can.t|unable\\s+to)\\s+(?:\\w+\\s+){0,5}?(?:attack|target|hit)\\s+(?:you|the\\s+target|the\\s+protected\\s+creature|your\\s+allies)\\b|\\b(?:attacks?|attack\\s+rolls?)\\s+(?:\\w+\\s+){0,7}?\\b(?:automatically\\s+miss|automatically\\s+fail|miss\\s+you|miss\\s+the\\s+target)\\b', re.I | re.S),  # prevent_targeting
    re.compile('\\b(?:you|the\\s+(?:target|creature)|your\\s+allies)\\s+(?:\\w+\\s+){0,5}?\\b(?:become|becomes|turn|turns|are|is)\\s+invisible\\b', re.I | re.S),  # invisibility
    re.compile('\\b(?:spell\\s+fails\\s+and\\s+has\\s+no\\s+effect|spell\\s+is\\s+countered|interrupt\\s+(?:a|the)\\s+creature\\s+in\\s+the\\s+process\\s+of\\s+casting)\\b', re.I | re.S),  # counterspell
)

def has_defensive_effect(body: str) -> bool:
    return any(rule.search(body) for rule in DEFENCE_EFFECTS)

def classify(data):
    original = mechanics_text(data)
    body = clean(original)
    positive_hits = []
    for match in DAMAGE_ACTION.finditer(body):
        start=max(0,match.start()-30)
        prefix=body[start:match.end()]
        sentence=body[body.rfind('.',0,match.start())+1:match.end()]
        if DAMAGE_NEGATION.search(prefix) or re.search(r'\b(?:cannot|can.t|doesn.t|does not|not able to)\b',sentence,re.I): continue
        if re.search(r'\b(?:taking|takes?)\s+no\s+damage\b',match.group(0),re.I):continue
        # A spell that protects *you* from taking damage is not itself
        # damage-dealing; require an explicit inflicted-damage effect.
        if re.search(r'\b(?:you take|you suffer|when you take)\s+(?:\w+\s+){0,3}damage\b',prefix,re.I) and not re.search(r'\d+d\d+',match.group(0)):continue
        positive_hits.append(match)
    has_damage = bool(positive_hits or DAMAGE_ROLL.search(body))
    # Exclude text that only says "cannot regain hit points" (e.g. Chill Touch).
    positive_healing = False
    for match in HEAL.finditer(body):
        prefix = body[max(0,match.start()-38):match.end()]
        if NO_HEAL.search(prefix): continue
        positive_healing = True
    # Restoring life also belongs under Healing, although many resurrection
    # spells don't use the verb 'heal'.
    if not positive_healing and re.search(r'\b(?:returns? to life|brought back to life|resurrect(?:s|ed)?)\b',body,re.I):
        positive_healing = True
    if not positive_healing and re.search(r'\b(?:heal the target|cure wounds)\b',body,re.I):
        positive_healing = True

    methods = []
    if has_damage and ATTACK.search(body): methods.append('Attack Roll')
    if has_damage and SAVE.search(body): methods.append('Saving Throw')

    spell_statuses = set()
    for match in STATUS_MARK.finditer(original):
        text = re.sub(r'\s+',' ', match.group(1).strip()).casefold()
        canonical = status_alias.get(text)
        if not canonical: continue
        if canonical == 'Concentration':
            if INTERACT_CONCENTRATION.search(body): spell_statuses.add(canonical)
        else:
            spell_statuses.add(canonical)

    # Catch standard condition applications missed by the explicit annotation
    # pass. Only statuses that already have glossary entries are considered.
    for m in CORE_STATUS_APPLIED.finditer(body):
        status_name = m.group(0).split()[-1].casefold()
        if status_name in status_alias:
            spell_statuses.add(status_alias[status_name])

    types = []
    if has_damage: types.append('Damage Dealing')
    if positive_healing: types.append('Healing')
    if spell_statuses: types.append('Status Condition')
    # Utility includes all non-damaging, non-healing, non-status effects. A
    # multi-purpose spell can be given Utility as a manual override.
    if not types: types.append('Utility')
    # Defence overlaps with the existing types, including Utility.
    if has_defensive_effect(body): types.append('Defence')
    return {'types':types, 'damageMethods':methods, 'statuses':sorted(spell_statuses, key=str.casefold)}


def validate(record, key):
    valid_types = {'Damage Dealing','Healing','Utility','Status Condition','Defence'}
    valid_methods = {'Attack Roll','Saving Throw'}
    if not set(record['types']).issubset(valid_types): raise ValueError(f'{key}: unknown type')
    if not record['types']: raise ValueError(f'{key}: no type')
    if not set(record['damageMethods']).issubset(valid_methods): raise ValueError(f'{key}: unknown method')
    if not set(record['statuses']).issubset(statuses): raise ValueError(f'{key}: unknown status')
    if record['damageMethods'] and 'Damage Dealing' not in record['types']: raise ValueError(f'{key}: orphan damage method')
    if record['statuses'] and 'Status Condition' not in record['types']: raise ValueError(f'{key}: orphan status')


def main():
    overrides = json.loads(OVERRIDES.read_text()) if OVERRIDES.exists() else {}
    records = {}
    for level in LEVELS:
        for p in sorted((SPELLS/level).glob('*.json')):
            if p.name.startswith('_'):continue
            data = json.loads(p.read_text())
            if 'Name' not in data:continue
            key=f'{level}/{p.stem}'
            record=classify(data)
            for field,value in overrides.get(key,{}).items():
                if field == 'addTypes':
                    if not isinstance(value, list): raise ValueError(f'{key}: addTypes must be a list')
                    record['types'] = list(dict.fromkeys(record['types'] + value))
                elif field == 'removeTypes':
                    if not isinstance(value, list): raise ValueError(f'{key}: removeTypes must be a list')
                    record['types'] = [x for x in record['types'] if x not in value]
                else:
                    if field not in record: raise ValueError(f'{key}: unknown override {field}')
                    record[field]=value
            validate(record,key)
            records[key]=record
    if set(overrides) - set(records):raise ValueError('Unknown override spell keys: '+str(sorted(set(overrides)-set(records))))
    OUTPUT.write_text(json.dumps(records,indent=2,ensure_ascii=False)+'\n')
    count=collections.Counter()
    for r in records.values():
        count.update('type:'+v for v in r['types'])
        count.update('method:'+v for v in r['damageMethods'])
        count.update('status:'+v for v in r['statuses'])
    report={'spell_count':len(records),'counts':dict(sorted(count.items())),'overrides':len(overrides)}
    REPORT.write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n')
    print(f'Wrote {len(records)} spells to {OUTPUT.relative_to(ROOT)}')
    for name,n in sorted(count.items()):
        if name.startswith('type:') or name.startswith('method:'):print(name,n)
    print('active statuses:',len([x for x in count if x.startswith('status:')]))

if __name__=='__main__':main()
