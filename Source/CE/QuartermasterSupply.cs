using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using SEAFHD2.Core;
using SEAFHD2.CE;
using Verse;

namespace SEAFHD2.Factions
{
    internal static class QuartermasterSupply
    {
        // Live links include CE's Generic Ammo substitutions and Lite's conversion sets.
        // A sealed or spent launcher has no reloadable set. Sinks remain physical even
        // with CE ammunition switched off.
        private static IEnumerable<ThingDef> Compatible(ThingDef weapon)
        {
            if (weapon == null || !weapon.defName.StartsWith("SEAFHD2_Weapon_", StringComparison.Ordinal)
                || !string.Equals(weapon.modContentPack?.PackageIdPlayerFacing, "mow.seafweapons.lite",
                    StringComparison.OrdinalIgnoreCase)) yield break;

            var sinkName = weapon.GetCompProperties<CompProperties_ThermalWeapon>()?.sinkDefName;
            if (!string.IsNullOrEmpty(sinkName))
            {
                var sink = DefDatabase<ThingDef>.GetNamedSilentFail(sinkName);
                if (sink != null) yield return sink;
            }

            var set = weapon.GetCompProperties<CompProperties_AmmoUser>()?.ammoSet;
            if (set?.ammoTypes == null || !AmmoUtility.IsAmmoSystemActive(set)) yield break;
            foreach (var link in set.ammoTypes)
                if (link?.ammo != null && link.projectile != null && !link.ammo.destroyOnDrop)
                    yield return link.ammo;
        }

        // Supply weapons acquired from Super Destroyer even on visits without
        // support equipment. Group by the actual live set, so shared models
        // cannot take both reserve slots. Keep the offered weapons unchanged.
        internal static List<ThingDef> WithReserves(List<ThingDef> offered, List<ThingDef> support, bool depot)
        {
            var result = new List<ThingDef>(offered);
            var covered = offered.SelectMany(Compatible).ToHashSet();
            var candidates = support.Where(d => Compatible(d).Any() && !Compatible(d).Any(covered.Contains)).ToList();
            for (int i = 0; i < (depot ? 4 : 2) && candidates.Count > 0; i++)
            {
                var selected = candidates.RandomElement();
                result.Add(selected);
                covered.UnionWith(Compatible(selected));
                candidates.RemoveAll(d => Compatible(d).Any(covered.Contains));
            }
            return result;
        }

        internal static bool HandlesSupply(ThingDef item, IEnumerable<ThingDef> weapons)
        {
            if (item == null || weapons == null) return false;
            if (!(item is AmmoDef) && !item.defName.StartsWith("SEAFHD2_Supply_", StringComparison.Ordinal))
                return false;
            return weapons.Any(weapon => Compatible(weapon).Contains(item));
        }

        internal static IEnumerable<Thing> ForStock(List<ThingDef> equipment)
        {
            if (equipment == null) yield break;
            var quantities = new Dictionary<ThingDef, int>();
            var order = new List<ThingDef>();
            void Offer(ThingDef item, int count)
            {
                // Keep the larger allotment when multiple models share a supply.
                if (!quantities.TryGetValue(item, out int previous)) order.Add(item);
                quantities[item] = Math.Max(previous, count);
            }

            foreach (var weapon in equipment.Distinct())
            {
                var loads = new List<AmmoDef>();
                foreach (var item in Compatible(weapon).Distinct())
                {
                    if (item is AmmoDef ammo) loads.Add(ammo);
                    else Offer(item, Rand.RangeInclusive(2, 3));
                }
                if (loads.Count == 0) continue;

                // Follow CompInitialAmmo, including the generic equivalent of the Slugger load.
                var initial = weapon.GetCompProperties<CompProperties_InitialAmmo>()?.ammo;
                var primary = loads.Contains(initial) ? initial : null;
                if (primary == null && initial?.ammoClass != null && Controller.settings.GenericAmmo)
                    primary = loads.Find(a => a.ammoClass == initial.ammoClass);
                primary ??= loads[0];

                int capacity = Math.Max(1, weapon.GetCompProperties<CompProperties_AmmoUser>().magazineSize);
                int reloads = capacity >= 100 ? 1 : Rand.RangeInclusive(2, 3);
                Offer(primary, Units(primary, capacity * reloads));
                loads.Remove(primary);
                if (loads.Count > 0 && Rand.Chance(0.4f))
                {
                    var alternate = loads.RandomElement();
                    Offer(alternate, Units(alternate, capacity));
                }
            }

            foreach (var item in order)
            {
                int remaining = quantities[item];
                while (remaining > 0)
                {
                    var stack = ThingMaker.MakeThing(item);
                    stack.stackCount = Math.Min(remaining, Math.Max(1, item.stackLimit));
                    remaining -= stack.stackCount;
                    yield return stack;
                }
            }
        }

        private static int Units(AmmoDef ammo, int rounds)
        {
            int perItem = Math.Max(1, ammo.ammoCount);
            return (rounds + perItem - 1) / perItem;
        }
    }
}
