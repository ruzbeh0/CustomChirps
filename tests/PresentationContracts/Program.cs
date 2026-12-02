using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using CustomChirps.Utils;

internal static class Program
{
    static int Main(string[] args)
    {
        string managed = args.Length == 0 ? @"C:\Program Files (x86)\Steam\steamapps\common\Cities Skylines II\Cities2_Data\Managed" : args[0];
        AppDomain.CurrentDomain.AssemblyResolve += (_, request) =>
        {
            string path = Path.Combine(managed, new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        return Run(args.Length > 1 ? args[1] : null);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Run(string compiledMod)
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name);
            checks++;
        }
        foreach (bool hide in new[] { false, true })
        foreach (bool suppress in new[] { false, true })
        foreach (string key in new[] { "customchirps:test", "Chirper.GOOD_EDUCATION:0", "customchirpsOther:0", null })
        {
            bool custom = key == "customchirps:test";
            Check(ChirpPresentationPolicy.ShowInPanel(key, hide) == (custom || !hide),
                "Panel-only setting affects feed selection independently of notifications");
            Check(ChirpPresentationPolicy.PublishNotification(key, suppress) == (custom || !suppress),
                "Popup-only setting affects notifications independently of the feed");
            Check(ChirpPresentationPolicy.ConsumeCreated(key, suppress) == (custom || suppress),
                "Only custom-published or deliberately suppressed events consume Created");
        }
        Check(!ChirpPresentationPolicy.IsCustom("CUSTOMCHIRPS:test"), "Custom namespace matching is ordinal and exact");
        Check(!ChirpPresentationPolicy.IsCustom("customchirps"), "A lookalike prefix is not a custom payload");

        ChirperPatchContracts.Validate();
        Check(ChirperPatchContracts.UpdateChirps.IsPrivate, "Installed panel hook resolves exact private signature");
        Check(ChirperPatchContracts.PublishAddedChirps.IsPrivate, "Installed publication hook resolves exact private signature");
        Check(ChirperPatchContracts.GetSortedChirps.IsPrivate, "Installed native sort helper resolves exact signature");
        Check(ChirperPatchContracts.BindSender.IsPrivate, "Installed sender hook resolves exact signature");
        Check(ChirperPatchContracts.LocalizationLookup.GetParameters()[1].IsOut, "Installed localization lookup retains out-string protocol");

        var nativeLink = typeof(Game.UI.InGame.ChirperUISystem).GetMethod("BindChirpLink",
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            new[] { typeof(Colossal.UI.Binding.IJsonWriter), typeof(Unity.Entities.Entity), typeof(int) }, null);
        var linkCalls = Il.Read(nativeLink);
        Check(linkCalls.Any(i => i.Member is MethodInfo m && m.Name == "GetName" &&
            m.GetParameters().Length == 2 && m.GetParameters()[1].ParameterType == typeof(bool)),
            "Native target-link formatting retains omit-brand name overload");
        Check(linkCalls.Any(i => i.Code == OpCodes.Ldc_I4_1), "Native link formatting requests omitBrand true");

        var nativeOrder = Il.Read(typeof(Game.Common.SystemOrder).GetMethod("Initialize"));
        Check(Registers(nativeOrder, "UpdateAt", "Game.Triggers.CreateChirpSystem", null, Game.SystemUpdatePhase.ModificationEnd),
            "Installed native creation runs in ModificationEnd");
        var nativeCreate = Il.Read(typeof(Game.Triggers.CreateChirpSystem).GetMethod("OnUpdate", BindingFlags.Instance | BindingFlags.NonPublic));
        Check(nativeCreate.Any(i => i.Member is FieldInfo f && f.Name == "m_ModificationBarrier" &&
            f.FieldType == typeof(Game.Common.ModificationEndBarrier)) &&
            nativeCreate.Any(i => i.Member is MethodInfo m && m.Name == "CreateCommandBuffer"),
            "Native creation defers entity playback to ModificationEndBarrier");
        Check(Registers(nativeOrder, "UpdateAt", "Game.UI.InGame.ChirpLinkSystem", null, Game.SystemUpdatePhase.UIUpdate) &&
            Registers(nativeOrder, "UpdateAt", "Game.UI.InGame.ChirperUISystem", null, Game.SystemUpdatePhase.UIUpdate),
            "Installed native link caching and presentation run in UIUpdate");

        if (compiledMod != null)
        {
            var mod = Assembly.LoadFrom(Path.GetFullPath(compiledMod));
            Check(mod.GetType("CustomChirps.UI.BindChirpSender_ClearTags_Prefix") == null,
                "Feed/sender binding no longer globally clears native Created and Updated tags");
            var prefix = mod.GetType("CustomChirps.UI.PublishAddedChirps_FilterPatch", true)
                .GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic);
            Check(mod.GetType("CustomChirps.UI.PublishAddedChirps_ClearTags_Postfix") == null,
                "There is no post-publication cleanup that could consume unpublished items");
            foreach (var method in new[] { prefix })
            {
                var code = Il.Read(method);
                Check(!Touches(code, "AddComponent", "Game.Common.Deleted"), "Popup filtering does not delete feed/history entities");
                Check(!Touches(code, "RemoveComponent", "Game.Common.Updated"), "Popup filtering does not suppress native like/refresh state");
                Check(Touches(code, "RemoveComponent", "Game.Common.Created"), "Successful/suppressed event consumption is restricted to Created");
            }
            Check(Il.Read(prefix).Any(i => i.Member is MethodInfo m && m.Name == "EventBegin") &&
                Il.Read(prefix).Any(i => i.Member is MethodInfo m && m.Name == "BindChirp"),
                "Selective publication uses native event binding and native chirp serializer");
            var sender = mod.GetType("CustomChirps.UI.ChirperSenderPatch", true)
                .GetMethod("Prefix", BindingFlags.Static | BindingFlags.Public);
            Check(!Il.Read(sender).Any(i => i.Member is MethodInfo m && m.Name == "RemoveComponent"),
                "Sender formatting has no publication-tag side effects");
            var onLoad = Il.Read(mod.GetType("CustomChirps.Mod", true).GetMethod("OnLoad"));
            Check(Registers(onLoad, "UpdateBefore", "CustomChirps.Systems.CustomChirpApiSystem",
                "Game.Triggers.CreateChirpSystem", Game.SystemUpdatePhase.ModificationEnd),
                "Compiled API queues requests before native creation in its actual phase");
            Check(Registers(onLoad, "UpdateAfter", "CustomChirps.Systems.CustomChirpSpawnerSystem",
                "Game.Common.ModificationEndBarrier", Game.SystemUpdatePhase.ModificationEnd),
                "Compiled spawner stamps payloads after entity playback before native UI caching");
            Check(!Registers(onLoad, "UpdateAfter", "CustomChirps.Systems.CustomChirpSpawnerSystem",
                "Game.Triggers.CreateChirpSystem", Game.SystemUpdatePhase.ModificationEnd),
                "Compiled spawner does not mistake scheduled creation for played-back entities");
            Check(Registers(onLoad, "UpdateAfter", "CustomChirps.Systems.CustomChirpPersistenceSystem",
                "CustomChirps.Systems.CustomChirpSpawnerSystem", Game.SystemUpdatePhase.ModificationEnd),
                "Compiled persistence captures final stamped custom payloads");
            var spawnerCreate = Il.Read(mod.GetType("CustomChirps.Systems.CustomChirpSpawnerSystem", true)
                .GetMethod("OnCreate", BindingFlags.Instance | BindingFlags.NonPublic));
            Check(Touches(spawnerCreate, "WithAll", "Game.Common.Created"),
                "Spawner processes fresh native chirps rather than rescanning retained ordinary history");
            var persistence = mod.GetType("CustomChirps.Systems.CustomChirpPersistenceSystem", true);
            var retain = Il.Read(persistence.GetMethod("PruneText", BindingFlags.Instance | BindingFlags.NonPublic));
            Check(retain.Any(i => i.Member is MethodInfo m && m.Name == "Retain" &&
                m.DeclaringType.FullName == "CustomChirps.Systems.CustomChirpImageSourceRegistry"),
                "Live and pending text owners also retain the corresponding portrait mappings");
            Check(Il.Read(persistence.GetMethod("OnUpdate", BindingFlags.Instance | BindingFlags.NonPublic))
                .Any(i => i.Member is FieldInfo f && f.Name == "m_PrunePasses"),
                "Portrait retention also progresses during a paused simulation frame");
        }
        Console.WriteLine($"PASS: {checks} presentation policy/installed metadata/compiled hook checks; no Unity world, UI events or Harmony installation.");
        return 0;
    }

    static bool Touches(List<Instruction> code, string method, string type)
        => code.Any(i => i.Member is MethodInfo m && m.Name == method && m.IsGenericMethod &&
            m.GetGenericArguments().Any(t => t.FullName == type));

    static bool Registers(List<Instruction> code, string method, string system, string anchor, Game.SystemUpdatePhase phase)
    {
        for (int index = 1; index < code.Count; index++)
        {
            if (code[index].Member is not MethodInfo call || call.DeclaringType != typeof(Game.UpdateSystem) ||
                call.Name != method || !call.IsGenericMethod || code[index - 1].Int32 != (int)phase) continue;
            var types = call.GetGenericArguments();
            if (types.Length == (anchor == null ? 1 : 2) && types[0].FullName == system &&
                (anchor == null || types[1].FullName == anchor)) return true;
        }
        return false;
    }
}

