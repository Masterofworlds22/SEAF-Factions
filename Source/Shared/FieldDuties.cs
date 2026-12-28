using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace SEAFHD2.Factions
{
    [HarmonyPatch(typeof(Faction), nameof(Faction.TryGenerateNewLeader))]
    internal static class AppointLeader
    {
        private static void Prefix(Faction __instance, out FieldIssue.Appointment __state)
        {
            __state=FieldIssue.appointment;
            string side=__instance.def?.defName;
            FieldIssue.appointment=side is CivilWar.Loyalist or CivilWar.Rebel
                ? new FieldIssue.Appointment {owner=__instance} : null;
        }

        private static void Postfix(Faction __instance, bool __result)
        {
            var p=__instance.leader;
            if (__result && p!=null && FieldIssue.appointment?.candidate==p &&
                p.Faction==__instance && !p.Spawned && !p.Dead && !p.IsPrisoner)
                FieldIssue.Equip(p,true);
        }

        private static void Finalizer(FieldIssue.Appointment __state) => FieldIssue.appointment=__state;
    }

    // Core calls GenerateGearFor on a reused world pawn instead of generating a new
    // pawn. Issue equipment only on that event, never on ordinary load or map entry.
    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.RedressPawn))]
    internal static class ReturningIssue
    {
        private static void Prefix(Pawn __0, PawnGenerationRequest __1, out bool __state)
        {
            __state=false;
            var owner=__1.Faction;
            if (owner?.def?.defName is not (CivilWar.Loyalist or CivilWar.Rebel) ||
                __1.Context!=PawnGenerationContext.NonPlayer || __1.ForceNoGear || __1.DontGiveWeapon ||
                __0==null || __0.Spawned || __0.Dead || __0.IsPrisoner || __0.IsSlave ||
                __0.Faction?.IsPlayer==true || !__0.IsWorldPawn()) return;
            // Core already checked the candidate before redress. Only the normal combat
            // group validator is eligible for the same treatment as fresh raid pawns.
            var batch=IssueGroup.current;
            __state=__1.ValidatorPostGear==null || (batch?.owner==owner && batch.kind=="Combat");
        }

        private static void Postfix(Pawn __0, PawnGenerationRequest __1, bool __state)
        {
            if (__state && !__0.Spawned && __0.kindDef==__1.KindDef)
                FieldIssue.Assign(__0,__1);
        }
    }
}
