using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace SEAFHD2.Factions
{
    // Version 0.2.6 keeps the heavy helmet out of the standard random helmet pool.
    // Only concrete trader kinds get one of these. Stock never enters a generic apparel pool.
    public sealed class StockGenerator_Outfitter : StockGenerator
    {
        public FactionDef owner;
        public ThingDef uniform;
        public ThingDef lightUniform;
        public ThingDef heavyUniform;
        public ThingDef heavyHelmet;
        public ThingDef radioPack;
        public List<ThingDef> helmets;
        public List<ThingDef> civilian = new List<ThingDef>();

        public override bool HandlesThingDef(ThingDef def) =>
            def != null && (def == uniform || def == radioPack
                || def == lightUniform || def == heavyUniform || def == heavyHelmet
                || helmets.Contains(def) || civilian.Contains(def));

        public override Tradeability TradeabilityFor(ThingDef def) =>
            HandlesThingDef(def) ? Tradeability.Buyable : Tradeability.None;

        public override IEnumerable<Thing> GenerateThings(PlanetTile tile, Faction faction)
        {
            yield break;
        }

        internal IEnumerable<ThingDef> SelectStock(bool depot)
        {
            IEnumerable<ThingDef> Sample(List<ThingDef> pool, int n)
            {
                var bag = new List<ThingDef>(pool);
                while (n-- > 0 && bag.Count > 0)
                {
                    int index = Rand.Range(0, bag.Count);
                    yield return bag[index];
                    bag.RemoveAt(index);
                }
            }
            yield return uniform;
            if (depot) yield return uniform;
            foreach (var item in Sample(helmets, depot ? 2 : 1)) yield return item;
            foreach (var item in Sample(civilian, depot ? 3 : 1)) yield return item;
            if (radioPack!=null && (depot || Rand.Chance(.25f))) yield return radioPack;
            // Keep the old stock, including the guaranteed infantry suits.
            if (lightUniform != null && (depot || Rand.Chance(.50f))) yield return lightUniform;
            if (heavyUniform != null && Rand.Chance(depot ? .25f : .05f))
            {
                yield return heavyUniform;
                if (heavyHelmet != null) yield return heavyHelmet;
            }
        }
    }

    // Like QuartermasterStock, offer globally restricted goods after Core filters ordinary stock.
    [HarmonyPatch(typeof(ThingSetMaker_TraderStock), "Generate",
        new[] { typeof(ThingSetMakerParams), typeof(List<Thing>) })]
    internal static class OutfitterStock
    {
        [HarmonyPriority(Priority.Low)]
        private static void Postfix(ThingSetMakerParams parms, List<Thing> outThings)
        {
            var faction = parms.makingFaction;
            var kind = parms.traderDef;
            if (faction == null || kind == null) return;
            var id = faction.def.defName;
            if (id != CivilWar.Loyalist && id != CivilWar.Rebel) return;
            bool depot = kind.defName == id + "Settlement";
            if (!depot && kind.defName != id + "Caravan") return;
            var rack = kind.stockGenerators.OfType<StockGenerator_Outfitter>().Single();
            if (rack.owner != faction.def) return;
            foreach (var def in rack.SelectStock(depot))
            {
                var item = ThingMaker.MakeThing(def);
                item.PostGeneratedForTrader(kind, parms.tile ?? PlanetTile.Invalid, faction);
                outThings.Add(item);
            }
        }
    }
}
