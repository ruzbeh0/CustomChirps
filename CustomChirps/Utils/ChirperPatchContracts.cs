using System;
using System.Reflection;
using Colossal.Localization;
using Colossal.UI.Binding;
using Game.UI;
using Game.UI.InGame;
using HarmonyLib;
using Unity.Collections;
using Unity.Entities;

namespace CustomChirps.Utils
{
    public static class ChirperPatchContracts
    {
        internal static readonly MethodInfo UpdateChirps = AccessTools.DeclaredMethod(typeof(ChirperUISystem), "UpdateChirps", new[] { typeof(IJsonWriter) });
        internal static readonly MethodInfo PublishAddedChirps = AccessTools.DeclaredMethod(typeof(ChirperUISystem), "PublishAddedChirps", Type.EmptyTypes);
        internal static readonly MethodInfo GetSortedChirps = AccessTools.DeclaredMethod(typeof(ChirperUISystem), "GetSortedChirps", new[] { typeof(EntityQuery) });
        internal static readonly MethodInfo GetMessageID = AccessTools.DeclaredMethod(typeof(ChirperUISystem), "GetMessageID", new[] { typeof(Entity) });
        internal static readonly MethodInfo BindSender = AccessTools.DeclaredMethod(typeof(ChirperUISystem), "BindChirpSender", new[] { typeof(IJsonWriter), typeof(Entity) });
        internal static readonly MethodInfo LocalizationLookup = AccessTools.DeclaredMethod(typeof(LocalizationDictionary), "TryGetValue", new[] { typeof(string), typeof(string).MakeByRefType() });
        internal static readonly FieldInfo Chirps = AccessTools.Field(typeof(ChirperUISystem), "m_ChirpQuery");
        internal static readonly FieldInfo CreatedChirps = AccessTools.Field(typeof(ChirperUISystem), "m_CreatedChirpQuery");
        internal static readonly FieldInfo AddedBinding = AccessTools.Field(typeof(ChirperUISystem), "m_ChirpAddedBinding");

        public static void Validate()
        {
            RequireMethod(UpdateChirps, typeof(void), "UpdateChirps");
            RequireMethod(PublishAddedChirps, typeof(void), "PublishAddedChirps");
            RequireMethod(GetSortedChirps, typeof(NativeArray<Entity>), "GetSortedChirps");
            RequireMethod(GetMessageID, typeof(string), "GetMessageID");
            RequireMethod(BindSender, typeof(void), "BindChirpSender");
            RequireMethod(LocalizationLookup, typeof(bool), "LocalizationDictionary.TryGetValue");
            RequireField(Chirps, typeof(EntityQuery), "m_ChirpQuery");
            RequireField(CreatedChirps, typeof(EntityQuery), "m_CreatedChirpQuery");
            RequireField(AddedBinding, typeof(RawEventBinding), "m_ChirpAddedBinding");
            RequireMethod(AccessTools.DeclaredMethod(typeof(ChirperUISystem), "BindChirp", new[] { typeof(IJsonWriter), typeof(Entity), typeof(bool) }), typeof(void), "BindChirp");
            RequireMethod(AccessTools.DeclaredMethod(typeof(ChirperUISystem), "BindChirpLink", new[] { typeof(IJsonWriter), typeof(Entity), typeof(NameSystem.Name) }), typeof(void), "BindChirpLink");
        }

        internal static NativeArray<Entity> Sort(ChirperUISystem system, EntityQuery query)
            => (NativeArray<Entity>)GetSortedChirps.Invoke(system, new object[] { query });

        private static void RequireMethod(MethodInfo method, Type result, string name)
        {
            if (method == null || method.IsStatic || method.ReturnType != result)
                throw new MissingMethodException(typeof(ChirperUISystem).FullName, name);
        }

        private static void RequireField(FieldInfo field, Type type, string name)
        {
            if (field == null || field.FieldType != type)
                throw new MissingFieldException(typeof(ChirperUISystem).FullName, name);
        }
    }
}