record Instruction(OpCode Code, MemberInfo Member = null, int? Int32 = null);

static class Il
{
    static readonly Dictionary<ushort, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null))
        .ToDictionary(c => unchecked((ushort)c.Value));

    internal static List<Instruction> Read(MethodBase method)
    {
        var bytes = method.GetMethodBody().GetILAsByteArray();
        var result = new List<Instruction>();
        for (int p = 0; p < bytes.Length;)
        {
            ushort value = bytes[p++];
            if (value == 0xfe) value = (ushort)(0xfe00 | bytes[p++]);
            var code = Codes[value];
            MemberInfo member = null;
            int? int32 = code == OpCodes.Ldc_I4_M1 ? -1 :
                value >= unchecked((ushort)OpCodes.Ldc_I4_0.Value) && value <= unchecked((ushort)OpCodes.Ldc_I4_8.Value)
                    ? value - unchecked((ushort)OpCodes.Ldc_I4_0.Value) : null;
            switch (code.OperandType)
            {
                case OperandType.InlineField:
                case OperandType.InlineMethod:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                    member = method.Module.ResolveMember(BitConverter.ToInt32(bytes, p), method.DeclaringType.GetGenericArguments(),
                        method.IsGenericMethod ? method.GetGenericArguments() : Type.EmptyTypes);
                    p += 4; break;
                case OperandType.InlineI: int32 = BitConverter.ToInt32(bytes, p); p += 4; break;
                case OperandType.InlineBrTarget:
                case OperandType.InlineSig:
                case OperandType.InlineString:
                case OperandType.ShortInlineR: p += 4; break;
                case OperandType.InlineI8:
                case OperandType.InlineR: p += 8; break;
                case OperandType.ShortInlineI: int32 = unchecked((sbyte)bytes[p++]); break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineVar: p++; break;
                case OperandType.InlineVar: p += 2; break;
                case OperandType.InlineSwitch: int count = BitConverter.ToInt32(bytes, p); p += 4 + count * 4; break;
                case OperandType.InlineNone: break;
                default: throw new InvalidOperationException(code.ToString());
            }
            result.Add(new Instruction(code, member, int32));
        }
        return result;
    }
}
