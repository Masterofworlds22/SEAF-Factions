using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SEAFHD2.Factions
{
    // Each faction has its own selection table. No global weapon/apparel tags are enabled.
    public sealed class IssueDef : Def
    {
        public ThingDef uniform, pack;
        public ArmorPatternDef armorPattern;
        public List<IssueChoice> helmets, weapons;
    }

    // One pattern per faction. Civilian and political roles have no pattern.
    public sealed class ArmorPatternDef : Def
    {
        public ThingDef lightUniform, heavyUniform, heavyHelmet;
        public string cycle, early, middle;

        // Use the budget Core supplied to this raid. Settlements and standalone
        // generation retain the normal equipment mix regardless of their size.
        internal string SelectCycle(float? points) =>
            points < 800f ? early : points < 1500f ? middle : cycle;

        internal char Draw(IssueGroup.Batch batch, Pawn pawn)
        {
            // Generating a pawn can generate other pawns too. Only advance the
            // rotation when Core has added a military pawn to the actual group.
            var groups=PawnGroupKindWorker.pawnsBeingGeneratedNow;
            var sequence=SelectCycle(batch?.raidPoints);
            if (batch==null || groups.Count==0) return sequence[Rand.Range(0,sequence.Length)];
            var roster=groups[groups.Count-1];
            if (batch.armorSlot<0) batch.armorSlot=Rand.Range(0,sequence.Length);
            while (batch.processed<roster.Count)
                if (batch.military.Contains(roster[batch.processed++]))
                    batch.armorSlot=(batch.armorSlot+1)%sequence.Length;
            batch.military.Add(pawn);
            return sequence[batch.armorSlot];
        }
    }

    // These rules apply only to a newly issued primary. There is no hook on
    // manufacture, trade, ordinary equip, looting or save loading.
    public sealed class WeaponCodingDef : Def
    {
        public List<ThingDef> weapons;
        public int seaf, freeEarth;

        internal static int Percent(ThingDef weapon,string faction)
        {
            if (weapon==null || !weapon.IsRangedWeapon) return 0;
            foreach(var rule in DefDatabase<WeaponCodingDef>.AllDefsListForReading)
                if (rule.weapons.Contains(weapon))
                    return faction==CivilWar.Loyalist ? rule.seaf :
                           faction==CivilWar.Rebel ? rule.freeEarth : 0;
            return 0;
        }

        internal static void Apply(Pawn pawn, ThingWithComps item)
        {
            if (pawn.Name==null || pawn.equipment?.Primary!=item) return;
            int percent=Percent(item.def,pawn.Faction?.def.defName);
            if (percent==0) return;
            var comp=item.TryGetComp<CompBiocodable>();
            if (comp==null || comp.Biocoded || !comp.Biocodable) return;
            // Use a separate draw for this physical item without advancing the
            // stream that selects the next pawn, weapon or armor pattern.
            int seed=Gen.HashCombineInt(pawn.thingIDNumber,item.thingIDNumber);
            if (Rand.ChanceSeeded(percent/100f,seed)) comp.CodeFor(pawn);
        }
    }

    public sealed class IssueChoice
    {
        public ThingDef item;
        public int weight, magazines;
    }

    [HarmonyPatch(typeof(PawnGroupKindWorker), "GeneratePawns",
        new[] { typeof(PawnGroupMakerParms), typeof(PawnGroupMaker), typeof(bool) })]
    internal static class IssueGroup
    {
        internal sealed class Batch
        {
            public Faction owner;
            public string kind;
            public float? raidPoints;
            public int fighters;
            public int armorSlot=-1, processed;
            public readonly HashSet<Pawn> military=new HashSet<Pawn>();
            public bool leader, veteran;
        }
        [ThreadStatic] internal static Batch current;

        private static void Prefix(PawnGroupMakerParms __0, out Batch __state)
        {
            __state = current;
            string side=__0.faction?.def?.defName;
            current = side==CivilWar.Loyalist || side==CivilWar.Rebel
                ? new Batch {
                    owner=__0.faction, kind=__0.groupKind?.defName,
                    raidPoints=__0.groupKind==PawnGroupKindDefOf.Combat && __0.raidStrategy!=null
                        ? __0.points : (float?)null
                  } : null;
        }

        private static void Finalizer(Batch __state) => current=__state;
    }

    // This branch excludes reused world pawns. It runs before a trader takes possession of stock.
    [HarmonyPatch(typeof(PawnGenerator), "GenerateNewPawnInternal")]
    internal static class FieldIssue
    {
        private static string PickRole(Pawn p, IssueGroup.Batch batch)
        {
            if (!p.DevelopmentalStage.Adult()) return "Child";
            bool combat = batch?.kind is "Combat" or "Settlement";
            string kind=p.kindDef.defName;
            if (combat && kind!="Town_Trader") batch.fighters++;
            switch(kind)
            {
                case "Town_Trader": return "Trader";
                case "Town_Councilman": return combat ? "Reserve" : "Official";
                case "Villager":
                    if (combat || batch?.kind=="Trader") return "Reserve";
                    return Rand.Range(0,10) switch {0=>"Medic",1=>"Scientist",2=>"Technician",_=>"Resident"};
                case "Villager_Child": return "Child";
                case "Miner": return "Technician";
                case "Farmer": case "Logger": return "Resident";
                case "Hunter": return "Hunter";
                case "Town_Guard": return combat && Rand.Chance(.7f) ? "Rifle" : "Guard";
                case "Mercenary_Slasher": return "Melee";
                case "Mercenary_Sniper": return "Marksman";
                case "Mercenary_Gunner":
                case "Mercenary_Elite":
                    if (batch==null) return kind=="Mercenary_Elite" ? "Leader" : "Rifle";
                    if (!combat) return kind=="Mercenary_Elite" ? "Guard" : "Rifle";
                    if (kind=="Mercenary_Elite" && !batch.leader)
                    {
                        batch.leader=true;
                        return "Leader";
                    }
                    if (kind=="Mercenary_Elite" && batch.fighters>=10 && !batch.veteran)
                    {
                        batch.veteran=true;
                        if (Rand.Chance(.25f)) return "Veteran";
                    }
                    return Rand.Range(0,10) switch {0 or 1=>"Marksman",2 or 3=>"Assault",_=>"Rifle"};
                // Preserve the existing tools, damage type, and AI of breachers and quest roles.
                default: return null;
            }
        }

        private static ThingWithComps Make(ThingDef def,Pawn p)
        {
            var material=def.MadeFromStuff ? (def.IsApparel ? ThingDefOf.Cloth : ThingDefOf.Steel) : null;
            var item=(ThingWithComps)ThingMaker.MakeThing(def,material);
            PawnGenerator.PostProcessGeneratedGear(item,p);
            return item;
        }

        internal static void Dress(Pawn p,ThingDef def)
        {
            if (def==null || p.apparel==null || !ApparelUtility.HasPartsToWear(p,def)) return;
            var item=(Apparel)Make(def,p);
            if (!EquipmentUtility.CanEquip(item,p)) {item.Destroy();return;}
            foreach (var old in p.apparel.WornApparel.ToArray())
            {
                if (ApparelUtility.CanWearTogether(old.def,def,p.RaceProps.body)) continue;
                p.apparel.Remove(old);
                old.Destroy();
            }
            p.apparel.Wear(item,false,false);
        }

        private static bool Arm(Pawn p,ThingDef def,int spares=0)
        {
            var item=Make(def,p);
            if (!EquipmentUtility.CanEquip(item,p)) {item.Destroy();return false;}
            var old=p.equipment.Primary;
            if (old!=null) p.equipment.DestroyEquipment(old);
            p.equipment.AddEquipment(item);
#if LITE_CE
            if (def.IsRangedWeapon ? !IssueCE.Supply(p,item,spares) : !IssueCE.CheckMelee(p))
            {
                p.equipment.DestroyEquipment(item);
                return false;
            }
#endif
            WeaponCodingDef.Apply(p,item);
#if LITE_CE
            p.TryGetComp<CombatExtended.CompInventory>()?.UpdateInventory();
#endif
            return true;
        }

        // A raid passes its CanUsePawn predicate as ValidatorPostGear. Let it see the
        // issued equipment before accepting a candidate, and preserve every veto.
        private static void Prefix(ref PawnGenerationRequest __0, out Predicate<Pawn> __state)
        {
            __state=null;
            var batch=IssueGroup.current;
            if (batch==null || batch.owner!=__0.Faction || batch.kind!="Combat" ||
                __0.ValidatorPostGear==null) return;
            var req=__0;
            __state=req.ValidatorPostGear;
            __0.ValidatorPostGear=p=>
            {
                var snapshot=(batch.fighters,batch.leader,batch.veteran);
                Assign(p,req);
                bool accepted=req.ValidatorPostGear(p);
                if (!accepted) (batch.fighters,batch.leader,batch.veteran)=snapshot;
                return accepted;
            };
        }

        private static void Finalizer(ref PawnGenerationRequest __0, Predicate<Pawn> __state)
        {
            if (__state!=null) __0.ValidatorPostGear=__state;
        }

        private static void Postfix(Pawn __result, ref PawnGenerationRequest __0)
        {
            if (__0.ValidatorPostGear==null) Assign(__result,__0);
        }

        // Only the appointment patch opens this scope. Core chooses the officeholder
        // after generating the pawn. Do not give them a councilor's kit first.
        internal sealed class Appointment
        {
            internal Faction owner;
            internal Pawn candidate;
        }
        [ThreadStatic] internal static Appointment appointment;

        internal static void Assign(Pawn p,PawnGenerationRequest request)
        {
            var owner=p?.Faction;
            string side=owner?.def?.defName;
            if (side!=CivilWar.Loyalist && side!=CivilWar.Rebel) return;
            if (owner!=request.Faction || request.Context!=PawnGenerationContext.NonPlayer ||
                request.ForceNoGear || request.DontGiveWeapon ||
                p.Dead || !p.RaceProps.Humanlike || !p.RaceProps.ToolUser || p.equipment==null ||
                p.DevelopmentalStage.Baby()) return;
            if (appointment?.owner==owner)
            {
                appointment.candidate=p;
                return;
            }
            Equip(p,owner.leader==p);
        }

        internal static void Equip(Pawn p,bool chief)
        {
            var owner=p.Faction;
            var side=owner.def.defName;
            bool armed=!p.WorkTagIsDisabled(WorkTags.Violent) &&
                p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation);
            if (!armed && !chief) return;
            var batch=IssueGroup.current;
            if(chief || batch?.owner!=owner) batch=null;
            string role=chief ? "Chief" : PickRole(p,batch);
            if (role==null && p.equipment.Primary!=null) return;
            if (batch!=null && (batch.fighters==8 || batch.fighters==16) &&
                role is "Rifle" or "Assault" or "Marksman" && Rand.Chance(.5f)) role="Gunner";
            string stem="SEAFHD2_Issue_"+(side==CivilWar.Loyalist ? "SEAF_" : "FreeEarth_");
            var spec=DefDatabase<IssueDef>.GetNamed(stem+(role??"Reserve"));
            var choice=spec.weapons.RandomElementByWeight(c=>c.weight);
            var knife=DefDatabase<ThingDef>.GetNamed("MeleeWeapon_Knife");
            var gun=choice.item;
            if (gun.IsRangedWeapon && p.story?.traits?.HasTrait(TraitDefOf.Brawler)==true) gun=knife;
#if LITE_CE
            if (armed) IssueCE.Prepare(p,p.equipment.Primary);
#endif
            if (armed && gun.IsRangedWeapon && p.apparel!=null)
                foreach (var old in p.apparel.WornApparel.ToArray())
                    if(old.TryGetComp<CompShield>()?.Props.blocksRangedWeapons==true)
                    {
                        p.apparel.Remove(old);
                        old.Destroy();
                    }
            if (role!=null)
            {
#if LITE_CE
                // Ordinary CE equipment generation may already have added a vest and backpack.
                // Integrated webbing replaces those rolls on newly issued suits.
                if (spec.helmets?.Count>0 && p.apparel!=null)
                    foreach (var worn in p.apparel.WornApparel.ToArray())
                        if (worn.def.defName is "CE_Apparel_TacVest" or "CE_Apparel_Backpack")
                        {
                            p.apparel.Remove(worn);
                            worn.Destroy();
                        }
#endif
                var pattern=spec.armorPattern;
                var tier=pattern?.Draw(batch,p) ?? 'I';
                var uniform=tier switch {
                    'L'=>pattern.lightUniform,
                    'H'=>pattern.heavyUniform,
                    _=>spec.uniform
                };
                Dress(p,uniform);
                if (tier=='H') Dress(p,pattern.heavyHelmet);
                else if (spec.helmets?.Count>0) Dress(p,spec.helmets.RandomElementByWeight(c=>c.weight).item);
                Dress(p,spec.pack);
                if (uniform==null && p.DevelopmentalStage.Adult() && p.apparel!=null)
                    foreach (string key in new[]{"Apparel_BasicShirt","Apparel_Pants"})
                    {
                        var garment=DefDatabase<ThingDef>.GetNamed(key);
                        if(p.apparel.CanWearWithoutDroppingAnything(garment)) Dress(p,garment);
                    }
            }
            if (!armed)
            {
#if LITE_CE
                // An unarmed officeholder still wears the uniform.
                if (chief) IssueCE.CheckMelee(p);
#endif
                return;
            }
            if (Arm(p,gun,choice.magazines)) return;
            if (gun.IsRangedWeapon && Arm(p,DefDatabase<ThingDef>.GetNamed("SEAFHD2_Weapon_P_2_Gun"),1)) return;
            Arm(p,knife);
        }
    }
}
