# Tyria Combat API · ArcDPS trial

Open **Combat archive → Sources & API**. The app can read existing reports without installing anything into Guild Wars 2.

- **Import logs** accepts EVTC revision 1, ZEVTC, single-entry EVTC ZIP and Elite Insights raw JSON up to 128 MB uncompressed. The native reader stores a projection of player hits, incoming damage, failed strikes and cumulative damage by second. It computes DPS over the recorded interval including transitions. It does not reconstruct pets, boon stacks, rotations, boss phases or mechanics. Keep the original file. Import the Elite Insights report for those additional details where available.
- **Enable full logs** downloads the [Elite Insights CLI v3.34.0.0](https://github.com/baaron4/GW2-Elite-Insights-Parser/releases/tag/v3.34.0.0) into the local archive. It requires the .NET 10 runtime. Tyria checks SHA-256 on download and before each run. Each EVTC is processed in a temporary directory with log uploads and webhooks disabled. Reports may contain account names. **Disable full logs** removes the package and keeps existing reports. Stop folder monitoring before changing parsers. Reimport a previous EVTC to create its detailed version. Repeated full imports of the same uncompressed log and parser version reuse that report.
- **Watch folder** checks the chosen directory and subdirectories every five seconds while Companion runs, including after the archive closes. Choose a dedicated log folder such as Documents/Guild Wars 2/addons/arcdps/arcdps.cbtlogs. Newer files have priority.
- **Resume watching on the next launch** is optional. It stores the folder locally and remembers successful imports by file path, modification time, length and parser mode. Unchanged files stay skipped even if you remove their archive copy. Use **Import logs** to restore a copy. **Stop watching** clears the saved folder and leaves import history intact.
- **Get report** sends the pasted HTTPS dps.report permalink to [getJson](https://dps.report/api). For a public Snow Crows build URL it first reads the build page and follows one unambiguous dps.report link. It never uploads local files. JSON availability depends on the report. Imported reports can include player and account names.
- **ArcDPS setup** opens the [Nexus installation guide](https://raidcore.gg/gw2/guides/tools/nexus/installation). This is optional and user initiated. Close GW2 before installing. The installer can rename an existing graphics DLL. Verify compatibility and keep a backup. Install ArcDPS in the Nexus library and restart the game. Live overlay readings additionally require the [ArcDPS Blish HUD plugin](https://blishhud.com/docs/user/guides/arcdps-integration/). The separate Blish HUD desktop application is unnecessary for the reader.

## Read-only HTTP

**Start local API** opens an ephemeral 127.0.0.1 port. Use the displayed address and **Copy token**. Keep the token private. Send it as an Authorization Bearer header. Requests from browser origins are rejected. Stop the API or close the archive to revoke access. No external server or public listener is required.

| GET path | Result |
| --- | --- |
| /combat/live | Meter status, source, incomplete flag and current reading when available |
| /combat/history | Local report IDs, dates and outcomes |
| /combat/{id} | Source, players, phases, targets and numeric totals |
| /combat/{id}/damage | Skill distribution |
| /combat/{id}/incoming | Received damage by skill |
| /combat/{id}/timeline | Cumulative damage samples if available |
| /combat/{id}/rotation | Recorded casts for the actor for the entire encounter, when present |
| /combat/{id}/boons | Phase coverage and recorded gaps |
| /combat/{id}/mechanics | Mechanic timestamps |
| /combat/{id}/opportunities | Direct strike failures, damage gaps and incoming spikes with reported interval context |
| /combat/{id}/compare?reference={otherId} | All-target comparison. Optional referencePlayer and referencePhase use zero-based indices. |
| /combat/{id}/avoidable | Manual review marks only |

Use zero-based query parameters such as `?player=0&phase=0&target=0`. Target 0 is all targets. The default player is the recorder when matched, otherwise the first player. Target selection applies to outgoing damage only. A null or empty series is not proof of zero activity.

## Verification

The [public evtclib fixtures](https://github.com/belst/evtclib/tree/master/tests/logs) standard-golem-20211112 and gorseval-20200421 were parsed locally. See the [rendered Gorseval breakdown](arc-test.png) with the player selector hidden. The skill totals matched the imported player damage. This tests the pipeline, not equivalence to ArcDPS encounter timing. For a live check, compare both meters with the same targets, pet grouping and duration.
