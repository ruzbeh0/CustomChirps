using Colossal.UI.Binding;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CustomChirps.Systems
{
    internal static class CustomChirpImageSourceRegistry
    {
        private const string TokenPrefix = "img_";
        private static readonly object s_Lock = new();
        private static readonly Dictionary<string, string> s_SourceByToken = new();
        private static readonly Dictionary<string, string> s_TokenBySource = new(StringComparer.Ordinal);
        private static int s_Version;

        public static int Version
        {
            get
            {
                lock (s_Lock)
                    return s_Version;
            }
        }

        public static string Register(string source)
        {
            source = source?.Trim();
            if (string.IsNullOrEmpty(source))
                return string.Empty;

            lock (s_Lock)
            {
                if (s_TokenBySource.TryGetValue(source, out string existingToken))
                    return existingToken;

                string token = $"{TokenPrefix}{Guid.NewGuid():N}";
                s_TokenBySource[source] = token;
                s_SourceByToken[token] = source;
                s_Version++;
                return token;
            }
        }

        public static void WriteSources(IJsonWriter writer)
        {
            KeyValuePair<string, string>[] snapshot;
            lock (s_Lock)
                snapshot = s_SourceByToken.ToArray();

            writer.ArrayBegin(snapshot.Length);
            for (int i = 0; i < snapshot.Length; i++)
            {
                writer.TypeBegin("CustomChirps.ImageSource");
                writer.PropertyName("token");
                writer.Write(snapshot[i].Key);
                writer.PropertyName("source");
                writer.Write(snapshot[i].Value);
                writer.TypeEnd();
            }
            writer.ArrayEnd();
        }

        public static bool TryResolve(string token, out string source)
        {
            lock (s_Lock) return s_SourceByToken.TryGetValue(token ?? "", out source);
        }

        public static void Restore(string token, string source)
        {
            if (string.IsNullOrEmpty(token) || string.IsNullOrWhiteSpace(source)) return;
            lock (s_Lock)
            {
                if (s_SourceByToken.TryGetValue(token, out var old) && old == source) return;
                if (old != null && s_TokenBySource.TryGetValue(old, out var mapped) && mapped == token)
                    s_TokenBySource.Remove(old);
                s_SourceByToken[token] = source;
                s_TokenBySource[source] = token;
                s_Version++;
            }
        }

        public static void Clear()
        {
            lock (s_Lock)
            {
                s_SourceByToken.Clear();
                s_TokenBySource.Clear();
                s_Version++;
            }
        }

        // Tokens are owned by pending payloads and live (including restored)
        // chirps. Sources without an owner need not survive a whole city.
        public static void Retain(ISet<string> tokens)
        {
            lock (s_Lock)
            {
                var removed = new List<string>();
                foreach (var entry in s_SourceByToken)
                    if (!tokens.Contains(entry.Key)) removed.Add(entry.Key);
                if (removed.Count == 0) return;
                foreach (string token in removed) s_SourceByToken.Remove(token);
                // Loading can restore multiple historical tokens for one source.
                // Rebuild the reverse index from surviving aliases only.
                s_TokenBySource.Clear();
                foreach (var entry in s_SourceByToken) s_TokenBySource[entry.Value] = entry.Key;
                s_Version++;
            }
        }
    }
}
