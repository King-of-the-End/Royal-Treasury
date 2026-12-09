using System.Text.RegularExpressions;

namespace Website_of_Everything.Services;

// Reviewed baseline routines for nonstandard descriptions in the bundled bestiary.
// Entries are keyed by the stat-block title and exact Multiattack description.
// A changed description falls back to the general parser. Each alternative is scored live.
internal static class MonsterPoiseRoutineOverrides
{
    private static readonly Dictionary<string, string> Routines = new(StringComparer.Ordinal)
    {
        ["Kaijou Jurrider\nThe kaijou makes two poison shortspear attacks. It carries eight of these shortspears."] = "2*Flintash Shortspear", // Kaijou Jurrider
        ["Ciralakar\nCiralakar makes three Jasper Slam attacks or two Splinter Arrow attacks."] = "3*Jasper Bark Strike|2*Splinter Arrow", // Ciralakar
        ["Pause Walder Troll\nThe walder makes two Brambling Strikes."] = "2*Bramble Strike", // Pause Walder Troll
        ["Conveyant Shell\nThe construct makes two attacks, choosing between its Blade Chain and Glass Claw for each. The first of these attacks has advantage."] = "2*Bladed Chain/Glass Claw", // Conveyant Shell
        ["Land Icon\nThe icon makes a Bite attack and two Claw attacks."] = "1*Bite;2*Claws", // Land Icon
        ["Sukoshin (Nine Tails)\nThe yokai makes three attacks: one with its Bite and two with its Claws. It may cast a spell with a casting time of 1 action or use Screaming Step in place of its Bite attack."] = "1*Bite;2*Nails", // Sukoshin (Nine Tails)
        ["Heraclicean\nThe deva makes two weapon attacks, one of which it can replace with its Fist of Judgement."] = "2*@weapon!First of Judgement|1*@weapon!First of Judgement;1*First of Judgement", // Heraclicean
        ["Heraclicean Ascendant\nThe deva makes three weapon attacks, one of which it can replace with its Fist of Judgement or casting a spell using its Innate Spellcasting."] = "3*@weapon!Fist of Judgement|2*@weapon!Fist of Judgement;1*Fist of Judgement", // Heraclicean Ascendant
        ["Blue Surging Hunter\nThe fiend makes two Bladed Greatbow attacks (choosing between melee or ranged), then makes one Bite attack. It can replace its Bite with its Stunning Surge."] = "2*Bladed Greatbow.*;1*Bite", // Blue Surging Hunter
        ["Family Sentinel\nThe sentinel makes three attacks: two with its Gunblade and one Shield Bash."] = "2*Gunblade;1*Shield Bash", // Family Sentinel
        ["Dead Hand Assassin\nThe assassin makes three attacks with its Gunlance. It can replace one of those attacks with either its Dead Hand or with casting one spell using Innate Spellcasting."] = "3*Gunlance|2*Gunlance;1*Dead Hand", // Dead Hand Assassin
        ["Family Gunner\nThe gunner makes two attacks, either making two with its scoped rifle, or making one each with their revolver and shortsword."] = "2*Scoped Rifle|1*Revolver;1*Shortsword", // Family Gunner
        ["Elite Marksman\nThe marksman makes three attacks with its Shortsword or Revolver, or two with its Scoped Rifle."] = "3*Shortsword/Revolver|2*Scoped Rifle", // Elite Marksman
        ["Marksman\nThe marksman makes two attacks with its Shortsword or Revolver."] = "2*Shortsword/Revolver", // Marksman
        ["DGR 107 - KHAGAN\nThe DGR makes three attacks: two with its Slam, and one with its Laser Stinger or Eidorocket Salvo."] = "2*Slam;1*Laser Stinger/Eidorocket Salvo", // DGR 107 - KHAGAN
        ["False Harros\nThe false Eidolon chooses one of two options when attacking:\n• It makes four weapon attacks, choosing between its Solopsist Halberd and Necroflash Javelin.\n• It makes one Bite Attack and two Claw attacks."] = "4*Solopsist Halberd/Necroflash Javelin|1*Mythic Action: Bite;2*Mythic Action: Claw", // False Harros
        ["Aspect of Harros\nIn his humanoid form, Harros makes three weapon attacks. In his beast form, he makes one Bite and two Claw attacks, then uses his Frightful Aura."] = "3*Germanicus (Greataxe, Humanoid Form Only)|1*Bite (Beast Form Only);2*Claw (Beast Form Only)", // Aspect of Harros
        ["False Vestias\nThe false Eidolon uses its Solopsist Whip or Dread Lightning twice, then casts a spell with a casting time of one action."] = "2*Solopsist Whip/Dread Lightning", // False Vestias
        ["Cosmic Mainspring\nThe elemental uses its Crystalline Strike three times, its Crystal Missile twice, or each once. If its Mythic Awakening has activated, it can use its Crystalline Strike twice and Crystal Missile twice."] = "3*Crystalline Strike|2*Crystal Missile|1*Crystalline Strike;1*Crystal Missile", // Cosmic Mainspring
        ["Red Ignatos\nThe fiend attacks once each with its Morningstar and its Claws, or makes two attacks with its Burning Shortbow."] = "1*Morningstar;1*Claw|2*Burning Shortbow", // Red Ignatos
        ["Galadandé\nGaladandé makes two Hoof attacks then one Citrine Horn attack, or makes two Radiant Spear attacks."] = "2*Hoof;1*Citrine Horn|2*Radiant Spear", // Galadandé
        ["Kaijou Guardian\nThe kaijou makes two Greatclub attacks, or two Hurl Rock attacks. It then attacks once with its Thagomizer."] = "2*Greatclub;1*Thagomizer|2*Hurl Rock;1*Thagomizer", // Kaijou Guardian
        ["Orbis Mahoraga\nOrbis Mahoraga either makes one Bite attack and uses Constrict, or it makes three Zircon Claw attacks."] = "1*Bite;1*Constrict|3*Zircon Claw", // Orbis Mahoraga
        ["Evolutionary\nThe elemental uses its Unreasoning Slice three times, or uses it once and uses its Potentiality Beam."] = "3*Unreasoning Slice|1*Unreasoning Slice;1*Potentiality Beam", // Evolutionary
        ["DGR-030 - KAIKAVUS\nThe DGR makes two Slam attacks or uses its Mounted Revolver once. If it rolls a d20 result of 20 on any of its Slam attack rolls, it can immediately use its Anchor Reign as part of the same Multiattack."] = "2*Slam|1*Mounted Revolver", // DGR-030 - KAIKAVUS
        ["Aspect of Mortuous\nMortuous uses his Slam three times, then one of the following options: Champion’s Lance once; War Javelin once; Mortuous casts a spell with a casting time of 1 action."] = "3*Slam;1*Champion’s Lance/War Javelin", // Aspect of Mortuous
        ["Donyokarasu Daiyokai\nThe yokai makes two attacks with its Talons, then one with either its Beak or Feather Blade Armament."] = "2*Talons;1*Beak (Yokai Form Only)|2*Talons;1*Feather Blade Armament (Humanoid Form Only)", // Donyokarasu Daiyokai
        ["Inushi Daiyokai\nThe yokai makes two Claw attacks, then one Bite or Wolf Fang Spear attack."] = "2*Claws;1*Bite (Yokai Form Only)|2*Claws;1*Wolf Fang Spear (Humanoid Form Only)", // Inushi Daiyokai
        ["Erd Ethnia\nErd Ethnia makes three attacks: one with its Bite then two with its Meteorite Claws."] = "1*Bite;2*Meteorite Claw", // Erd Ethnia
        ["Spellborne Cleric\nThe cleric makes one weapon attack, then either casts a spell with a casting time of 1 action/1 bonus action, or makes a second weapon attack."] = "2*@weapon", // Spellborne Cleric
        ["Lycanvam Mass\nThe mass makes up to five Absorbing Tendril attacks, no more than two of which can be against the same target. It can also, instead, use its Overextended Grasp, then makes two Absorbing Tendril attacks."] = "5*Absorbing Tendril|1*Overextended Grasp;2*Absorbing Tendril", // Lycanvam Mass
        ["Collective Tribune\nThe tribune attacks three times with its Thesite Psychogauntlets, up to two of which can be replaced with using the Dark Road Selection once each. It cannot target the same creature twice in the same turn with Dark Road Selection."] = "3*Thesite Psychogauntlets|2*Thesite Psychogauntlets;1*Dark Road Selection|1*Thesite Psychogauntlets;2*Dark Road Selection", // Collective Tribune
        ["False Luxus\nThe yokai makes three weapon attacks, which must include one Solopsist Rapier and one Solopsist Revolver attack."] = "1*Solopsist Rapier;1*Solopsist Revolver;1*@weapon", // False Luxus
        ["Frame Killer\nThe frame killer makes three weapon attacks, one of which can be its Latch Bolt."] = "3*@weapon!Latch Bolt|2*@weapon!Latch Bolt;1*Latch Bolt", // Frame Killer
        ["Imperator\nThe framebilt makes three weapon attacks, up to two of which it can replace with a Repulsion Field Marker."] = "3*@weapon!Repulsion Field Marker|2*@weapon!Repulsion Field Marker;1*Repulsion Field Marker|1*@weapon!Repulsion Field Marker;2*Repulsion Field Marker", // Imperator
        ["Wall Buster\nThe framebilt makes three weapon attacks, one of which can be replaced with its Anchoring Hammer."] = "3*@weapon!Anchoring Hammer|2*@weapon!Anchoring Hammer;1*Anchoring Hammer", // Wall Buster
        ["Word Archon\nThe archon makes three weapon attacks, each of which can be replaced with its Word of Harm if it wishes."] = "3*@weapon!Word of Harm|2*@weapon!Word of Harm;1*Word of Harm|1*@weapon!Word of Harm;2*Word of Harm|3*Word of Harm", // Word Archon
        ["Fuilbhiast\nThe demon makes three weapon attacks, each of which it can replace with its Sanguine Manipulation. It cannot target the same creature with Sanguine Manipulation more than once as part of this action."] = "3*@weapon!Sanguine Manipulation|2*@weapon!Sanguine Manipulation;1*Sanguine Manipulation|1*@weapon!Sanguine Manipulation;2*Sanguine Manipulation|3*Sanguine Manipulation", // Fuilbhiast
        ["Void Majinn\nThe majinn may make three weapon attacks (or freely replace each with a use of Cosmic Delusion). It may replace two of those attacks with casting a spell with a casting time of 1 action using its Innate Spellcasting or its Summon Astral Elemental."] = "3*@weapon!Cosmic Delusion|2*@weapon!Cosmic Delusion;1*Cosmic Delusion|1*@weapon!Cosmic Delusion;2*Cosmic Delusion|3*Cosmic Delusion", // Void Majinn
        ["Aspect of Destimus\nDestimus makes two weapon attacks. They can replace either of those attacks with a use of their Hook Line."] = "2*@weapon!Hook Line|1*@weapon!Hook Line;1*Hook Line", // Aspect of Destimus
        ["Stained Knifehand\nThe knifehand makes two weapon attacks. They can replace one of those attacks with their Grapple and Hurl if they wish to."] = "2*@weapon!Grapple and Hurl|1*@weapon!Grapple and Hurl;1*Grapple and Hurl", // Stained Knifehand
        ["DGR 109 - VISCOUNT\nThe DGR makes two Eidopyre Chain attacks, one of which it can exchange with a use of its Micromissile Darts."] = "2*Eidopyre Chain|1*Eidopyre Chain;1*Micromissile Darts", // DGR 109 - VISCOUNT
        ["Kijoni-Aishi\nThe yokai makes three Ravenous Claw attacks, one of which it can replace with its Soul Meld."] = "3*Ravenous Claw|2*Ravenous Claw;1*Soul Meld", // Kijoni-Aishi
        ["White Absent Presence\nThe fiend makes one Bite attack and two Claw attacks. It can replace its Bite attack with its Frost Touch."] = "1*Bite;2*Claw|1*Frost Touch;2*Claw", // White Absent Presence
        ["Aspect of Scorn\nScorn uses its Bloody Rend twice and its Gore once. It can replace its Gore with taking the Dash action."] = "2*Bloody Rend;1*Gore", // Aspect of Scorn
        ["Aspect of Ivsil\nIvsil makes one Bite and four Claw attacks. It can also replace its Bite with a use of Grand Wingbeat."] = "1*Bite;4*Claw", // Aspect of Ivsil
        ["Aspect of Aymere\nAymere makes three weapon attacks: one with his Horns, and two with his Scythe of Bright Harvest. He can replace his Horn attack with using Entangle."] = "1*Horns;2*Scythe of Bright Harvest", // Aspect of Aymere
        ["Aspect of Lyric\nLyric makes two Sibilant Rapier attacks, and uses her Devastating Whisper or Whip of Harsh Melodies once. She can replace both of her weapon attacks with casting a spell that has a casting time of 1 action through her Innate Spellcasting."] = "2*Sibilant Rapier;1*Devastating Whisper", // Aspect of Lyric
        ["Angel of Gotham\nThe angel makes two Negative Energy Blade attacks, using either its Death Painting or Standing Necrosis."] = "2*Negative Energy Blade", // Angel of Gotham
        ["Kitsune\nKitsune makes two Claw attacks, then a third with her Nine-Branch Uchigatana if it is available."] = "2*Claw", // Kitsune
        ["Death Saint\nThe death saint makes two weapon attacks, then can make additional weapon attacks by spending 2 focus points each to do so. They may also spend 3 focus points to cast a spell with a casting time of 1 action using Innate Spellcasting."] = "2*@weapon", // Death Saint
        ["Ashen Consort\nThe elf makes two weapon attacks, and if one of them was made with their Separating Twinblade it can attack with its Separating Twinblade again as a bonus action."] = "2*@weapon", // Ashen Consort
        ["Family Crowdmask\nThe crowdmask makes two weapon attacks. If both are Twinblade attacks and both hit, the crowdmask can make one additional Twinblade attack."] = "2*@weapon", // Family Crowdmask
        ["Yuamorian Bird\nThe fiend makes two weapon attacks: if one hits, it can replace the other with its Whip-By action."] = "2*@weapon!Whip-By", // Yuamorian Bird
        ["Baleful Yokukiryo\nIf it’s available, the yokai uses its Battering Scream, then makes four attacks with its Blood Blade."] = "4*Blood Blade", // Baleful Yokukiryo
        ["Kaijou War Chief\nThe kaijou uses its Primal Fear, then makes three melee weapon attacks or uses Thunder Bark."] = "1*Primal Fear;3*@melee|1*Primal Fear", // Kaijou War Chief
        ["Archlust Fiend\nThe fiend makes two attacks, each with their Claws or Arcane Daggers. They then use their Lustburning Whip, Specious Charm, or Draining Kiss."] = "2*Claw/Arcane Dagger;1*Lustburning Whip/Specious Charm/Draining Kiss", // Archlust Fiend
        ["Gorgon\nThe Gorgon makes two Claw attacks, then uses their Eye of Stoneculling or Tail once."] = "2*Claw;1*Eye of Stoneculling/Tail (True Form Only)", // Gorgon
        ["Outer Titan Worldbreaker\nThe titan makes two Claw attacks, then uses its Annihilation Burst or its Bite attack."] = "2*Claw;1*Annihilation Burst/Bite", // Outer Titan Worldbreaker
        ["Yokukiryo\nThe yokai uses its Grim Fixation, Longing Gaze, or Overreaching Grasp, then makes two weapon attacks."] = "1*Grim Fixation/Longing Gaze/Overreaching Grasp;2*@weapon", // Yokukiryo
        ["Virjiro\nThe virjiro uses its Alien Ray or Burden Ray, then makes two Limb Strike attacks."] = "1*Alien Ray/Burden Ray;2*Limb Strike", // Virjiro
        ["Dead Eye Infiltrator\nThe infiltrator makes two weapon attacks, then uses its Pestis Eye or casts a spell using Innate Spellcasting."] = "2*@weapon!Pestis Eye;1*Pestis Eye", // Dead Eye Infiltrator
        ["Aspect of Lussuria\nLussuria makes two Rosevine Glaive attacks, then uses her Bombastic Charm, Sensuous Drain, or casts a spell using Innate Spellcasting with a casting time of 1 action."] = "2*Rosevine Glaive;1*Bombastic Charm/Sensuous Drain", // Aspect of Lussuria
        ["Decay’s Equerry\nThe equerry makes two attacks with their Gravescythe, then either uses their Necrotic Pulse, Command Undead, or casts a spell using their Innate Spellcasting."] = "2*Gravescythe;1*Necrotic Pulse/Command Undead", // Decay’s Equerry
        ["Spellborn Horncrown\nThe paladin makes two weapon attacks, then uses one of the following: it casts a spell with a casting time of 1 action, uses its Seal of the Fiend Empress, or uses its Torment."] = "2*@weapon!Torment;1*Torment", // Spellborn Horncrown
        ["Dead Word Herecaster\nThe herecaster makes one weapon attack, then either casts a spell, uses a Word of Power, or uses their Voice of Subjugation."] = "1*@weapon;1*Word of Power/Voice of Subjugation", // Dead Word Herecaster
        ["False Arc Valinn\nThe yokai makes two attacks, choosing between its Solopsist Twinblade and Solopsist Arcbow. It can replace one of these attacks with Dominate Technology."] = "2*Solopsist Twinblade/Solopsist Arcbow|1*Solopsist Twinblade/Solopsist Arcbow;1*Dominate Technology", // False Arc Valinn
        ["Crimson Butterfly\nThe spirit uses its Frightful Gaze, then makes two attacks."] = "1*Fearful Gaze;2*@any", // Crimson Butterfly
        ["Aspect of Hightrankul\nHightrankul makes three attacks with its Phantom Hands, and if it has used its Machinations Unfold in the last hour, it attacks once with its Black Paper Knife."] = "3*Phantom Hands", // Aspect of Hightrankul
        ["Kyuubi, the First Sword Saint\nKyuubi makes three weapon attacks. She can replace the third and final attack with her Perfect Strike, if it is available."] = "3*@weapon", // Kyuubi, the First Sword Saint
        ["Aspect of Arc Valinn\nArc Valinn makes three attacks with Galaxium. Two of these attacks can be replaced with one use of Warp Frequenshot if it is available."] = "3*Galaxium (Blade or Arcbow)", // Aspect of Arc Valinn
        ["Exolunar Arcanist\nThe arcanist makes three Cosmic Burst attacks, or makes one Cosmic Burst attack and casts one spell with a casting time of 1 action using its Spellcasting trait."] = "3*Cosmic Burst|1*Cosmic Burst", // Exolunar Arcanist
        ["Underloft Hiker\nThe construct uses its Strike twice or its Force Shatter once."] = "2*Strike|1*Force Shatter", // Underloft Hiker
        ["Rubblespawn\nThe elemental uses its Gemstone Piercer twice or its Energy Bolt once."] = "2*Gemstone Piercer|1*Energy Bolt", // Rubblespawn
        ["Aesanima\nAesanima makes four Apatite Strikes or uses its Eidolic Missile Pod twice."] = "4*Apatite Strike|2*Eidolic Missile Pod", // Aesanima
        ["DGR 103 - KAISER\nThe DGR uses Commanding Calculation once, then makes two weapon attacks."] = "1*Commanding Calculation;2*@weapon", // DGR 103 - KAISER
        ["EXO-07 - JUDGEMENT\nThe construct uses its Charge, then uses its Macro Bolt Spam twice."] = "1*Charge;2*Macro Bolt Spam", // EXO-07 - JUDGEMENT
        ["Aspect of Tithiss\nTithiss makes one attack each with their Floral Vine Strike and Arm of Arrestment. It can replace one of those attacks with casting a spell with a casting time of 1 action using their Innate Spellcasting."] = "1*Floral Vine Strike;1*Arm of Arrestment", // Aspect of Tithiss
        ["Lumite Vanguard\nThe lumite uses its Pincers and Ravage once each."] = "1*Pincers;1*Ravage", // Lumite Vanguard
        ["Outer Titan, Dustwalker\nThe titan uses its Horn and Poison Claw once each."] = "1*Horn;1*Poison Claw", // Outer Titan, Dustwalker
        ["Dark Energy Elemental, Ancient\nThe elemental uses its Draining Sludge and Slam once each."] = "1*Draining Sludge;1*Slam", // Dark Energy Elemental, Ancient
        ["Dark Energy Elemental, Greater\nThe elemental uses its Draining Sludge and Slam once each."] = "1*Draining Sludge;1*Slam", // Dark Energy Elemental, Greater
        ["DGR-019 - SAGITTA [ALT-S]\nThe DGR uses its Eidoshield Bash and its DGR Lance once each."] = "1*Eidoshield Bash;1*DGR Lance", // DGR-019 - SAGITTA [ALT-S]
        ["Mecite Goliath\nThe goliath uses its Psychic Burst then attacks once each with its Tail Blade and Psychic Glaive."] = "1*Psychic Burst;1*Tail Blade;1*Psychic Glaive", // Mecite Goliath
        ["Vetris Demoknight\nThe fiend makes attacks twice: once with its Slam, and once with its Fiendish Straight Sword."] = "1*Slam;1*Fiendish Straight Sword", // Vetris Demoknight
        ["Lumite Queen\nThe lumite attacks once with its Horn and twice with its Piercing Appendage."] = "1*Horn;2*Piercing Appendage", // Lumite Queen
        ["Echo of Ambition\nThe echo makes attacks twice with its Devil Blade and once with its Plasma Tail."] = "2*Devil Blade (+2 Longsword);1*Plasma Tail", // Echo of Ambition
        ["False Aymere\nThe false Eidolon makes five weapon attacks: one with its Horns, and four with its Oaken Claws."] = "1*Horns;4*Oaken Claws", // False Aymere
        ["Aspect of Meirlach\nMeirlach makes two attacks with their Ephemeral Katana, and two with their Ephemeral Wakizashi. These attacks ignore damage resistances and Damage Thresholds."] = "2*Ephemeral Katana;2*Ephemeral Wakizashi", // Aspect of Meirlach
        ["Giant Capybara\nThe capybara makes three attacks: one with its Bite, and two Claw Strikes."] = "1*Bite;2*Claw Strike", // Giant Capybara
        ["Hadoscrambler\nThe capybara makes three attacks: one with its Bite, and two Claw Strikes."] = "1*Bite;2*Claw Strikes", // Hadoscrambler
        ["Aqualline Drake\nThe elemental makes three attacks: one each with its Freezing Jaw, Ice Claw, and Jagged Tendrils."] = "1*Freezing Jaw;1*Ice Claw;1*Jagged Tendrils", // Aqualline Drake
        ["Green Raptor Scout\nThe fiend makes one attack each with its Toxic Bite and its Stinger."] = "1*Toxic Bite;1*Stinger", // Green Raptor Scout
        ["DGR-018 - TRISHULA\nThe DGR uses two of its Routine actions, as below. It cannot use the same action twice as part of the same Multiaction."] = "0*", // DGR-018 - TRISHULA
    };

