// Systems/RuntimeChirpTextBus.cs
using System.Collections.Generic;
using System.Linq;
using Game.Common;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;

namespace CustomChirps.Components
{
    // Tiny marker component that rides on a temporary entity to bind chirp -> payload deterministically.
    public struct CustomChirpMarker : IComponentData
    {
        public ulong Token;        // unique id to look up the payload
        public Entity FinalTarget; // the real building/entity we want linked in the chirp
        public Entity FinalTarget2;
        public Entity FinalTarget3;
        public int UnconsumedPasses;
    }
}

namespace CustomChirps.Systems
{
    public struct ChirpPayload
    {
        public FixedString512Bytes Key;                 // custom text
        public Entity Sender;                           // desired account/icon
        public Entity Target;                           // optional real building to link
        public Entity Target2;                          // optional second entity for {LINK_2}
        public Entity Target3;                          // optional third entity for {LINK_3}
        public FixedString128Bytes OverrideSenderName;  // custom sender label for UI
        public ChirpDisplayMode DisplayMode;            // compact by default; large is opt-in
    }

    internal struct PendingItem
    {
        public Entity Prefab;
        public ChirpPayload Payload;
        public ulong Ticket;
    }

    /// <summary>
    /// Thread-safe in-memory bus handing payloads from API → spawner/UI.
    /// Now also supports deterministic token-based matching via a marker entity.
    /// </summary>
    public static class RuntimeChirpTextBus
    {
        private static readonly object _lock = new();

        // Legacy pending (kept for compatibility)
        private static readonly List<PendingItem> _pending = new();
        private static ulong _nextTicket;

        private static readonly Dictionary<Entity, List<PendingItem>> _pendingByTarget = new();
        private static readonly Dictionary<Entity, ChirpPayload> _attached = new();

        // Deterministic token → payload
        private static ulong _nextToken = 1; // 0 reserved
        private static readonly Dictionary<ulong, ChirpPayload> _byToken = new();

        // -------- Token/marker helpers --------
        public static Entity CreateMarker(EntityManager em, Entity finalTarget, out ulong token)
        {
            return CreateMarker(em, finalTarget, Entity.Null, Entity.Null, out token);
        }

        public static Entity CreateMarker(EntityManager em, Entity finalTarget, Entity finalTarget2, out ulong token)
        {
            return CreateMarker(em, finalTarget, finalTarget2, Entity.Null, out token);
        }

        public static Entity CreateMarker(EntityManager em, Entity finalTarget, Entity finalTarget2, Entity finalTarget3, out ulong token)
        {
            lock (_lock) { token = _nextToken++; }

            var e = em.CreateEntity(typeof(CustomChirps.Components.CustomChirpMarker));
            em.SetComponentData(e, new CustomChirps.Components.CustomChirpMarker
            {
                Token = token,
                FinalTarget = finalTarget,
                FinalTarget2 = finalTarget2,
                FinalTarget3 = finalTarget3
            });
            return e;
        }

        public static void AddPendingByToken(ulong token, in ChirpPayload payload)
        {
            lock (_lock) { _byToken[token] = payload; }
        }

        public static bool TryConsumeByMarker(EntityManager em, Entity chirp, out ChirpPayload payload)
        {
            payload = default;

            if (!em.HasBuffer<Game.Triggers.ChirpEntity>(chirp))
                return false;

            var links = em.GetBuffer<Game.Triggers.ChirpEntity>(chirp);
            for (int i = 0; i < links.Length; i++)
            {
                var cand = links[i].m_Entity;
                if (cand == Entity.Null || !em.Exists(cand)) continue;

                if (em.HasComponent<CustomChirps.Components.CustomChirpMarker>(cand))
                {
                    var marker = em.GetComponentData<CustomChirps.Components.CustomChirpMarker>(cand);

                    bool found;
                    lock (_lock) { found = _byToken.Remove(marker.Token, out payload); }
                    if (!found)
                    {
                        if (!em.HasComponent<Deleted>(chirp)) em.AddComponent<Deleted>(chirp);
                        em.DestroyEntity(cand);
                        return false;
                    }

                    // Native index zero is the sender. Keep exact requested
                    // slots, including null holes and duplicate entities.
                    SetCustomLinks(em, chirp, in payload);

                    em.DestroyEntity(cand);
                    return true;
                }
            }
            return false;
        }

