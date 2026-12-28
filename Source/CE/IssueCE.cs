#if LITE_CE
using System;
using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using RimWorld;
using SEAFHD2.Core;
using Verse;

namespace SEAFHD2.Factions
{
    internal static class IssueCE
    {
        // Called during initial gear generation only, before trade goods are packed.
        internal static void Prepare(Pawn pawn, ThingWithComps previous)
        {
            var owner = pawn?.Faction?.def?.defName;
            if ((owner != CivilWar.Loyalist && owner != CivilWar.Rebel) ||
                pawn.equipment?.Primary != previous) return;
            var inv = pawn.TryGetComp<CompInventory>();
            if (inv?.container == null) return;

            var inherited = new HashSet<ThingDef>();
            void RememberAmmo(ThingWithComps item)
            {
                var links = item?.TryGetComp<CompAmmoUser>()?.CurAmmoSet?.ammoTypes;
                if (links == null) return;
                foreach (var link in links)
                    if (link?.ammo != null) inherited.Add(link.ammo);
            }
            RememberAmmo(previous);

            // CE rolls these before GenerateGearFor returns. Preserve unrelated tools,
            // food, medicine, and any supplies not associated with replaced weapons.
            var loadout = pawn.kindDef.GetModExtension<LoadoutPropertiesExtension>();
            var tags = new HashSet<string>();
            if (loadout?.forcedSidearm?.weaponTags != null) tags.UnionWith(loadout.forcedSidearm.weaponTags);
            if (loadout?.sidearms != null)
                foreach (var option in loadout.sidearms)
                    if (option?.weaponTags != null) tags.UnionWith(option.weaponTags);
            var old = inv.container.ToList();
            foreach (var item in old.OfType<ThingWithComps>())
                if (item.def.IsWeapon && item.def.weaponTags?.Any(tags.Contains) == true)
                {
                    RememberAmmo(item);
                    inherited.Add(item.def);
                }
            foreach (var item in old)
                if (inherited.Contains(item.def) && inv.container.Remove(item)) item.Destroy();

            if (pawn.apparel != null)
                foreach (var worn in pawn.apparel.WornApparel.ToList())
                    if (worn is Apparel_Shield || worn.TryGetComp<CompShield>()?.Props.blocksRangedWeapons == true)
                    {
                        pawn.apparel.Remove(worn);
                        worn.Destroy();
                    }
            inv.UpdateInventory();
        }

        internal static bool Supply(Pawn pawn, ThingWithComps gun, int spareMags)
        {
            if (gun == null || pawn?.equipment?.Primary != gun) return false;
            var inv = pawn.TryGetComp<CompInventory>();
            if (inv?.container == null) return false;

            ThingDef supply = null;
            int units = 1;
            var thermal = gun.TryGetComp<CompThermalWeapon>();
            if (thermal != null)
            {
                // The spare sink is a physical item even with ammunition disabled.
                supply = DefDatabase<ThingDef>.GetNamedSilentFail(thermal.Props.sinkDefName);
                if (supply == null) return false;
            }
            else
            {
                var user = gun.TryGetComp<CompAmmoUser>();
                if (user == null || !user.HasMagazine) return false;
                AmmoDef ammo = null;
                if (user.UseAmmo)
                {
                    // Generic Ammo replaces the round on each link but retains the projectile.
                    var shot = gun.def.Verbs.FirstOrDefault()?.defaultProjectile;
                    if (shot == null) return false;
                    ammo = user.CurAmmoSet.ammoTypes?.FirstOrDefault(l => l?.projectile == shot)?.ammo;
                    if (ammo == null || ammo.destroyOnDrop) return false;
                    supply = ammo;
                    int perItem = Math.Max(1, ammo.ammoCount);
                    units = (user.MagSize + perItem - 1) / perItem;
                }
                user.ResetAmmoCount(ammo);
                if (user.CurMagCount != user.MagSize || (user.UseAmmo && user.CurrentAmmo != ammo)) return false;
            }

            inv.UpdateInventory();
            if (IsChief(pawn))
            {
                int need = supply == null ? 0 : Math.Max(0, units * spareMags -
                    inv.container.Where(t => t.def == supply).Sum(t => t.stackCount));
                MakeRoom(pawn, inv, need == 0 ? 0f : need * supply.GetStatValueAbstract(StatDefOf.Mass),
                    need == 0 ? 0f : need * supply.GetStatValueAbstract(CE_StatDefOf.Bulk));
            }
            if (!Fits(inv)) return false;
            if (supply != null && spareMags > 0) AddReserves(inv, supply, units, spareMags);
            return Fits(inv);
        }

