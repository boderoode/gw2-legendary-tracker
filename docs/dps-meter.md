# Combat meter

Open **Home → DPS meter**, choose **DPS** in the overlay or start Tyria Companion with `--dps`. The default shortcut **Ctrl+Alt+L** hides or shows the overlay. Use **Windowed Fullscreen** for a floating meter above GW2 or move it onto a second monitor. Turn off click-through in **Settings → Overlay** to use the controls.

## ArcDPS trial

The live meter uses only ArcDPS events. No screen reading or simulated fallback is enabled. Choose **Save fight** after leaving combat to keep a local skill breakdown. Use **Combat archive → Import logs** to test a recorded fight without loading a plugin. See the [API guide](combat-api.md).

Live DPS requires [ArcDPS](https://www.deltaconnected.com/arcdps/) and the [ArcDPS Blish HUD plugin v2](https://blishhud.com/docs/user/guides/arcdps-integration/) loaded in GW2. These are third-party tools. See [ArenaNet's policy](https://help.guildwars2.com/hc/en-us/articles/360013625034-Policy-Third-Party-Programs) before deciding whether to use them. Check for renderer and add-on conflicts first. **Do not overwrite existing DXVK or other graphics DLLs.** The app does not install these tools.

- **Waiting for Guild Wars 2** means the reader cannot find a running `Gw2-64` client. Run only one client.
- **Waiting for ArcDPS bridge** means there is no active connection to the plugin. Check the loaded extensions in ArcDPS. The reader retries automatically.
- **Unsupported plugin format** means the local stream could not be decoded. Check the installed plugin and protocol versions.
- **Connected** means the bridge is sending messages. Enter combat in PvE to record damage. ArcDPS [delays events by roughly 2–3 seconds](https://www.deltaconnected.com/arcdps/api/README.txt) and disables these callbacks in PvP.

### Reading the plugin numbers

The average is total outgoing damage divided by personal combat duration, with a one-second minimum divisor. It includes all enemy targets, barrier damage and damage from pets attributed to your character. The two colored totals show strike and condition damage. The result can differ from boss-only DPS, squad timers or a training golem's reported DPS.

Open the overlay before combat. The meter freezes on your exit event. If you connect or reset mid-fight, it starts at the first received hit and uses 15 seconds of inactivity as a fallback if the exit is missing. A disconnect or new fight clears the old sample.

The reader connects only while the DPS overlay is visible. It reads the plugin's [loopback broadcast](https://github.com/blish-hud/arcdps-bhud/blob/master/src/pubsub.rs), using the area combat channel and [ArcDPS event definitions](https://www.deltaconnected.com/arcdps/evtc/README.txt). It skips account names and chat. Saving a fight includes observed character names and skill data on this PC. Automatic saving is off by default. The meter uploads no readings. No GW2 API key is needed for the meter.

### Live views

The default strip is 220 units wide. It shows personal DPS, duration and a two-unit strike/condition bar. Use the chevron to open details. Choose **Group** and collapse to keep up to five thin ranked rows, including your own when recorded. Choose **DPS** and collapse to return to a single line. The strip preserves the regular overlay size.

- **DPS** shows your personal totals. **Skills** shows your contribution per skill, damage per second and share of outgoing damage. Teal indicates direct damage and orange indicates indirect damage. Crit rate uses positive direct hits including glancing hits. Condition ticks do not enter that denominator.
- **Group** ranks observed damage dealers using your combat duration for every row. Select a character to inspect skills. Returning to **Skills** selects you. Players require registration or a recognized combat entry. Missing callbacks, joining late and unmatched pets can leave gaps. This is not a full roster or an encounter-wide boss ranking.
- **Taken** shows personal incoming enemy damage including barrier absorption. Environmental events and unreported sources may be missing. Review and mark avoidable skills in the archive.
- **Auto-save fights this session** saves completed fights with personal outgoing damage while the live overlay is active. The app samples the latest fight every 300 ms. A reset, immediate new fight, delayed callback or disconnection can leave a partial or missing record. Keep EVTC logs for encounter analysis.
- The archive uses personal outgoing and incoming timelines for damage gaps and spikes up to two hours. Live rows are damage events, not casts. Import an Elite Insights report for rotation, mechanics and boon reconstruction.

### Plugin check

With a compatible installation, open the meter before attacking a training golem. Compare one-target strike and condition runs with ArcDPS using the same targets, pet grouping and combat interval. Stop attacking and wait for combat exit and delivery delay. Confirm that the last value freezes and a new fight starts at zero. Synthetic tests cover decoding and calculation. A live comparison is still pending.
