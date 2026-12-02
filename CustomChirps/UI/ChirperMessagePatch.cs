// UI/ChirperMessagePatch.cs
using CustomChirps.Components;
using CustomChirps.Systems;
using CustomChirps.Utils;
using HarmonyLib;
using System.Reflection;
using Unity.Entities;

namespace CustomChirps.UI
{
    [HarmonyPatch]
    public static class ChirperMessagePatch
    {
        static MethodBase TargetMethod() => ChirperPatchContracts.GetMessageID;
        // If we can resolve our payload (marker or attachment), return our runtime key.
        public static bool Prefix(ref string __result, Entity chirp)
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || chirp == Entity.Null) return true;

            var em = world.EntityManager;
            if (!em.Exists(chirp)) return true;

            // 1) Try deterministic marker first (most reliable)
            if (RuntimeChirpTextBus.TryConsumeByMarker(em, chirp, out var payload))
            {
                // Set our custom text key on the entity
                if (em.HasComponent<ModChirpText>(chirp)) em.SetComponentData(chirp, new ModChirpText { Key = payload.Key });
                else em.AddComponentData(chirp, new ModChirpText { Key = payload.Key });

                // Force sender/icon if needed
                if (payload.Sender != Entity.Null && em.HasComponent<Game.Triggers.Chirp>(chirp))
                {
                    var c = em.GetComponentData<Game.Triggers.Chirp>(chirp);
                    if (c.m_Sender != payload.Sender)
                    {
                        c.m_Sender = payload.Sender;
                        em.SetComponentData(chirp, c);
                    }
                }

                // Marker consumption owns the exact native link-slot layout.
                // Appending/deduplicating here would shift LINK_2/LINK_3 when
                // earlier targets are missing or repeated.
                RuntimeChirpTextBus.SetCustomLinks(em, chirp, in payload);

                // >>> IMPORTANT: stash payload for the sender patch + stamp component
                RuntimeChirpTextBus.RememberAttached(chirp, payload);
                if (payload.OverrideSenderName.Length > 0)
                {
                    if (em.HasComponent<OverrideSender>(chirp)) em.SetComponentData(chirp, new OverrideSender { Name = payload.OverrideSenderName });
                    else em.AddComponentData(chirp, new OverrideSender { Name = payload.OverrideSenderName });
                }

                // Provide our message id directly to UI
                __result = payload.Key.ToString();
                return false; // skip vanilla GetMessageID
            }

            // 2) If our ModChirpText is already present, return its key
            if (em.HasComponent<ModChirpText>(chirp))
            {
                var key = em.GetComponentData<ModChirpText>(chirp).Key.ToString();
                if (!string.IsNullOrEmpty(key))
                {
                    __result = key;
                    return false;
                }
            }

            return true; // fall back to vanilla
        }

        // If something cleared the key later, try to restore from our attachment.
        public static void Postfix(ref string __result, Entity chirp)
        {
            if (!string.IsNullOrEmpty(__result)) return;

            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || chirp == Entity.Null) return;

            if (RuntimeChirpTextBus.TryGetAttached(chirp, out var payload))
            {
                var key = payload.Key.ToString();
                if (!string.IsNullOrEmpty(key))
                    __result = key;
            }
        }

    }
}
