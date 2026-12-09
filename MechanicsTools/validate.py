#!/usr/bin/env python3
"""Check schema, unique IDs, source links, routine feasibility and optional original archive.
Requires jsonschema. Run: python MechanicsTools/validate.py [--original original.zip]
"""
import argparse,collections,functools,json,pathlib,zipfile
import jsonschema
from migrate import ROOT, name, MULTI

def legal(r, by_id, score=lambda e:0):
 slots=[s for s in r['slots'] for _ in range(s['count'])]
 caps={}
 for s in slots:
  for c in s['choices']:
   e=by_id[c['effect_id']];id=e['id'];limits=[v for v in (c.get('max_uses'),e.get('max_uses_per_turn')) if v is not None]
   if limits:caps[id]=min([caps.get(id,20)]+limits)
 keys=sorted(caps);idx={id:i for i,id in enumerate(keys)}
 @functools.lru_cache(None)
 def walk(i,used):
  if i==len(slots):return (0,0,())
  best=None
  for c in slots[i]['choices']:
   id=c['effect_id'];n=idx.get(id);next=used
   if n is not None:
    if used[n]>=caps[id]:continue
    next=used[:n]+(used[n]+1,)+used[n+1:]
   rest=walk(i+1,next)
   if rest is None:continue
   e=by_id[id];candidate=(score(e)+rest[0],int(e['attack_roll'])+rest[1],(id,)+rest[2])
   if best is None or candidate[:2]>best[:2]:best=candidate
  return best
 return walk(0,(0,)*len(keys))

def main():
 p=argparse.ArgumentParser();p.add_argument('--original',type=pathlib.Path);args=p.parse_args()
 schema=json.loads((pathlib.Path(__file__).parent/'mechanics.schema.json').read_text());validator=jsonschema.Draft202012Validator(schema)
 counts=collections.Counter();errors=[];examples={};archive=zipfile.ZipFile(args.original) if args.original else None
 files=sorted((ROOT/'wwwroot/data/monster').glob('CR*/*.json'))
 for f in files:
  d=json.loads(f.read_text());counts['files']+=1
  for b in d['Stat Blocks']:
   counts['stat_blocks']+=1;label=b['title'];m=b.get('mechanics');
   if m is None:errors.append(f'{label}: missing metadata');continue
   for err in validator.iter_errors(m):errors.append(f'{label}: {err.message}')
   by_id={e['id']:e for e in m['effects']};counts['effects']+=len(by_id)
   if len(by_id)!=len(m['effects']):errors.append(f'{label}: duplicate IDs')
   for e in m['effects']:
    try:
     source=b
     for part in e['source_path']:
      if part=='bullets':raise ValueError('bullet used as separate effect')
      source=source[part]
     if name(source)!=e['name'].split(' / ')[-1]:raise ValueError('name does not match path')
    except (KeyError,IndexError,TypeError,ValueError) as err:errors.append(f'{label}: {e["id"]}: {err}')
   multi=next((x for x in b['actions'] if MULTI.match(name(x))),None)
   if m['routine_status']!='manual' and m['multiattack_source']!=(multi.get('description','') if multi else None):errors.append(f'{label}: source changed; remigrate or review')
   if m['routine_status']=='needs_review':
    if m['routines']:errors.append(f'{label}: unresolved routine should be empty')
    counts['needs_review']+=1
   else:
    if not m['routines']:errors.append(f'{label}: no routine')
    for r in m['routines']:
     counts['routine_alternatives']+=1
     try:
      assert sum(s['count'] for s in r['slots'])<=20
      for s in r['slots']:
       ids=[c['effect_id'] for c in s['choices']];assert len(ids)==len(set(ids))
       assert all(by_id[i]['section']=='Action' or (by_id[i]['section']=='Trait' and by_id[i].get('routine_spellcasting') and not by_id[i]['attack_roll']) for i in ids)
      assert legal(r,by_id) is not None
     except (KeyError,AssertionError):errors.append(f'{label}: invalid or impossible routine')
    counts['structured']+=1
   if label in ('Family Sentinel','Family Gunner','False Luxus','DGR-018 - TRISHULA','DGR 107 - KHAGAN','Galadandé'):
    examples[label]=(m,by_id)
   if archive:b.pop('mechanics',None)
  if archive:
   old=json.loads(archive.read('Royal Treasury/'+str(f.relative_to(ROOT))))
   if d!=old:errors.append(str(f.relative_to(ROOT))+': non-mechanics content changed')
   else:counts['original_files_unchanged']+=1
 def expect(label,prefer,names):
  m,by_id=examples[label];solutions=[legal(r,by_id,lambda e:10 if e['name']==prefer else 0) for r in m['routines']];solution=max(solutions,key=lambda s:s[:2]);actual=[by_id[i]['name'] for i in solution[2]]
  if actual!=names:errors.append(f'{label}: expected {names}, got {actual}')
  else:counts['routine_regressions_passed']+=1
 expect('Family Sentinel','Gunblade (Trigger)',['Gunblade','Gunblade','Shield Bash'])
 expect('Family Gunner','Scoped Rifle',['Scoped Rifle','Scoped Rifle'])
 expect('Family Gunner','Revolver',['Revolver','Shortsword'])
 expect('False Luxus','Solopsist Revolver',['Solopsist Rapier','Solopsist Revolver','Solopsist Revolver'])
 expect('DGR 107 - KHAGAN','Eidorocket Salvo',['Slam','Slam','Eidorocket Salvo'])
 expect('Galadandé','Radiant Spear',['Radiant Spear','Radiant Spear'])
 m,by_id=examples['DGR-018 - TRISHULA'];solution=legal(m['routines'][0],by_id,lambda e:10 if e['name'].startswith('3rd') else 0)
 if len(set(solution[2]))!=2 or solution[0]!=10:errors.append('TRISHULA distinct-use cap failed')
 else:counts['routine_regressions_passed']+=1
 print(json.dumps({'counts':dict(counts),'errors':errors},indent=2));return bool(errors)
if __name__=='__main__':raise SystemExit(main())
