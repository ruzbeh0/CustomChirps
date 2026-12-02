using System.Reflection;
using System.Runtime.CompilerServices;
using CustomChirps.Systems;
using Unity.Entities;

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
        void Check(bool pass, string name) { if (!pass) throw new Exception(name); checks++; }
        var requests = new ChirpRequestQueue<int>();
        Check(!requests.Enqueue(1) && requests.Count == 0, "An inactive provider does not retain requests for a future city");
        requests.Reset(true);
        Check(requests.Enqueue(1) && requests.Enqueue(2), "Active producers can enqueue");
        Check(requests.TryDequeue(out int first) && first == 1, "Consumer keeps FIFO ordering");
        requests.Reset(false);
        Check(!requests.TryDequeue(out _) && requests.Count == 0, "Preload reset discards old-city requests");
        requests.SetAccepting(true);
        Check(requests.Enqueue(3) && requests.TryDequeue(out int next) && next == 3, "Loading completion accepts only new requests");
        requests.Reset(true);
        Parallel.For(0, 1024, i => requests.Enqueue(i));
        Check(requests.Count == 1024, "Concurrent producers do not drop accepted requests");
        var unique = new HashSet<int>();
        while (requests.TryDequeue(out int value)) unique.Add(value);
        Check(unique.Count == 1024 && requests.Count == 0, "Concurrent requests are consumed once");
        requests.Enqueue(4);
        requests.SetAccepting(false);
        Check(!requests.Enqueue(5) && !requests.TryDequeue(out _), "Shutdown rejects posts and drains pending work");

        var prefab = new Entity { Index = 101, Version = 1 };
        var target = new Entity { Index = 102, Version = 1 };
        var sender = new Entity { Index = 103, Version = 1 };
        var payload = new ChirpPayload { Sender = sender, Target = target };
        RuntimeChirpTextBus.Clear();
        RuntimeChirpTextBus.EnqueuePending(prefab, in payload);
        Check(RuntimeChirpTextBus.TryDequeueForPrefab(prefab, out _), "Legacy prefab matching consumes a payload");
        Check(!RuntimeChirpTextBus.TryDequeueForTarget(target, out _), "A prefab-consumed payload cannot be consumed again through its target index");
        RuntimeChirpTextBus.EnqueuePending(prefab, in payload);
        Check(RuntimeChirpTextBus.TryDequeueBestMatchConsideringVariants(default, prefab, sender, target, out _), "Exact legacy variant path matches without querying an ECS world");
        Check(!RuntimeChirpTextBus.TryDequeueForTarget(target, out _), "A variant-consumed payload cannot be replayed through its target index");
        RuntimeChirpTextBus.EnqueuePending(prefab, in payload);
        Check(RuntimeChirpTextBus.TryDequeueForTarget(target, out _), "Legacy target matching consumes once");
        Check(!RuntimeChirpTextBus.TryDequeueForPrefab(prefab, out _), "Target consumption removes the prefab queue entry");
        RuntimeChirpTextBus.EnqueuePending(prefab, in payload);
        RuntimeChirpTextBus.AddPendingByToken(999, in payload);
        RuntimeChirpTextBus.RememberAttached(target, in payload);
        Check(RuntimeChirpTextBus.GetPendingAndAttachedPayloads().Length == 3, "Pending tokens, legacy requests and live attachments all retain text keys");
        RuntimeChirpTextBus.Forget(target);
        RuntimeChirpTextBus.CancelToken(999);
        Check(RuntimeChirpTextBus.GetPendingAndAttachedPayloads().Length == 1, "Detach and cancellation release their retention entries");
        RuntimeChirpTextBus.Clear();
        Check(RuntimeChirpTextBus.GetPendingAndAttachedPayloads().Length == 0, "Session reset removes all in-memory payload state");

        var manager = new EntityManager();
        var actualSender = manager.CreateEntity();
        var linked = manager.CreateEntity();
        var slotted = new ChirpPayload { Sender = actualSender, Target2 = linked, Target3 = linked };
        var marker = RuntimeChirpTextBus.CreateMarker(manager, slotted.Target, slotted.Target2, slotted.Target3, out ulong token);
        RuntimeChirpTextBus.AddPendingByToken(token, in slotted);
        var chirp = manager.CreateEntity(typeof(Game.Triggers.Chirp));
        manager.SetComponentData(chirp, new Game.Triggers.Chirp { m_Sender = actualSender });
        var links = manager.AddBuffer<Game.Triggers.ChirpEntity>(chirp);
        links.Add(new Game.Triggers.ChirpEntity(actualSender));
        links.Add(new Game.Triggers.ChirpEntity(marker));
        Check(RuntimeChirpTextBus.TryConsumeByMarker(manager, chirp, out _), "A native-style sender/marker buffer consumes the exact token");
        Check(links.Length == 4 && links[0].m_Entity == actualSender, "Custom link index zero remains the sender");
        Check(links[1].m_Entity == Entity.Null && links[2].m_Entity == linked && links[3].m_Entity == linked,
            "Null first slot and duplicate later links keep their explicit LINK_2/LINK_3 positions");
        Check(!manager.Exists(marker) && !RuntimeChirpTextBus.TryConsumeByMarker(manager, chirp, out _), "A marker is consumed and removed once");
        manager.DestroyEntity(linked);
        RuntimeChirpTextBus.SetCustomLinks(manager, chirp, in slotted);
        Check(links[2].m_Entity == Entity.Null && links[3].m_Entity == Entity.Null,
            "Deleted targets become empty links without shifting later indexes");
        var emptyTargets = new ChirpPayload { Sender = actualSender };
        RuntimeChirpTextBus.SetCustomLinks(manager, chirp, in emptyTargets);
        Check(links.Length == 4 && links[3].m_Entity == Entity.Null,
            "All empty target slots remain valid native placeholders after a reload");
        var forcedSender = manager.CreateEntity();
        var forcedSenderPayload = new ChirpPayload { Sender = forcedSender };
        RuntimeChirpTextBus.SetCustomLinks(manager, chirp, in forcedSenderPayload);
        Check(links[0].m_Entity == forcedSender && manager.GetComponentData<Game.Triggers.Chirp>(chirp).m_Sender == actualSender,
            "Legacy canonical sender link uses the payload while its native sender change awaits ECB playback");
        var abandonedMarker = RuntimeChirpTextBus.CreateMarker(manager, Entity.Null, out ulong canceledToken);
        RuntimeChirpTextBus.Clear();
        var canceledChirp = manager.CreateEntity(typeof(Game.Triggers.Chirp));
        manager.SetComponentData(canceledChirp, new Game.Triggers.Chirp { m_Sender = actualSender });
        manager.AddBuffer<Game.Triggers.ChirpEntity>(canceledChirp).Add(new Game.Triggers.ChirpEntity(abandonedMarker));
        Check(!RuntimeChirpTextBus.TryConsumeByMarker(manager, canceledChirp, out _) && manager.HasComponent<Game.Common.Deleted>(canceledChirp),
            "A canceled owned chirp cannot be reinterpreted as a vanilla notification");
        RuntimeChirpTextBus.CreateMarker(manager, Entity.Null, out ulong newToken);
        Check(newToken > canceledToken, "Session reset never reuses a live native marker token");

        CustomChirpImageSourceRegistry.Clear();
        string image = CustomChirpImageSourceRegistry.Register("  coui://portrait/a.jpg  ");
        Check(CustomChirpImageSourceRegistry.TryResolve(image, out var imageSource) && imageSource == "coui://portrait/a.jpg", "Image registration trims and resolves sources");
        Check(CustomChirpImageSourceRegistry.Register("coui://portrait/a.jpg") == image, "Repeated portrait sources reuse their live token");
        int version = CustomChirpImageSourceRegistry.Version;
        CustomChirpImageSourceRegistry.Clear();
        Check(!CustomChirpImageSourceRegistry.TryResolve(image, out _) && CustomChirpImageSourceRegistry.Version != version, "Image reset invalidates the UI version and removes the old city source");
        CustomChirpImageSourceRegistry.Restore(image, imageSource);
        Check(CustomChirpImageSourceRegistry.TryResolve(image, out var restored) && restored == imageSource, "Saved portrait tokens can be restored unchanged");
        version = CustomChirpImageSourceRegistry.Version;
        CustomChirpImageSourceRegistry.Restore(image, imageSource);
        Check(CustomChirpImageSourceRegistry.Version == version, "Repeated rehydration does not churn UI state");
        CustomChirpImageSourceRegistry.Restore(image, "coui://portrait/b.jpg");
        Check(CustomChirpImageSourceRegistry.Register("coui://portrait/a.jpg") != image, "Replacing a restored token cannot leave an incorrect reverse source mapping");
        string pendingImage = CustomChirpImageSourceRegistry.Register("coui://portrait/pending.jpg");
        string liveImage = CustomChirpImageSourceRegistry.Register("coui://portrait/live.jpg");
        string expiredImage = CustomChirpImageSourceRegistry.Register("coui://portrait/expired.jpg");
        version = CustomChirpImageSourceRegistry.Version;
        CustomChirpImageSourceRegistry.Retain(new HashSet<string> { pendingImage, liveImage });
        Check(CustomChirpImageSourceRegistry.TryResolve(pendingImage, out _) &&
            CustomChirpImageSourceRegistry.TryResolve(liveImage, out _), "Pending and live saved-history portraits survive retention");
        Check(!CustomChirpImageSourceRegistry.TryResolve(expiredImage, out _), "Unowned portrait sources are reclaimed");
        Check(CustomChirpImageSourceRegistry.Version != version, "Reclaiming portraits invalidates the UI registry");
        version = CustomChirpImageSourceRegistry.Version;
        CustomChirpImageSourceRegistry.Retain(new HashSet<string> { pendingImage, liveImage });
        Check(CustomChirpImageSourceRegistry.Version == version, "Stable portrait retention does not republish unchanged UI data");
        string restoredAlias = "img_saved_alias";
        CustomChirpImageSourceRegistry.Restore(restoredAlias, "coui://portrait/live.jpg");
        CustomChirpImageSourceRegistry.Retain(new HashSet<string> { liveImage });
        Check(!CustomChirpImageSourceRegistry.TryResolve(restoredAlias, out _) &&
            CustomChirpImageSourceRegistry.Register("coui://portrait/live.jpg") == liveImage,
            "Removing a restored alias repairs reverse lookup to its surviving history token");
        var canceledImages = new List<string>();
        for (int i = 0; i < 1000; i++) canceledImages.Add(CustomChirpImageSourceRegistry.Register("coui://portrait/canceled-" + i));
        CustomChirpImageSourceRegistry.Retain(new HashSet<string> { liveImage });
        Check(!CustomChirpImageSourceRegistry.TryResolve(pendingImage, out _) &&
            canceledImages.All(token => !CustomChirpImageSourceRegistry.TryResolve(token, out _)) &&
            CustomChirpImageSourceRegistry.Register("coui://portrait/live.jpg") == liveImage,
            "Portrait cleanup remains bounded after a thousand canceled image sources");
        CustomChirpImageSourceRegistry.Retain(new HashSet<string>());
        Check(!CustomChirpImageSourceRegistry.TryResolve(liveImage, out _), "Deleting the last live owner releases its portrait");
        Console.WriteLine($"PASS: {checks} API queue, payload/link and image checks using production code and ECS contracts; no Unity world or jobs.");
        return 0;
    }
}

namespace CustomChirps.Systems
{
    public enum ChirpDisplayMode { Compact, Large }
}
