using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace SEAFHD2.Factions
{
    public sealed class StockGenerator_Quartermaster : StockGenerator
    {
        public List<ThingDef> field, advanced, grenades, specialty, support;
        private HashSet<ThingDef> equipment;
        private HashSet<ThingDef> Equipment => equipment ??= new HashSet<ThingDef>(
            field.Concat(advanced).Concat(grenades).Concat(specialty).Concat(support));

        public override bool HandlesThingDef(ThingDef thingDef)
        {
            if (thingDef == null) return false;
            if (Equipment.Contains(thingDef)) return true;
#if LITE_CE
            return QuartermasterSupply.HandlesSupply(thingDef, Equipment);
#else
            return false;
#endif
        }

        public override Tradeability TradeabilityFor(ThingDef thingDef) =>
            HandlesThingDef(thingDef) ? Tradeability.Buyable : Tradeability.None;

        // Native generation rejects globally restricted items before the trader's own
        // eligibility check. Add only this generator's offers after that pass instead.
        public override IEnumerable<Thing> GenerateThings(PlanetTile tile, Faction faction)
        {
            yield break;
        }

        internal List<ThingDef> RollEquipment(bool depot)
        {
            var result = new List<ThingDef>();
            void Draw(List<ThingDef> pool, int count)
            {
                var candidates = new List<ThingDef>(pool);
                for (int i = 0; i < count && candidates.Count != 0; i++)
                {
                    int index = Rand.Range(0, candidates.Count);
                    result.Add(candidates[index]);
                    candidates.RemoveAt(index);
                }
            }
            Draw(field, depot ? Rand.RangeInclusive(4, 5) : Rand.RangeInclusive(3, 4));
            Draw(advanced, depot ? Rand.RangeInclusive(2, 3) : Rand.RangeInclusive(1, 2));
            Draw(grenades, depot ? 2 : 1);
            Draw(specialty, depot ? Rand.RangeInclusive(1, 2) : 1);
            if (Rand.Chance(depot ? 0.50f : 0.25f)) Draw(support, 1);
            return result;
        }

        internal IEnumerable<Thing> Offers(bool depot)
        {
            var selection = RollEquipment(depot);
            foreach (var def in selection)
            {
                var thing = ThingMaker.MakeThing(def);
#if LITE_CE
                if (grenades.Contains(def)) thing.stackCount = System.Math.Min(def.stackLimit, Rand.RangeInclusive(3, 6));
#endif
                yield return thing;
            }
#if LITE_CE
            var supplyList = QuartermasterSupply.WithReserves(selection, support, depot);
            foreach (var supply in QuartermasterSupply.ForStock(supplyList)) yield return supply;
#endif
        }
    }

    [HarmonyPatch(typeof(ThingSetMaker_TraderStock), "Generate",
        new[] { typeof(ThingSetMakerParams), typeof(List<Thing>) })]
    internal static class QuartermasterStock
    {
        private static void Postfix(ThingSetMakerParams parms, List<Thing> outThings)
        {
            bool depot;
            switch (parms.makingFaction?.def?.defName, parms.traderDef?.defName)
            {
                case (CivilWar.Loyalist, "SEAFHD2_SEAFSettlement"):
                case (CivilWar.Rebel, "SEAFHD2_FreeEarthSettlement"):
                    depot = true;
                    break;
                case (CivilWar.Loyalist, "SEAFHD2_SEAFCaravan"):
                case (CivilWar.Rebel, "SEAFHD2_FreeEarthCaravan"):
                    depot = false;
                    break;
                default: return;
            }

            var generator = parms.traderDef.stockGenerators.OfType<StockGenerator_Quartermaster>().Single();
            foreach (Thing item in generator.Offers(depot))
            {
                item.PostGeneratedForTrader(parms.traderDef, parms.tile ?? PlanetTile.Invalid, parms.makingFaction);
                outThings.Add(item);
            }
        }
    }
}
