using Colossal.UI.Binding;
using CustomChirps.Utils;
using Game.Common;
using Game.UI.InGame;
using HarmonyLib;
using System.Reflection;
using Game.Tools;

namespace CustomChirps.UI
{
    [HarmonyPatch]
    internal static class PublishAddedChirps_FilterPatch
    {
        static MethodBase TargetMethod() => ChirperPatchContracts.PublishAddedChirps;

        static bool Prefix(ChirperUISystem __instance)
        {
            if (Mod.m_Setting == null) return true;
            bool suppressVanilla = Mod.m_Setting.disable_vanilla_chirps;
            var query = (Unity.Entities.EntityQuery)ChirperPatchContracts.CreatedChirps.GetValue(__instance);
            using var created = ChirperPatchContracts.Sort(__instance, query);
            var binding = (RawEventBinding)ChirperPatchContracts.AddedBinding.GetValue(__instance);
            var entities = __instance.EntityManager;
            for (int i = 0; i < created.Length; i++)
            {
                var entity = created[i];
                if (!entities.Exists(entity) || entities.HasComponent<Deleted>(entity) || entities.HasComponent<Temp>(entity)) continue;
                string messageId = __instance.GetMessageID(entity);
                // Resolving an abandoned custom marker may invalidate its
                // chirp; never serialize a row captured before that decision.
                if (!entities.Exists(entity) || entities.HasComponent<Deleted>(entity) || entities.HasComponent<Temp>(entity)) continue;
                if (ChirpPresentationPolicy.PublishNotification(messageId, suppressVanilla))
                {
                    var writer = binding.EventBegin();
                    __instance.BindChirp(writer, entity, true);
                    binding.EventEnd();
                }
                // Suppress only the event, preserving panel/history and Updated.
                if (ChirpPresentationPolicy.ConsumeCreated(messageId, suppressVanilla) && entities.HasComponent<Created>(entity))
                    entities.RemoveComponent<Created>(entity);
            }
            return false;
        }
    }
}
