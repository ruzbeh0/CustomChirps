// Mod.cs  (only the middle changed; rest is your file)
using Colossal.IO.AssetDatabase;
using Colossal.Logging;

using Game;
using Game.Common;
using Game.Modding;
using Game.Prefabs;
using Game.SceneFlow;
using Game.Serialization;
using Game.Triggers;
using Game.UI.InGame;
using HarmonyLib;

using System;
using System.Linq;
using System.Reflection;

using Unity.Entities;

namespace CustomChirps
{
    public class Mod : IMod
    {
        public static readonly string harmonyID = "CustomChirps";
        public static ILog log = LogManager.GetLogger($"{nameof(CustomChirps)}.{nameof(Mod)}").SetShowsErrorsInUI(false);

        // Provide these later when your assets load:
        public static PrefabBase OtherModChirperAccountPrefab;
        public static PrefabBase ChirpPrefab;
        public static int VanillaKeepPercent = 0;
        public static Setting m_Setting;
        private GameManager m_GameManager;

        public void OnLoad(UpdateSystem updateSystem)
        {
            log.Info(nameof(OnLoad));
            Utils.ChirperPatchContracts.Validate();
            Systems.CustomChirpApiSystem.SetAcceptingRequests(false);
            ResetRuntimeState();

            if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
                log.Info($"Current mod asset at {asset.path}");

            m_Setting = new Setting(this);
            m_Setting.RegisterInOptionsUI();
            GameManager.instance.localizationManager.AddSource("en-US", new LocaleEN(m_Setting));
            AssetDatabase.global.LoadSettings(nameof(CustomChirps), m_Setting, new Setting(this));

            // Consume API requests, create native chirps, then attach custom payloads
            // before the UI phase caches their sender and target links.
            updateSystem.UpdateAfter<CustomChirps.Systems.CustomChirpSpawnerSystem,
                                     ModificationEndBarrier>(SystemUpdatePhase.ModificationEnd);

            updateSystem.UpdateBefore<Systems.CustomChirpApiSystem, CreateChirpSystem>(SystemUpdatePhase.ModificationEnd);
            updateSystem.UpdateAfter<Systems.CustomChirpPersistenceSystem,
                Systems.CustomChirpSpawnerSystem>(SystemUpdatePhase.ModificationEnd);
            updateSystem.UpdateBefore<PreSerialize<Systems.CustomChirpPersistenceSystem>>(SystemUpdatePhase.Serialize);
            updateSystem.UpdateAt<CustomChirps.Systems.CustomChirpImageSourceUISystem>(SystemUpdatePhase.UIUpdate);


            var harmony = new Harmony(harmonyID);
            // Harmony.DEBUG = true;
            try
            {
                harmony.PatchAll(typeof(Mod).Assembly);
            }
            catch
            {
                harmony.UnpatchAll(harmonyID);
                throw;
            }

            m_GameManager = GameManager.instance;
            if (m_GameManager != null)
            {
                m_GameManager.onGamePreload += OnGamePreload;
                m_GameManager.onGameLoadingComplete += OnGameLoadingComplete;
            }
            Systems.CustomChirpApiSystem.SetAcceptingRequests(true);


            var patchedMethods = harmony.GetPatchedMethods().ToArray();
            log.Info($"Plugin {harmonyID} made patches! Patched methods: " + patchedMethods.Length);
            foreach (var patchedMethod in patchedMethods)
                log.Info($"Patched: {patchedMethod.DeclaringType?.FullName}.{patchedMethod.Name}");

        }

        public void OnDispose()
        {
            log.Info(nameof(OnDispose));
            if (m_GameManager != null)
            {
                m_GameManager.onGamePreload -= OnGamePreload;
                m_GameManager.onGameLoadingComplete -= OnGameLoadingComplete;
                m_GameManager = null;
            }
            Systems.CustomChirpApiSystem.SetAcceptingRequests(false);
            ResetRuntimeState();
            new Harmony(harmonyID).UnpatchAll(harmonyID);
            if (m_Setting != null)
            {
                m_Setting.UnregisterInOptionsUI();
                m_Setting = null;
            }
        }

        private void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            Systems.CustomChirpApiSystem.SetAcceptingRequests(false);
            ResetRuntimeState();
        }

        private void OnGameLoadingComplete(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
            => Systems.CustomChirpApiSystem.SetAcceptingRequests(mode == GameMode.Game);

        private static void ResetRuntimeState()
        {
            Systems.CustomChirpApiSystem.ResetForSession(false);
            Utils.RuntimeChirpLocalization.Clear();
        }
    }
}
