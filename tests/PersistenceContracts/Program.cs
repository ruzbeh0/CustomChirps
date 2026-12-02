using System.Reflection;
using System.Reflection.Emit;

if (args.Length != 2) throw new ArgumentException("Supply installed Managed folder and freshly built CustomChirps.dll.");
string managed = Path.GetFullPath(args[0]);
AppDomain.CurrentDomain.AssemblyResolve += (_, request) =>
{
    string path = Path.Combine(managed, new AssemblyName(request.Name).Name + ".dll");
    return File.Exists(path) ? Assembly.LoadFrom(path) : null;
};
Assembly game = Assembly.LoadFrom(Path.Combine(managed, "Game.dll"));
Assembly mod = Assembly.LoadFrom(Path.GetFullPath(args[1]));
const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
Type metadata = mod.GetType("CustomChirps.Components.SavedCustomChirp", true);
Type data = mod.GetType("CustomChirps.Components.SavedCustomChirpByte", true);
Type codec = mod.GetType("CustomChirps.Utils.CustomChirpPayloadCodec", true);
Type system = mod.GetType("CustomChirps.Systems.CustomChirpPersistenceSystem", true);
int checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    checks++;
}
bool Implements(Type type, string name) => type.GetInterfaces().Any(i => i.FullName == name);
Check(Implements(metadata, "Colossal.Serialization.Entities.ISerializable"), "Saved metadata is registered with actual game serialization interface");
Check(Implements(data, "Colossal.Serialization.Entities.ISerializable") && Implements(data, "Unity.Entities.IBufferElementData"),
    "Variable byte payload is a serializable ECS buffer");
Check(metadata.GetFields(all).Where(f => !f.IsStatic).All(f => f.FieldType == typeof(int)),
    "Owned payload metadata does not duplicate native entity reference ownership");
Check(Implements(game.GetType("Game.Triggers.Chirp", true), "Colossal.Serialization.Entities.ISerializable") &&
    Implements(game.GetType("Game.Triggers.ChirpEntity", true), "Colossal.Serialization.Entities.ISerializable"),
    "Installed game serializes native sender and link components");
Check((int)codec.GetField("Version", all).GetRawConstantValue() == 1, "Owned byte layout declares its version");
Check(Implements(system, "Game.Serialization.IPreSerialize"), "Persistence has a pre-save capture contract");
Check(IlCalls.Read(system.GetMethod("PreSerialize", all)).Any(m => m.Name == "CaptureNew"),
    "Saving captures newly attached payloads without waiting for a scheduled frame");
Check(IlCalls.Read(system.GetMethod("OnGameLoadingComplete", all)).Any(m => m.Name == "RestoreSaved"),
    "Loaded history is rehydrated on actual loading-complete hook");
Check(system.GetMethod("OnGamePreload", all).DeclaringType == system, "Preload re-arms restoration across cities");
var restore = IlCalls.Read(system.GetMethod("RestoreSaved", all));
Check(restore.Any(m => m.DeclaringType?.FullName == "CustomChirps.Utils.RuntimeChirpLocalization" && m.Name == "Add"),
    "Restored messages recover the runtime text mapping");
Check(restore.Any(m => m.DeclaringType?.FullName == "CustomChirps.Systems.CustomChirpImageSourceRegistry" && m.Name == "Restore"),
    "Restored portrait keys recover their original token mapping");
var writes = restore.OfType<MethodInfo>().Where(m => m.IsGenericMethod &&
    (m.Name.StartsWith("AddComponent") || m.Name == "SetComponentData")).SelectMany(m => m.GetGenericArguments()).ToArray();
Check(writes.All(t => t.FullName == "CustomChirps.Components.ModChirpText" || t.FullName == "CustomChirps.Components.OverrideSender"),
    "Restore writes only runtime custom components, never native Created/Updated/chirp data");
Check(!restore.Any(m => m.Name == "PostChirp" || m.Name == "PostChirpFromEntity" || m.Name == "EventBegin"),
    "Loading saved history does not replay posting or notification APIs");
Check(IlCalls.Read(system.GetMethod("PruneText", all)).Any(m => m.Name == "GetPendingAndAttachedPayloads"),
    "Retention includes pending payloads that have no native chirp yet");
Console.WriteLine($"PASS: {checks} actual compiled persistence/native serialization contracts; no Unity world or save round trip executed.");

static class IlCalls
{
    private static readonly Dictionary<ushort, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null)).ToDictionary(c => unchecked((ushort)c.Value));

    internal static List<MethodBase> Read(MethodBase method)
    {
        var result = new List<MethodBase>();
        byte[] bytes = method.GetMethodBody().GetILAsByteArray();
        for (int offset = 0; offset < bytes.Length;)
        {
            ushort code = bytes[offset++];
            if (code == 0xfe) code = (ushort)(0xfe00 | bytes[offset++]);
            var op = Codes[code];
            switch (op.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.InlineMethod:
                    result.Add(method.Module.ResolveMethod(BitConverter.ToInt32(bytes, offset), method.DeclaringType.GetGenericArguments(),
                        method.IsGenericMethod ? method.GetGenericArguments() : Type.EmptyTypes));
                    offset += 4; break;
                case OperandType.InlineSwitch:
                    int count = BitConverter.ToInt32(bytes, offset); offset += 4 + count * 4; break;
                case OperandType.InlineI8:
                case OperandType.InlineR: offset += 8; break;
                case OperandType.InlineVar: offset += 2; break;
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineVar: offset++; break;
                default: offset += 4; break;
            }
        }
        return result;
    }
}
