using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using CustomChirps.Components;
using CustomChirps.Utils;

internal static class Program
{
    private static int Main(string[] args)
    {
        string managed = args.Length == 0 ? @"C:\Program Files (x86)\Steam\steamapps\common\Cities Skylines II\Cities2_Data\Managed" : args[0];
        AppDomain.CurrentDomain.AssemblyResolve += (_, request) =>
        {
            string path = Path.Combine(managed, new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        return Run();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run()
    {
        int checks = 0;
        void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
            checks++;
        }
        const string key = "customchirps:portraitimg:img_saved_token:unique";
        string text = "Olá, citizen 👋 {LINK_1}\n" + new string('x', 18000);
        const string name = "Câmara municipal";
        const string image = "coui://customchirps/portraits/ação.jpg";
        byte[] bytes = CustomChirpPayloadCodec.Encode(key, name, text, image, out var metadata);
        Check(CustomChirpPayloadCodec.TryDecode(in metadata, bytes, out var a, out var b, out var c, out var d),
            "Saved payload decodes");
        Check(a == key && b == name && c == text && d == image, "Unicode, links, long text and portrait source round-trip without truncation");
        Check(metadata.TextBytes > 18000 && bytes.Length == metadata.KeyBytes + metadata.SenderNameBytes + metadata.TextBytes + metadata.PortraitSourceBytes,
            "Metadata counts UTF-8 bytes rather than UTF-16 characters");
        var plainBytes = CustomChirpPayloadCodec.Encode("customchirps:plain", null, null, null, out var plain);
        Check(CustomChirpPayloadCodec.TryDecode(in plain, plainBytes, out a, out b, out c, out d) && b == "" && c == "" && d == "",
            "Optional absent name/text/image values remain empty");
        var invalid = metadata; invalid.Version++;
        Check(!CustomChirpPayloadCodec.TryDecode(in invalid, bytes, out _, out _, out _, out _), "Unknown future schema is rejected");
        invalid = metadata; invalid.KeyBytes = -1;
        Check(!CustomChirpPayloadCodec.TryDecode(in invalid, bytes, out _, out _, out _, out _), "Negative key length is rejected");
        invalid = metadata; invalid.SenderNameBytes = -1;
        Check(!CustomChirpPayloadCodec.TryDecode(in invalid, bytes, out _, out _, out _, out _), "Negative name length is rejected");
        invalid = metadata; invalid.TextBytes = -1;
        Check(!CustomChirpPayloadCodec.TryDecode(in invalid, bytes, out _, out _, out _, out _), "Negative text length is rejected");
        invalid = metadata; invalid.PortraitSourceBytes = -1;
        Check(!CustomChirpPayloadCodec.TryDecode(in invalid, bytes, out _, out _, out _, out _), "Negative image length is rejected");
        invalid = metadata; invalid.KeyBytes = 510;
        Check(!CustomChirpPayloadCodec.TryDecode(in invalid, bytes, out _, out _, out _, out _), "Runtime-key fixed-string capacity is respected");
        invalid = metadata; invalid.SenderNameBytes = 126;
        Check(!CustomChirpPayloadCodec.TryDecode(in invalid, bytes, out _, out _, out _, out _), "Runtime sender-name capacity is respected");
        invalid = metadata; invalid.TextBytes = int.MaxValue;
        Check(!CustomChirpPayloadCodec.TryDecode(in invalid, bytes, out _, out _, out _, out _), "Overflowing byte-count sum cannot wrap into a valid buffer");
        Check(!CustomChirpPayloadCodec.TryDecode(in metadata, new byte[bytes.Length - 1], out _, out _, out _, out _), "Truncated saved buffer is rejected");
        Check(!CustomChirpPayloadCodec.TryDecode(in metadata, new byte[bytes.Length + 1], out _, out _, out _, out _), "Unexpected trailing saved bytes are rejected");
        Check(!CustomChirpPayloadCodec.TryDecode(in metadata, null, out _, out _, out _, out _), "Missing byte buffer is rejected");
        byte[] malformed = (byte[])bytes.Clone(); malformed[0] = 0xff;
        Check(!CustomChirpPayloadCodec.TryDecode(in metadata, malformed, out _, out _, out _, out _), "Malformed UTF-8 cannot be restored as a valid key");
        var vanillaBytes = CustomChirpPayloadCodec.Encode("vanilla:key", name, text, image, out var vanilla);
        Check(!CustomChirpPayloadCodec.TryDecode(in vanilla, vanillaBytes, out _, out _, out _, out _), "Saved custom state cannot take ownership of a vanilla localization key");
        Check(CustomChirpPayloadCodec.TryGetPortraitToken(key, out var token) && token == "img_saved_token", "Portrait token is recovered unchanged");
        Check(!CustomChirpPayloadCodec.TryGetPortraitToken("customchirps:plain", out _), "Compact text has no portrait token");
        Check(!CustomChirpPayloadCodec.TryGetPortraitToken("customchirps:large:unique", out _), "Large text alone has no portrait token");
        Check(!CustomChirpPayloadCodec.TryGetPortraitToken("customchirps:portraitimg::unique", out _), "Empty portrait token is rejected");
        Check(!CustomChirpPayloadCodec.TryGetPortraitToken("customchirps:portraitimg:img_token", out _), "Incomplete image key is rejected");
        Check(!CustomChirpPayloadCodec.TryGetPortraitToken("vanilla:portraitimg:img_token:unique", out _), "Only custom portrait keys are interpreted");
        Check(typeof(Colossal.Serialization.Entities.ISerializable).IsAssignableFrom(typeof(SavedCustomChirp)) &&
            typeof(Colossal.Serialization.Entities.ISerializable).IsAssignableFrom(typeof(SavedCustomChirpByte)),
            "Both owned metadata and byte buffer opt into actual game serialization");

        RuntimeChirpLocalization.Clear();
        for (int i = 0; i < 300; i++) RuntimeChirpLocalization.Add("customchirps:" + i, "message " + i);
        Check(RuntimeChirpLocalization.Count == 300 && RuntimeChirpLocalization.TryGetValue("customchirps:0", out a) && a == "message 0",
            "More than 144 live messages retain their oldest text");
        RuntimeChirpLocalization.Add("customchirps:0", "updated");
        Check(RuntimeChirpLocalization.Count == 300 && RuntimeChirpLocalization.TryGetValue("customchirps:0", out a) && a == "updated",
            "Updating a key neither duplicates nor evicts other live messages");
        RuntimeChirpLocalization.Add("customchirps:pending", "pending");
        var retained = new HashSet<string> { "customchirps:0", "customchirps:150", "customchirps:299", "customchirps:pending" };
        RuntimeChirpLocalization.Retain(retained);
        Check(RuntimeChirpLocalization.Count == 4, "Pruning bounds text to live and pending keys");
        Check(RuntimeChirpLocalization.TryGetValue("customchirps:pending", out a) && a == "pending", "Pending payload is retained before a native chirp exists");
        Check(!RuntimeChirpLocalization.TryGetValue("customchirps:1", out _), "Expired/disappeared payload text can be reclaimed");
        RuntimeChirpLocalization.Clear();
        Check(RuntimeChirpLocalization.Count == 0, "A new session cannot inherit old runtime text");
        Console.WriteLine($"PASS: {checks} production payload codec/retention and installed serialization-interface checks; no Unity world, native save or UI executed.");
        return 0;
    }
}
