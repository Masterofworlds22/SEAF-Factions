using HarmonyLib;
using RimWorld;
using Verse;

namespace SEAFHD2.Factions
{
    // FactionDef supports fixed memes, but cannot assign individual precepts
    // or bind a particular xenotype. Only customize newly generated ideologies.
    [HarmonyPatch(typeof(IdeoGenerator), nameof(IdeoGenerator.MakeFixedIdeo))]
    internal static class ManagedDemocracy
    {
        private static void Postfix(IdeoGenerationParms parms, Ideo __result)
        {
            if (!ModsConfig.IdeologyActive || __result == null ||
                parms.forFaction?.defName is not (CivilWar.Loyalist or CivilWar.Rebel))
                return;

            bool rebel = parms.forFaction.defName == CivilWar.Rebel;
            __result.adjective = rebel ? "Free Earth" : "Super Earth";
            __result.memberName = rebel ? "delegate" : "citizen";
            __result.MakeMemeberNamePluralDirty(); // Spelling in RimWorld 1.7.
            __result.leaderTitleMale = __result.leaderTitleFemale = rebel ? "elected speaker" : "democracy officer";
            __result.descriptionLocked = true;

            var diversity = DefDatabase<PreceptDef>.GetNamed(rebel ? "IdeoDiversity_Respected" : "IdeoDiversity_Abhorrent");
            var current = __result.PreceptsListForReading.Find(p => p.def.issue == diversity.issue);
            if (current?.def != diversity)
            {
                if (current != null)
                    __result.RemovePrecept(current, replacing: true);
                __result.AddPrecept(PreceptMaker.MakePrecept(diversity), true, parms.forFaction);
            }

            if (rebel || !ModsConfig.BiotechActive || __result.HasPrecept(PreceptDefOf.PreferredXenotype))
                return;

            var preference = (Precept_Xenotype)PreceptMaker.MakePrecept(PreceptDefOf.PreferredXenotype);
            preference.xenotype = XenotypeDefOf.Baseliner;
            __result.AddPrecept(preference, true, parms.forFaction);
        }
    }
}
