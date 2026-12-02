// UI/ChirperSenderPatch.cs
using Colossal.UI.Binding;
using CustomChirps.Components;
using CustomChirps.Systems;
using CustomChirps.Utils;
using Game.Common;
using Game.UI;
using Game.UI.InGame;
using Game.UI.Localization;
using HarmonyLib;
using System.Reflection;
using Unity.Entities;

namespace CustomChirps.UI
{
    // BindChirpSender is private; use string literal in the Harmony attribute.
    [HarmonyPatch]
    public static class ChirperSenderPatch
    {
        static MethodBase TargetMethod() => ChirperPatchContracts.BindSender;
        // Matches: private void BindChirpSender(IJsonWriter binder, Entity entity)
        public static bool Prefix(ChirperUISystem __instance, IJsonWriter binder, Entity entity)
        {
            var em = __instance.EntityManager;
            if (!em.Exists(entity)) return true;

            // Prefer attached payload (set by ChirperMessagePatch or spawner)
            if (RuntimeChirpTextBus.TryGetAttached(entity, out var payload) &&
                payload.OverrideSenderName.Length > 0 &&
                em.HasComponent<Game.Triggers.Chirp>(entity))
            {
                var chirp = em.GetComponentData<Game.Triggers.Chirp>(entity);
                var sender = IsLiveSender(em, chirp.m_Sender) ? chirp.m_Sender : Entity.Null;

                // Write the sender row ourselves with the custom title, then skip vanilla.
                binder.TypeBegin("chirper.ChirpSender");
                binder.PropertyName("entity");
                binder.Write(sender);

                binder.PropertyName("link");
                __instance.BindChirpLink(
                    binder,
                    sender,
                    NameSystem.Name.CustomName(payload.OverrideSenderName.ToString())
                );
                binder.TypeEnd();

                return false; // we handled it
            }

            // Secondary path: sim-side component present
            if (em.HasComponent<OverrideSender>(entity) &&
                em.HasComponent<Game.Triggers.Chirp>(entity))
            {
                var ov = em.GetComponentData<OverrideSender>(entity);
                if (ov.Name.Length > 0)
                {
                    var chirp = em.GetComponentData<Game.Triggers.Chirp>(entity);
                    var sender = IsLiveSender(em, chirp.m_Sender) ? chirp.m_Sender : Entity.Null;

                    binder.TypeBegin("chirper.ChirpSender");
                    binder.PropertyName("entity");
                    binder.Write(sender);

                    binder.PropertyName("link");
                    __instance.BindChirpLink(
                        binder,
                        sender,
                        NameSystem.Name.CustomName(ov.Name.ToString())
                    );
                    binder.TypeEnd();

                    return false; // skip vanilla
                }
            }

            // No override → let vanilla build the title.
            return true;
        }

        private static bool IsLiveSender(EntityManager manager, Entity sender)
            => sender != Entity.Null && manager.Exists(sender) && !manager.HasComponent<Deleted>(sender) &&
                !manager.HasComponent<Game.Tools.Temp>(sender);
    }
}
