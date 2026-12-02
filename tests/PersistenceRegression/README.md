# Payload codec and lifetime regression checks

Run `dotnet run --project tests/PersistenceRegression/PersistenceRegression.csproj -c Release` from the CustomChirps repository root.

The 30 checks link the production UTF-8 codec, saved component types and runtime text cache, using the installed game's serialization interfaces. Coverage includes long Unicode text, links, sender labels, portrait sources, malformed saved lengths/schema/UTF-8, image token parsing, more than 144 retained messages and live/pending/expired key retention. No Unity world, native serialization pipeline, UI or actual save is executed.