        private static bool Fits(CompInventory inv) =>
            inv.currentWeight <= inv.capacityWeight && inv.currentBulk <= inv.capacityBulk;

        // This is an issue-time check. Do not repack a caravan, pawn on the map,
        // prisoner or ordinary squad leader when supplies or health change.
        private static bool IsChief(Pawn p) => !p.Spawned && !p.Dead && !p.IsPrisoner && !p.IsSlave &&
            p.Faction?.leader == p && p.Faction.def.defName is CivilWar.Loyalist or CivilWar.Rebel;

        internal static bool CheckMelee(Pawn pawn)
        {
            if (!IsChief(pawn)) return true;
            var inv = pawn.TryGetComp<CompInventory>();
            if (inv == null) return false;
            inv.UpdateInventory();
            MakeRoom(pawn, inv, 0f, 0f);
            return Fits(inv);
        }

        private static void MakeRoom(Pawn pawn, CompInventory inv, float weight, float bulk)
        {
            bool Enough() => inv.currentWeight + weight <= inv.capacityWeight &&
                             inv.currentBulk + bulk <= inv.capacityBulk;
            if (Enough() || pawn.apparel == null) return;
            // Reduce optional generated outerwear first. Never discard inventory,
            // skin-layer clothes, the command frame, or any equipment that adds capacity.
            var optional = pawn.apparel.WornApparel.Where(a =>
                !a.def.defName.StartsWith("SEAFHD2_", StringComparison.Ordinal) &&
                a.def.apparel.layers.Any(l => l == ApparelLayerDefOf.Middle ||
                    l == ApparelLayerDefOf.Shell || l == ApparelLayerDefOf.Overhead) &&
                !a.def.apparel.layers.Contains(ApparelLayerDefOf.OnSkin) &&
                (a.def.equippedStatOffsets?.Any(s => s.stat == CE_StatDefOf.CarryWeight ||
                    s.stat == CE_StatDefOf.CarryBulk) != true))
                .OrderByDescending(a => a.GetStatValue(StatDefOf.Mass)).ToList();
            foreach (var worn in optional)
            {
                pawn.apparel.Remove(worn);
                worn.Destroy();
                inv.UpdateInventory();
                if (Enough()) return;
            }
            // Keep the marshal's helmet and coat silhouette if moving capacity
            // is too low for the 14.5 kg plate. The light coat weighs 2.5 kg.
            if (pawn.apparel.WornApparel.Any(a => a.def.defName == "SEAFHD2_Apparel_SEAF_Infantry"))
            {
                FieldIssue.Dress(pawn, DefDatabase<ThingDef>.GetNamed("SEAFHD2_Apparel_SEAF_Light"));
                inv.UpdateInventory();
            }
        }

        private static void AddReserves(CompInventory inv, ThingDef supply, int units, int magazines)
        {
            int held = inv.container.Where(t => t.def == supply).Sum(t => t.stackCount);
            int wanted = magazines * units - held;
            if (wanted <= 0) return;
            // The ThingDef overload caps its result at one. Probe the whole request
            // with a Thing, then split the complete reloads into legal inventory stacks.
            var probe = ThingMaker.MakeThing(supply);
            probe.stackCount = wanted;
            inv.CanFitInInventory(probe, out int fit);
            probe.Destroy();
            int remaining = (held + Math.Max(0, fit)) / units * units - held;
            var added = new List<Thing>();
            while (remaining > 0)
            {
                var stack = ThingMaker.MakeThing(supply);
                stack.stackCount = Math.Min(remaining, Math.Max(1, supply.stackLimit));
                if (!inv.container.TryAdd(stack, false))
                {
                    stack.Destroy();
                    break;
                }
                added.Add(stack);
                remaining -= stack.stackCount;
            }
            inv.UpdateInventory();
            if (remaining <= 0 && Fits(inv)) return;
            // Don't leave partial or overweight reserves on a fallback pawn.
            foreach (var stack in added)
                if (inv.container.Remove(stack)) stack.Destroy();
            inv.UpdateInventory();
        }
    }
}
#endif
