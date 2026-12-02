# Presentation policies and hook contracts

Run from the repository root:

```powershell
dotnet run --project tests/PresentationContracts/PresentationContracts.csproj -c Release -- '<installed Managed folder>' '<fresh CustomChirps.dll>'
```

Without a mod DLL argument, 60 policy/installed-metadata checks run. A fresh DLL enables 14 additional compiled-hook checks, for 74 total. The production settings policy covers all combinations of panel hiding and popup suppression for custom, vanilla, absent and lookalike keys. Native and compiled metadata checks resolve exact patch targets, preserve current omit-brand link naming, ensure no broad Created/Updated cleanup remains, and verify native event binding/serialization calls. Scheduling checks inspect actual native and mod IL: API before creation in `ModificationEnd`, spawner after native barrier playback, persistence after stamping, and native caching/presentation in `UIUpdate`. The compiled checks also verify the fresh Created query, live/pending portrait retention and paused cleanup wiring. No Unity world, Harmony installation or real notification is executed.
