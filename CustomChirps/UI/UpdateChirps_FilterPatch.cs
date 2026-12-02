using Colossal.UI.Binding;
using Game.UI.InGame;
using HarmonyLib;
using CustomChirps.Utils;
using System;
using System.Collections.Generic;
using System.Reflection;
using Game.Common;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;

namespace CustomChirps.UI
{
    [HarmonyPatch]
    internal static class UpdateChirps_FilterPatch
    {
        static MethodBase TargetMethod() => ChirperPatchContracts.UpdateChirps;

        private static readonly FieldInfo s_ChirpQueryField =
            ChirperPatchContracts.Chirps;

        private static readonly MethodInfo s_GetSortedChirpsMethod =
            ChirperPatchContracts.GetSortedChirps;

        static bool Prefix(ChirperUISystem __instance, IJsonWriter binder)
        {
            if (Mod.m_Setting == null)
                return true;

            if (s_ChirpQueryField == null || s_GetSortedChirpsMethod == null)
                return true;

            var chirpQuery = (EntityQuery)s_ChirpQueryField.GetValue(__instance);
            var sortedChirps = (NativeArray<Entity>)s_GetSortedChirpsMethod.Invoke(
                __instance,
                new object[] { chirpQuery }
            );

            try
            {
                var customChirps = new List<Entity>(sortedChirps.Length);
                for (int i = 0; i < sortedChirps.Length; i++)
                {
                    var chirp = sortedChirps[i];
                    if (IsVisible(__instance, chirp, Mod.m_Setting.hide_vanilla_chirps_in_chirper_panel))
                        customChirps.Add(chirp);
                }

                JsonWriterExtensions.ArrayBegin(binder, customChirps.Count);
                for (int i = 0; i < customChirps.Count; i++)
                    __instance.BindChirp(binder, customChirps[i], false);
                binder.ArrayEnd();
            }
            finally
            {
                if (sortedChirps.IsCreated)
                    sortedChirps.Dispose();
            }

            return false;
        }

        private static bool IsVisible(ChirperUISystem chirperUISystem, Entity chirp, bool hideVanilla)
        {
            var entities = chirperUISystem.EntityManager;
            if (!entities.Exists(chirp) || entities.HasComponent<Deleted>(chirp) || entities.HasComponent<Temp>(chirp)) return false;
            var key = chirperUISystem.GetMessageID(chirp);
            return entities.Exists(chirp) && !entities.HasComponent<Deleted>(chirp) && !entities.HasComponent<Temp>(chirp) &&
                   ChirpPresentationPolicy.ShowInPanel(key, hideVanilla);
        }
    }
}
