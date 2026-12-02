# Compiled persistence contracts

Run `dotnet run --project tests/PersistenceContracts/PersistenceContracts.csproj -c Release -- '<Managed folder>' '<fresh CustomChirps.dll>'` from the repository root.

The harness reads the actual installed Game metadata and the freshly compiled CustomChirps IL. It checks serialization interfaces, native ownership of sender/link entity references, pre-save capture, load restoration, runtime text/portrait reconstruction, pending-key retention and absence of notification/Created replay during restoration. It does not execute a Unity world, save/load round trip, native serializer or UI.
