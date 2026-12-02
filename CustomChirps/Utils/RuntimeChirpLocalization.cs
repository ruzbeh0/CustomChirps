using System;
using System.Collections.Generic;

namespace CustomChirps.Utils
{
    internal static class RuntimeChirpLocalization
    {
        private static readonly object s_lock = new object();
        private static readonly Dictionary<string, string> s_entries = new Dictionary<string, string>(StringComparer.Ordinal);

        public static void Add(string key, string value)
        {
            if (string.IsNullOrEmpty(key))
                throw new ArgumentException("Key cannot be null or empty", nameof(key));

            lock (s_lock)
            {
                s_entries[key] = value;
            }
        }

        public static bool TryGetValue(string key, out string value)
        {
            lock (s_lock)
            {
                return s_entries.TryGetValue(key, out value);
            }
        }

        public static void Clear()
        {
            lock (s_lock)
            {
                s_entries.Clear();
            }
        }

        // Retention follows actual chirp/pending-payload lifetime. A FIFO count
        // must not remove text while the game's panel can still display it.
        public static void Retain(ISet<string> retainedKeys)
        {
            if (retainedKeys == null) throw new ArgumentNullException(nameof(retainedKeys));
            lock (s_lock)
            {
                var stale = new List<string>();
                foreach (var key in s_entries.Keys)
                    if (!retainedKeys.Contains(key)) stale.Add(key);
                foreach (var key in stale) s_entries.Remove(key);
            }
        }

        internal static int Count { get { lock (s_lock) return s_entries.Count; } }
    }
}
