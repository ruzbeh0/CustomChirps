using Colossal.Localization;
using CustomChirps.Utils;
using HarmonyLib;
using System.Reflection;

namespace CustomChirps.UI
{
    [HarmonyPatch]
    internal static class RuntimeChirpLocalizationPatch
    {
        static MethodBase TargetMethod() => ChirperPatchContracts.LocalizationLookup;
        [HarmonyPriority(Priority.First)]
        public static bool Prefix(string entryID, ref string value, ref bool __result)
        {
            if (!string.IsNullOrEmpty(entryID) &&
                entryID.StartsWith("customchirps:", System.StringComparison.Ordinal) &&
                RuntimeChirpLocalization.TryGetValue(entryID, out var runtimeValue))
            {
                value = runtimeValue;
                __result = true;
                return false;
            }

            return true;
        }
    }
}