    internal static MonsterPoiseCatalog.AttackPlan? Resolve(string title, string description,
        List<MonsterPoiseCatalog.Effect> primary, Func<MonsterPoiseCatalog.Effect, double> gain)
    {
        if (!Routines.TryGetValue(title.Trim() + "\n" + description.Trim(), out var spec)) return null;
        var plans = new List<List<MonsterPoiseCatalog.Effect>>();
        foreach (var alternative in spec.Split('|'))
        {
            var plan = new List<MonsterPoiseCatalog.Effect>();
            foreach (var slot in alternative.Split(';'))
            {
                var pair = slot.Split('*', 2);
                int count = int.Parse(pair[0]);
                if (count == 0) continue;
                var names = pair[1].Split('/');
                var candidates = new List<MonsterPoiseCatalog.Effect>();
                foreach (var name in names)
                {
                    if (name.StartsWith('@'))
                    {
                        var terms = name.Split('!');
                        var pool = primary.Where(e => !Regex.IsMatch(e.Name, @"\b(?:Recharge|Mythic|\d+\s*/\s*(?:Day|Rest|Week|Turn))\b", RegexOptions.IgnoreCase));
                        if (terms.Length > 1) pool = pool.Where(e => !terms.Skip(1).Contains(e.Name, StringComparer.OrdinalIgnoreCase));
                        if (terms[0] != "@any") pool = pool.Where(e => !Regex.IsMatch(e.Text, @"\b(?:melee|ranged)\s+spell\s+attack\b", RegexOptions.IgnoreCase));
                        if (terms[0] == "@melee") pool = pool.Where(e => Regex.IsMatch(e.Text, @"\bmelee\b[^.!?]{0,45}\battack\b", RegexOptions.IgnoreCase));
                        if (terms[0] == "@ranged") pool = pool.Where(e => Regex.IsMatch(e.Text, @"\branged\b[^.!?]{0,45}\battack\b", RegexOptions.IgnoreCase));
                        candidates.AddRange(pool);
                    }
                    else candidates.AddRange(primary.Where(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
                }
                // Save-only actions occupy an action slot but add no attack rolls.
                int remaining = count;
                foreach (var candidate in candidates.Distinct().OrderByDescending(gain))
                {
                    int used = plan.Count(e => e == candidate);
                    // Only discretionary slots need a cap check; fixed slots are explicit in the source.
                    int room = names.Any(n => n.StartsWith('@')) || names.Length > 1
                        ? Math.Min(remaining, Math.Max(0, MonsterPoiseCatalog.Limit(description, candidate, 10) - used))
                        : remaining;
                    if (room > 0) plan.AddRange(Enumerable.Repeat(candidate, room));
                    remaining -= room;
                    if (remaining == 0) break;
                }
            }
            plans.Add(plan);
        }
        var selected = plans.OrderByDescending(p => p.Sum(gain)).ThenByDescending(p => p.Count).First();
        return new(selected.Take(10).ToList(), selected.Count > 10 ? "Multiattack exceeds the ten-attack calculator limit." : null);
    }
}
