using HarmonyLib;
using RimWorld;

namespace SEAFHD2.Factions
{
    // Core's broad enemy flags would also cut off trade with the player or other factions.
    [HarmonyPatch]
    internal static class CivilWar
    {
        internal const string Loyalist = "SEAFHD2_SEAF";
        internal const string Rebel = "SEAFHD2_FreeEarth";

        static bool Rivals(FactionDef a, FactionDef b) =>
            (a?.defName == Loyalist && b?.defName == Rebel) ||
            (a?.defName == Rebel && b?.defName == Loyalist);

        [HarmonyPostfix, HarmonyPatch(typeof(Faction), nameof(Faction.TryMakeInitialRelationsWith))]
        static void Initialize(Faction __instance, Faction other)
        {
            if (!Rivals(__instance.def, other?.def)) return;
            // The game has just created both records. NPC hostility uses the stored
            // kind, whereas the diplomacy panel also reads goodwill.
            void Hostile(FactionRelation relation)
            {
                if (relation == null) return;
                relation.baseGoodwill = -100;
                relation.kind = FactionRelationKind.Hostile;
            }
            Hostile(__instance.RelationWith(other, true));
            Hostile(other.RelationWith(__instance, true));
        }

        [HarmonyPostfix, HarmonyPatch(typeof(FactionDef), nameof(FactionDef.PermanentlyHostileTo))]
        static void AlwaysAtWar(FactionDef __instance, FactionDef otherFactionDef, ref bool __result)
        {
            if (Rivals(__instance, otherFactionDef)) __result = true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Faction), nameof(Faction.CanChangeGoodwillFor))]
        static void KeepRivalry(Faction __instance, Faction other, ref bool __result)
        {
            if (Rivals(__instance.def, other?.def)) __result = false;
        }
    }
}