        // -------- Legacy pending paths (unchanged) --------
        public static void EnqueuePending(Entity prefab, in ChirpPayload payload)
        {
            if (prefab == Entity.Null) return;
            lock (_lock)
            {
                var item = new PendingItem { Prefab = prefab, Payload = payload, Ticket = _nextTicket++ };
                _pending.Add(item);

                if (payload.Target != Entity.Null)
                {
                    if (!_pendingByTarget.TryGetValue(payload.Target, out var list))
                        _pendingByTarget[payload.Target] = list = new List<PendingItem>(2);
                    list.Add(item);
                }
            }
        }

        public static bool TryDequeueForTarget(Entity target, out ChirpPayload payload)
        {
            lock (_lock)
            {
                if (target != Entity.Null && _pendingByTarget.TryGetValue(target, out var list) && list.Count > 0)
                {
                    int bestIdx = 0;
                    ulong bestTicket = list[0].Ticket;
                    for (int i = 1; i < list.Count; i++)
                        if (list[i].Ticket < bestTicket) { bestIdx = i; bestTicket = list[i].Ticket; }

                    var chosen = list[bestIdx];
                    list.RemoveAt(bestIdx);
                    if (list.Count == 0) _pendingByTarget.Remove(target);

                    for (int i = 0; i < _pending.Count; i++)
                        if (_pending[i].Ticket == chosen.Ticket) { _pending.RemoveAt(i); break; }

                    payload = chosen.Payload;
                    return true;
                }
                payload = default;
                return false;
            }
        }

        public static bool TryDequeueForPrefab(Entity prefab, out ChirpPayload payload)
        {
            lock (_lock)
            {
                for (int i = 0; i < _pending.Count; i++)
                {
                    if (_pending[i].Prefab == prefab)
                    {
                        payload = RemovePendingAt(i).Payload;
                        return true;
                    }
                }
                payload = default;
                return false;
            }
        }

        public static bool TryDequeueBestMatchConsideringVariants(
            EntityManager em, Entity instanceChirpPrefab, Entity sender, Entity target, out ChirpPayload payload)
        {
            lock (_lock)
            {
                int bestIndex = -1;
                int bestScore = -1;
                ulong bestTicket = ulong.MaxValue;

                for (int i = 0; i < _pending.Count; i++)
                {
                    var item = _pending[i];
                    bool prefabMatches = item.Prefab == instanceChirpPrefab;

                    if (!prefabMatches && em.HasBuffer<Game.Prefabs.TriggerChirpData>(item.Prefab))
                    {
                        var buf = em.GetBuffer<Game.Prefabs.TriggerChirpData>(item.Prefab, true);
                        for (int k = 0; k < buf.Length; k++)
                            if (buf[k].m_Chirp == instanceChirpPrefab) { prefabMatches = true; break; }
                    }

                    if (!prefabMatches) continue;

                    int score = 0;
                    if (item.Payload.Target != Entity.Null && target != Entity.Null && item.Payload.Target == target) score += 2;
                    if (item.Payload.Sender != Entity.Null && sender != Entity.Null && item.Payload.Sender == sender) score += 1;

                    if (score > bestScore || (score == bestScore && item.Ticket < bestTicket))
                    {
                        bestScore = score; bestTicket = item.Ticket; bestIndex = i;
                    }
                }

                if (bestIndex >= 0)
                {
                    payload = RemovePendingAt(bestIndex).Payload;
                    return true;
                }

                payload = default;
                return false;
            }
        }

