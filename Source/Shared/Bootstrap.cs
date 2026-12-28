using HarmonyLib;
using Verse;

[assembly: System.Reflection.AssemblyVersion("0.3.0.0")]
namespace SEAFHD2.Factions
{
    // Both backends have this entry point. LoadFolders selects exactly one.
    public sealed class FactionMod : Mod
    {
        public FactionMod(ModContentPack content) : base(content)
        {
            new Harmony("seaf.helldivers2.faction").PatchAll(typeof(FactionMod).Assembly);
        }
    }
}
