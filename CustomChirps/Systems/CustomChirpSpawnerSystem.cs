// Systems/CustomChirpSpawnerSystem.cs
using CustomChirps.Components;
using CustomChirps.Systems;
using Game;
using Game.Common;
using Game.Tools;
using Game.Prefabs;
using Game.Triggers;
using Unity.Collections;
using Unity.Entities;

namespace CustomChirps.Systems
{
    public partial class CustomChirpSpawnerSystem : GameSystemBase
    {
        private EntityQuery _newChirps;
        private Unity.Mathematics.Random _rng;
        private EntityQuery _markers;
        private int _pruneCounter;

        protected override void OnCreate()
        {
            base.OnCreate();
            _newChirps = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Game.Triggers.Chirp, PrefabRef, Created>()
                .WithNone<ModChirpText, Deleted, Temp>()
                .Build(EntityManager);
            _markers = GetEntityQuery(ComponentType.ReadWrite<CustomChirpMarker>(), ComponentType.Exclude<Deleted>());

            uint seed = (uint)System.Environment.TickCount;
            if (seed == 0) seed = 1;
            _rng = new Unity.Mathematics.Random(seed);
        }

        protected override void OnUpdate()
        {
            var em = EntityManager;
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            var allowPct = 100; // keep vanilla when no payload matched

            using var entities = _newChirps.ToEntityArray(Allocator.Temp);
            for (int idx = 0; idx < entities.Length; idx++)
            {
                var e = entities[idx];
                if (!em.Exists(e)) continue;

                var current = em.GetComponentData<Game.Triggers.Chirp>(e);
                var prefab = em.GetComponentData<PrefabRef>(e).m_Prefab;

                // Try deterministic marker first
                ChirpPayload payload;
                bool matched = RuntimeChirpTextBus.TryConsumeByMarker(em, e, out payload);
                if (em.HasComponent<Deleted>(e)) continue;

                // If not, fall back to old matching (target → variant → prefab)
                if (!matched)
                {
                    Entity actualSender = current.m_Sender;
                    Entity actualTarget = Entity.Null;

                    if (em.HasBuffer<ChirpEntity>(e))
                    {
                        var links = em.GetBuffer<ChirpEntity>(e, true);
                        for (int k = 0; k < links.Length; k++)
                        {
                            var cand = links[k].m_Entity;
                            if (cand != Entity.Null) { actualTarget = cand; break; }
                        }
                    }

                    matched =
                        RuntimeChirpTextBus.TryDequeueForTarget(actualTarget, out payload) ||
                        RuntimeChirpTextBus.TryDequeueBestMatchConsideringVariants(em, prefab, actualSender, actualTarget, out payload) ||
                        RuntimeChirpTextBus.TryDequeueForPrefab(prefab, out payload);
                }

                if (!matched)
                {
                    if (allowPct <= 0) { ecb.DestroyEntity(e); continue; }
                    if (allowPct < 100)
                    {
                        int roll = _rng.NextInt(100);
                        if (roll >= allowPct) { ecb.DestroyEntity(e); continue; }
                    }
                    continue; // keep vanilla as-is
                }

                // Attach our text key
                ecb.AddComponent(e, new ModChirpText { Key = payload.Key });

                // Force sender (icon) if requested
                if (payload.Sender != Entity.Null && current.m_Sender != payload.Sender)
                {
                    current.m_Sender = payload.Sender;
                    ecb.SetComponent(e, current);
                }

                // Stamp override label if present
                if (payload.OverrideSenderName.Length > 0)
                {
                    ecb.AddComponent(e, new OverrideSender { Name = payload.OverrideSenderName });
                }

                RuntimeChirpTextBus.RememberAttached(e, payload);
                RuntimeChirpTextBus.SetCustomLinks(em, e, in payload);
            }

            ecb.Playback(em);

            // Only transient owned markers are scanned. A normal marker is
            // consumed on the next native creation pass; a failed request must
            // not retain its entity/payload indefinitely.
            using (var markers = _markers.ToEntityArray(Allocator.Temp))
                foreach (var markerEntity in markers)
                {
                    var marker = em.GetComponentData<CustomChirpMarker>(markerEntity);
                    if (++marker.UnconsumedPasses >= 16)
                    {
                        RuntimeChirpTextBus.CancelToken(marker.Token);
                        em.AddComponent<Deleted>(markerEntity);
                    }
                    else em.SetComponentData(markerEntity, marker);
                }
            if ((++_pruneCounter & 63) == 0) RuntimeChirpTextBus.Prune(em);
        }
    }
}
