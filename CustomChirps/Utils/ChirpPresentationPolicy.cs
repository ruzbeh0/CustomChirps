using System;

namespace CustomChirps.Utils
{
    internal static class ChirpPresentationPolicy
    {
        internal static bool IsCustom(string messageId)
            => !string.IsNullOrEmpty(messageId) && messageId.StartsWith("customchirps:", StringComparison.Ordinal);

        internal static bool ShowInPanel(string messageId, bool hideVanilla)
            => !hideVanilla || IsCustom(messageId);

        internal static bool PublishNotification(string messageId, bool suppressVanilla)
            => !suppressVanilla || IsCustom(messageId);

        // Suppressed notifications are consumed without deleting their feed item.
        // Custom events are consumed after publication to prevent repeated popups
        // while paused; ordinary native tags stay native-owned.
        internal static bool ConsumeCreated(string messageId, bool suppressVanilla)
            => IsCustom(messageId) || suppressVanilla;
    }
}