        // -------- Per-instance attachment for UI --------
        public static void RememberAttached(Entity instance, in ChirpPayload payload)
        {
            if (instance == Entity.Null) return;
            lock (_lock) { _attached[instance] = payload; }
        }

        public static bool TryGetAttached(Entity instance, out ChirpPayload payload)
        {
            lock (_lock) { return _attached.TryGetValue(instance, out payload); }
        }

        public static void Forget(Entity instance)
        {
            if (instance == Entity.Null) return;
            lock (_lock) { _attached.Remove(instance); }
        }

        public static void Clear()
        {
            lock (_lock)
            {
                _pending.Clear();
                _pendingByTarget.Clear();
                _attached.Clear();
                _byToken.Clear();
                _nextTicket = 0;
                // Do not reuse a token while an old native queue/marker can
                // still exist in the same process during a session change.
            }
        }

        public static ChirpPayload[] GetPendingAndAttachedPayloads()
        {
            lock (_lock) return _pending.Select(item => item.Payload).Concat(_byToken.Values).Concat(_attached.Values).ToArray();
        }

        public static void Prune(EntityManager em)
        {
            lock (_lock)
            {
                foreach (var entity in _attached.Keys.ToArray())
                    if (!em.Exists(entity) || em.HasComponent<Deleted>(entity)) _attached.Remove(entity);
                for (int i = _pending.Count - 1; i >= 0; i--)
                    if (!em.Exists(_pending[i].Prefab) || em.HasComponent<Deleted>(_pending[i].Prefab)) RemovePendingAt(i);
            }
        }

        public static void CancelToken(ulong token) { lock (_lock) _byToken.Remove(token); }

        public static void SetCustomLinks(EntityManager em, Entity chirp, in ChirpPayload payload)
        {
            if (!em.HasBuffer<Game.Triggers.ChirpEntity>(chirp)) return;
            var links = em.GetBuffer<Game.Triggers.ChirpEntity>(chirp);
            // A legacy payload may queue its sender change through an ECB;
            // that write need not have played back before links are normalized.
            var sender = LiveTarget(em, payload.Sender);
            if (sender == Entity.Null && em.HasComponent<Game.Triggers.Chirp>(chirp))
                sender = em.GetComponentData<Game.Triggers.Chirp>(chirp).m_Sender;
            links.Clear();
            links.Add(new Game.Triggers.ChirpEntity(sender));
            // Empty slots are intentional. Even a deleted last target must
            // leave LINK_3 mapped to an empty native link instead of another
            // entity or an unresolved placeholder after save/load.
            links.Add(new Game.Triggers.ChirpEntity(LiveTarget(em, payload.Target)));
            links.Add(new Game.Triggers.ChirpEntity(LiveTarget(em, payload.Target2)));
            links.Add(new Game.Triggers.ChirpEntity(LiveTarget(em, payload.Target3)));
        }

        private static Entity LiveTarget(EntityManager em, Entity target)
            => target != Entity.Null && em.Exists(target) && !em.HasComponent<Deleted>(target) &&
                !em.HasComponent<Temp>(target) ? target : Entity.Null;

        private static PendingItem RemovePendingAt(int index)
        {
            var item = _pending[index];
            _pending.RemoveAt(index);
            if (item.Payload.Target != Entity.Null && _pendingByTarget.TryGetValue(item.Payload.Target, out var list))
            {
                list.RemoveAll(candidate => candidate.Ticket == item.Ticket);
                if (list.Count == 0) _pendingByTarget.Remove(item.Payload.Target);
            }
            return item;
        }

        private static void AddUniqueLink(DynamicBuffer<Game.Triggers.ChirpEntity> links, Entity target)
        {
            if (target == Entity.Null)
                return;

            for (int i = 0; i < links.Length; i++)
            {
                if (links[i].m_Entity == target)
                    return;
            }

            links.Add(new Game.Triggers.ChirpEntity(target));
        }
    }
}
