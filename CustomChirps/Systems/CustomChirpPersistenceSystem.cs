using System;
using System.Collections.Generic;
using Colossal.Serialization.Entities;
using CustomChirps.Components;
using CustomChirps.Utils;
using Game;
using Game.Common;
using Game.Serialization;
using Game.Tools;
using Game.Simulation;
using Unity.Collections;
using Unity.Entities;

namespace CustomChirps.Systems
{
    public partial class CustomChirpPersistenceSystem : GameSystemBase, IPreSerialize
    {
        private EntityQuery m_NewCustom;
        private EntityQuery m_SavedCustom;
        private EntityQuery m_LiveCustom;
        private SimulationSystem m_Simulation;
        private bool m_RestorePending = true;
        private uint m_LastPrune;
        private bool m_HasPruned;
        private int m_PrunePasses;
        private int m_LastImageVersion;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Simulation = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_NewCustom = GetEntityQuery(ComponentType.ReadOnly<Game.Triggers.Chirp>(), ComponentType.ReadOnly<ModChirpText>(),
                ComponentType.Exclude<SavedCustomChirp>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            m_SavedCustom = GetEntityQuery(ComponentType.ReadOnly<Game.Triggers.Chirp>(), ComponentType.ReadOnly<SavedCustomChirp>(),
                ComponentType.ReadOnly<SavedCustomChirpByte>(), ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
            m_LiveCustom = GetEntityQuery(ComponentType.ReadOnly<Game.Triggers.Chirp>(), ComponentType.ReadOnly<ModChirpText>(),
                ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            m_RestorePending = true;
            m_HasPruned = false;
            m_PrunePasses = 0;
            base.OnGamePreload(purpose, mode);
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            m_RestorePending = true;
            RestoreSaved();
        }

        protected override void OnUpdate()
        {
            RestoreSaved();
            CaptureNew();
            uint frame = m_Simulation.frameIndex;
            if (!m_HasPruned || frame < m_LastPrune || frame - m_LastPrune >= 256 ||
                ++m_PrunePasses >= 256 || m_LastImageVersion != CustomChirpImageSourceRegistry.Version)
            {
                m_LastPrune = frame;
                m_HasPruned = true;
                m_PrunePasses = 0;
                PruneText();
                m_LastImageVersion = CustomChirpImageSourceRegistry.Version;
            }
        }

        public void PreSerialize(Context context)
        {
            Dependency.Complete();
            RestoreSaved();
            CaptureNew();
        }

        private void CaptureNew()
        {
            if (m_NewCustom.IsEmptyIgnoreFilter) return;
            using (var entities = m_NewCustom.ToEntityArray(Allocator.Temp))
                foreach (Entity chirp in entities)
                {
                    string key = EntityManager.GetComponentData<ModChirpText>(chirp).Key.ToString();
                    if (!RuntimeChirpLocalization.TryGetValue(key, out string text)) continue;
                    string name = EntityManager.HasComponent<OverrideSender>(chirp)
                        ? EntityManager.GetComponentData<OverrideSender>(chirp).Name.ToString() : string.Empty;
                    string image = string.Empty;
                    if (CustomChirpPayloadCodec.TryGetPortraitToken(key, out var token))
                        CustomChirpImageSourceRegistry.TryResolve(token, out image);
                    byte[] bytes;
                    SavedCustomChirp metadata;
                    try { bytes = CustomChirpPayloadCodec.Encode(key, name, text, image, out metadata); }
                    catch (System.Text.EncoderFallbackException) { continue; }
                    EntityManager.AddComponentData(chirp, metadata);
                    var savedBytes = EntityManager.HasBuffer<SavedCustomChirpByte>(chirp)
                        ? EntityManager.GetBuffer<SavedCustomChirpByte>(chirp) : EntityManager.AddBuffer<SavedCustomChirpByte>(chirp);
                    savedBytes.ResizeUninitialized(bytes.Length);
                    for (int i = 0; i < bytes.Length; i++) savedBytes[i] = new SavedCustomChirpByte { Value = bytes[i] };
                }
        }

        private void RestoreSaved()
        {
            if (!m_RestorePending) return;
            m_RestorePending = false;
            using (var entities = m_SavedCustom.ToEntityArray(Allocator.Temp))
                foreach (Entity chirp in entities)
                {
                    var metadata = EntityManager.GetComponentData<SavedCustomChirp>(chirp);
                    var buffer = EntityManager.GetBuffer<SavedCustomChirpByte>(chirp, true);
                    byte[] bytes = new byte[buffer.Length];
                    for (int i = 0; i < bytes.Length; i++) bytes[i] = buffer[i].Value;
                    if (!CustomChirpPayloadCodec.TryDecode(in metadata, bytes, out string key, out string name,
                        out string text, out string image)) continue;
                    RuntimeChirpLocalization.Add(key, text);
                    var runtimeText = new ModChirpText { Key = new FixedString512Bytes(key) };
                    if (EntityManager.HasComponent<ModChirpText>(chirp)) EntityManager.SetComponentData(chirp, runtimeText);
                    else EntityManager.AddComponentData(chirp, runtimeText);
                    if (name.Length > 0)
                    {
                        var sender = new OverrideSender { Name = new FixedString128Bytes(name) };
                        if (EntityManager.HasComponent<OverrideSender>(chirp)) EntityManager.SetComponentData(chirp, sender);
                        else EntityManager.AddComponentData(chirp, sender);
                    }
                    if (!string.IsNullOrEmpty(image) && CustomChirpPayloadCodec.TryGetPortraitToken(key, out var token))
                        CustomChirpImageSourceRegistry.Restore(token, image);
                    // Do not mark Created/Updated: loading history is not a new notification.
                }
        }

        private void PruneText()
        {
            var retained = new HashSet<string>(StringComparer.Ordinal);
            using (var chirps = m_LiveCustom.ToEntityArray(Allocator.Temp))
                foreach (Entity chirp in chirps)
                    retained.Add(EntityManager.GetComponentData<ModChirpText>(chirp).Key.ToString());
            foreach (var payload in RuntimeChirpTextBus.GetPendingAndAttachedPayloads()) retained.Add(payload.Key.ToString());
            RuntimeChirpLocalization.Retain(retained);
            var portraits = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in retained)
                if (CustomChirpPayloadCodec.TryGetPortraitToken(key, out var token)) portraits.Add(token);
            CustomChirpImageSourceRegistry.Retain(portraits);
        }
    }
}
