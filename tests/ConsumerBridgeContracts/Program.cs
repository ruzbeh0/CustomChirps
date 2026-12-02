using System.Reflection;

if (args.Length != 5) throw new ArgumentException("Supply Managed, CustomChirps.dll, Time2Work.dll, SocialTrips.dll and Elections.dll.");
string managed = Path.GetFullPath(args[0]);
string customPath = Path.GetFullPath(args[1]);
AppDomain.CurrentDomain.AssemblyResolve += (_, request) =>
{
    string name = new AssemblyName(request.Name).Name + ".dll";
    foreach (string directory in new[] { managed, Path.GetDirectoryName(customPath) })
    {
        string path = Path.Combine(directory, name);
        if (File.Exists(path)) return Assembly.LoadFrom(path);
    }
    return null;
};
Assembly provider = Assembly.LoadFrom(customPath);
Type api = provider.GetType("CustomChirps.Systems.CustomChirpApiSystem", true);
Type departments = provider.GetType("CustomChirps.Systems.DepartmentAccount", true);
const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
int checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
}
Check(api.GetMethods(flags).Any(m => m.Name == "PostChirp" && m.GetParameters().Length == 4), "Standard posting contract exists");
foreach (var profile in new[]
{
    (Path: args[2], Bridge: "Time2Work.Bridge.CustomChirpsBridge", Enum: "Time2Work.Bridge.DepartmentAccountBridge"),
    (Path: args[3], Bridge: "SocialTrips.Bridge.CustomChirpsBridge", Enum: (string)null),
    (Path: args[4], Bridge: "Elections.Bridge.CustomChirpsBridge", Enum: "Elections.Bridge.DepartmentAccountBridge")
})
{
    Assembly consumer = Assembly.LoadFrom(Path.GetFullPath(profile.Path));
    Type bridge = consumer.GetType(profile.Bridge, true);
    var available = bridge.GetProperty("IsAvailable", flags);
    Check(available != null && (bool)available.GetValue(null), $"Actual {consumer.GetName().Name} bridge resolves the new API");
    var slots = bridge.GetFields(flags).Where(f => f.FieldType == typeof(MethodInfo) || typeof(Delegate).IsAssignableFrom(f.FieldType)).ToArray();
    Check(slots.Length > 0, "Consumer exposes cached reflection/delegate slots for inspection");
    foreach (var slot in slots)
        Check(slot.GetValue(null) != null, $"Required current API slot binds: {consumer.GetName().Name}.{slot.Name}");
    if (profile.Enum != null)
    {
        Type mirror = consumer.GetType(profile.Enum, true);
        foreach (string name in Enum.GetNames(mirror))
            Check(Enum.IsDefined(departments, name) && Convert.ToInt32(Enum.Parse(departments, name)) == Convert.ToInt32(Enum.Parse(mirror, name)),
                "Department names and values remain compatible: " + name);
    }
    Check(!consumer.GetReferencedAssemblies().Any(a => a.Name == "CustomChirps"), "Consumer remains a soft dependency");
}
Console.WriteLine($"PASS: {checks} actual compiled RT/SocialTrips/Elections API-binding and department checks; no posting methods or Unity world executed.");
