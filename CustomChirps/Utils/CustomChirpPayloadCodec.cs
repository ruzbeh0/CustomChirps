using System;
using System.Text;
using CustomChirps.Components;

namespace CustomChirps.Utils
{
    internal static class CustomChirpPayloadCodec
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        internal const int Version = 1;

        internal static byte[] Encode(string key, string name, string text, string portraitSource, out SavedCustomChirp metadata)
        {
            byte[] a = Utf8.GetBytes(key ?? string.Empty);
            byte[] b = Utf8.GetBytes(name ?? string.Empty);
            byte[] c = Utf8.GetBytes(text ?? string.Empty);
            byte[] d = Utf8.GetBytes(portraitSource ?? string.Empty);
            metadata = new SavedCustomChirp { Version = Version, KeyBytes = a.Length, SenderNameBytes = b.Length,
                TextBytes = c.Length, PortraitSourceBytes = d.Length };
            byte[] bytes = new byte[checked(a.Length + b.Length + c.Length + d.Length)];
            Buffer.BlockCopy(a, 0, bytes, 0, a.Length);
            Buffer.BlockCopy(b, 0, bytes, a.Length, b.Length);
            Buffer.BlockCopy(c, 0, bytes, a.Length + b.Length, c.Length);
            Buffer.BlockCopy(d, 0, bytes, a.Length + b.Length + c.Length, d.Length);
            return bytes;
        }

        internal static bool TryDecode(in SavedCustomChirp metadata, byte[] bytes,
            out string key, out string name, out string text, out string portraitSource)
        {
            key = name = text = portraitSource = string.Empty;
            if (bytes == null || metadata.Version != Version || metadata.KeyBytes <= 0 || metadata.KeyBytes > 509 ||
                metadata.SenderNameBytes < 0 || metadata.SenderNameBytes > 125 || metadata.TextBytes < 0 ||
                metadata.PortraitSourceBytes < 0 || (long)metadata.KeyBytes + metadata.SenderNameBytes +
                metadata.TextBytes + metadata.PortraitSourceBytes != bytes.LongLength) return false;
            try
            {
                int offset = 0;
                key = Utf8.GetString(bytes, offset, metadata.KeyBytes); offset += metadata.KeyBytes;
                name = Utf8.GetString(bytes, offset, metadata.SenderNameBytes); offset += metadata.SenderNameBytes;
                text = Utf8.GetString(bytes, offset, metadata.TextBytes); offset += metadata.TextBytes;
                portraitSource = Utf8.GetString(bytes, offset, metadata.PortraitSourceBytes);
                return key.StartsWith("customchirps:", StringComparison.Ordinal);
            }
            catch (DecoderFallbackException) { return false; }
        }

        internal static bool TryGetPortraitToken(string key, out string token)
        {
            const string prefix = "customchirps:portraitimg:";
            token = string.Empty;
            if (key == null || !key.StartsWith(prefix, StringComparison.Ordinal)) return false;
            int end = key.IndexOf(':', prefix.Length);
            if (end <= prefix.Length) return false;
            token = key.Substring(prefix.Length, end - prefix.Length);
            return token.StartsWith("img_", StringComparison.Ordinal);
        }
    }
}
