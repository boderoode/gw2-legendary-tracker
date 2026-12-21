# Combat archive

Open **Combat archive** beside Home. **View example** shows a synthetic encounter. Example changes disappear when you leave it. Select a row to inspect the numbers on the right.

## Getting a fight into the archive

- **Save fight** keeps live player skills, your incoming damage and your damage timeline. The optional overlay auto-save setting lasts for this application session.
- **Import logs** reads EVTC revision 1 and ZEVTC directly. For boon uptime and phases choose **Sources & API → Enable full logs** before importing, or supply Elite Insights JSON.
- **Watch folder** processes existing and new logs. Tick **Resume watching on the next launch** before choosing the folder to keep monitoring across restarts. Stop watching to forget the folder. **Sources & API** also accepts dps.report links. See [the source and API guide](combat-api.md).

## Comparing a benchmark or earlier attempt

For a dated encounter report, use **Compare → Previous pull** to find the most recent earlier attempt with the same encounter, difficulty flags, character, profession, phase label and report type. Timestamps are compared across time zones. The result can be a clear or a failed attempt. Live summaries lack encounter identity, so use **Set as reference** for those. If no match exists, the selected reference stays in place.

1. Under **Sources & API**, paste a public Snow Crows build URL or a dps.report URL and choose **Get report**. A build must link to one distinct report. When it does not, copy the desired DPS Report link directly. Local files are never sent.
2. Snow Crows imports automatically set the benchmark recorder and first phase as the reference. For other reports select the benchmark player and phase, open **Compare** and choose **Set as reference**. You can also use an earlier saved fight. The reference lasts until you close the archive or remove the selected report.
3. Choose your own fight, player and phase. Compare uses all targets, regardless of the target dropdown. Review game builds and fight durations. The DPS ratio is context, not a prediction of achievable DPS. Boon differences are percentage points and require both measurements.
4. **Opening DPS** compares cumulative average damage per second at 5, 10, 20 and 30 seconds from phase start when both timelines contain those checkpoints. The five largest skill DPS differences use full phase durations and matching skill IDs. Direct skills and conditions stay separate. Missing rows do not count as zero. Check encounter, specialization and game build warnings before interpreting the differences.
5. **Opening sequence** compares the first 30 seconds or the shorter phase duration. Negative precasts are excluded. Cast counts use skill IDs and require reported casts from both sides. A live save can show the benchmark sequence but cannot supply your own casts. Use Elite Insights JSON on both sides for skill timing.

## Reviewing one pull

1. Check the player selector. It defaults to the recorder when matched, otherwise to the first player. Select a phase and choose the boss to separate boss damage from cleave. Incoming damage and boons apply to the player across that phase.
2. **Skills** ranks reported damage by ability. Bars compare with the largest row. Percentages use the selected damage total. Pets and other sources can cause the displayed skills to sum to less than the total. Recorded casts cover all targets.
3. **Opportunities** puts time intervals first. It shows direct strike failures, gaps of at least three complete seconds in cumulative damage and the largest full second of incoming damage. Recorded mechanic events, incoming totals and missing boons are aligned to the same interval. A missing timeline leaves that part unavailable. Check the same time in **Mechanics** and **Boons**. Transitions, movement, revives and mandatory mechanics can explain gaps. These are review prompts. The archive cannot assign an exact lost DPS value.
4. **Boons** shows phase uptime. Might and Stability use presence for coverage and report average stacks separately. Gap timestamps require buff states. Absent report fields are unknown.
5. Under **Damage taken**, mark an incoming skill avoidable only if all of its hits in this phase were avoidable for that player. Marks are scoped to report, player, phase and skill. The total is your assessment. Mechanic events can also be successful actions or assignments.

In the example, compare the damage gap at 00:04–00:07 with Quickness downtime and the two shockwaves. Check whether movement or a missed jump could explain it before adjusting the rotation.

## Storage

Full Elite Insights report copies can contain squad, character and account names. Reports, index files and local annotations live in %LOCALAPPDATA%/Gw2LegendaryTracker/Combat. Byte-identical files share one entry. **Remove copy** deletes the archived copy and its marks after confirmation. The original source outside this folder is untouched. The archive is separate from tracker settings backups.
