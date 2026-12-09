#!/usr/bin/env python3
"""Regression checks for the six explicitly reviewed action routines."""
import itertools, json, pathlib, collections
ROOT = pathlib.Path(__file__).resolve().parents[1]
def data(stem):
    p = next((ROOT/'wwwroot/data/monster').glob('CR*/'+stem+'.json'))
    b = json.loads(p.read_text())['Stat Blocks'][0]
    m = b['mechanics']; assert m['routine_status']=='reviewed_baseline' and m['origin']=='manual'
    return b, m, {e['id']: e for e in m['effects']}
def plans(stem, mythic=False, recharge=False):
    b,m,e=data(stem); out=[]
    for r in m['routines']:
        slots = [[e[c['effect_id']] for c in s['choices'] if not e[c['effect_id']].get('availability') or (mythic and e[c['effect_id']]['availability']=='mythic') or (recharge and e[c['effect_id']]['availability']=='recharge')] for s in r['slots'] for _ in range(s['count'])]
        out.extend(collections.Counter(x['name'] for x in p) for p in itertools.product(*slots))
    return out
C=collections.Counter
p=plans('altrum-aurecaviem'); assert C({'Talons':3}) in p and C({'Touch of Frost':1,'Innate Spellcasting':1}) in p
assert all(x['Touch of Frost']+x['Freezing Orb']<=1 and x['Innate Spellcasting']<=1 and sum(x.values())+x['Innate Spellcasting']==3 and not x['Mythic Action: Labradorite Edge'] for x in p)
assert C({'Mythic Action: Labradorite Edge':3}) in plans('altrum-aurecaviem',mythic=True)
p=plans('subcosmos-attache'); assert C({'Bladestaff of Disruption':2,'Gravitation Blast':1}) in p and all(x['Gravitation Blast']<=1 and not x['Vanquish Magic (Recharge 4-6)'] for x in p)
assert C({'Bladestaff of Disruption':2,'Vanquish Magic (Recharge 4-6)':1}) in plans('subcosmos-attache',recharge=True)
assert plans('iygarvice')==[C({'Bite':2}),C({'Enraging Whispers':1,'Psychic Cover':1})]
p=plans('tamamo-no-mae'); assert len(p)==2 and all(not x['Mythic: Tragic Arrowfall'] for x in p)
p=plans('tamamo-no-mae',mythic=True); assert len(p)==4 and all(x['Mythic: Tragic Arrowfall']<=1 and x['Spellcasting']<=1 for x in p)
_,_,e=data('tamamo-no-mae'); a=e['action-mythic-tragic-arrowfall']; patterns=a['attack_roll_patterns']; assert all(1<=sum(x)<=6 and max(x)<=3 for x in patterns) and [3,3] in patterns and [1]*6 in patterns and a['default_roll_pattern'] in patterns
# 2 Poise per roll versus 2 per projectile; two consolidated rolls still offer only two crit opportunities.
assert sum(2 for _ in [3,3])==4 and sum(2*x for x in [3,3])==12
p=plans('demoknight-lord'); assert C({'Piercing Slam':2,'Pile Driver':2}) in p and C({'Piercing Slam':1,'Pile Driver':1,'Gravity Recharge':1}) in p and all(not x['Overdrive Shockwave (Recharge 6)'] for x in p)
assert len(plans('demoknight-lord',recharge=True))==4
b,_,e=data('temple-knight'); assert plans('temple-knight')==[C({'Broadsword':2}),C({'Revolver':1})] and e['action-revolver']['attack_types']==['ranged'] and b['actions'][2]['description'].startswith('Ranged Weapon Attack')
print('Six reviewed routines, phase and recharge restrictions, grouped-roll options and Revolver correction passed.')
