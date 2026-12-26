using Axolotl;
using HarmonyLib;
using RigorMortis;
using Verse;

namespace MoeLotlExpansion
{
    // RespawnPawn has already dropped the victim. Only skip the optional
    // light-skill notification, so AxolotlCaughtOne still calls AffectPawn.
    [HarmonyPatch(typeof(AxolotlPawnMoveFlyer), nameof(AxolotlPawnMoveFlyer.FallOnGroundDo))]
    internal static class CaughtLandingPatch
    {
        private static bool Prefix(AxolotlPawnMoveFlyer __instance) =>
            !(__instance is AxolotlCaughtOne) ||
            __instance.GetPawn?.TryGetComp<Comp_Cultivation>() != null;
    }
}
