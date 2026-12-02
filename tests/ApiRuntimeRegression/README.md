# API runtime regression checks

Run from the repository root:

```powershell
dotnet run --project tests/ApiRuntimeRegression/ApiRuntimeRegression.csproj
```

The default `ManagedPath` is the Steam CS2 installation. Override it with `-p:ManagedPath="<Cities2_Data/Managed>"` when needed. The harness targets the installed .NET SDK and loads the actual installed game entity/component types.

The tests compile the production request queue, text bus and image registry. `EngineContract.cs` supplies explicitly managed EntityManager and DynamicBuffer doubles: they exercise payload and link bookkeeping without constructing a Unity world or executing Unity native calls. They do not verify Unity structural-change safety, job dependencies, native CreateChirp scheduling, save serialization, localization formatting or UI rendering.

The 39 checks cover session acceptance/reset, concurrent producers, FIFO ordering, single consumption across legacy lookup indexes, pending/attached cache retention, marker cancellation, monotonic token identities, exact sender/target link slots (including forced senders and missing/deleted/duplicate targets), and image token restoration/versioning, owner-based portrait reclamation, saved aliases and stable registry versions.
