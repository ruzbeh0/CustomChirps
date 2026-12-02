# Chirp ownership and sampling review repairs

Addresses review R04 and R18 for CS2 1.6.5f1.

The existing localization retention pass now retains portrait tokens from the same union of live custom chirps and pending/attached payload keys. This preserves restored/saved history and requests awaiting native creation, while reclaiming unused image mappings and rebuilding reverse source lookup from surviving aliases. Registry versions change only when contents change. Pruning also advances by phase-pass count while simulation frames are paused and responds to new image registrations.

The spawner now queries Created chirps, retaining its post-ModificationEndBarrier ordering. Native fresh messages still receive deterministic-marker and legacy matching, while ordinary retained history is no longer reprocessed on each phase pass. Temporary command-buffer disposal is exception-safe.

Validation: the API/helper harness now has 39 checks, including ownership retention, saved-token aliases, stable UI versions and a thousand canceled image sources. The compiled presentation/native contract harness now has 74 checks, including the fresh-chirp query, portrait retention wiring and paused cleanup. Thirty codec/retention, fourteen persistence and sixty actual compiled RT/SocialTrips/Elections API-binding checks pass, totaling 217. Official isolated Release/Debug builds and platform output pass with zero warnings/errors; existing UI files are copied unchanged.

No game was launched, nothing installed/published and no publish XML edited. Native job execution, actual rendering/save-load and process-memory profiling remain unverified.
