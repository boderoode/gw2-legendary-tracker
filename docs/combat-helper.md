# Combat helper

Open **Home → Combat helper**. Choose a build in **Compare builds** or paste a Snow Crows build or dps.report URL. Select **Import rotation**. In the [Combat archive](combat-archive.md), select a player and phase with recorded casts and choose **Practice** to rehearse that section.

With GW2 running, look on Home for a short exercise for your current profession. Reveal the answer after trying it. **Practice this profession** opens a matching plan or filters the available trials. For Firebrand, compare the damage and Quickness openers. Pause at the first tome and predict which skills will replace the weapon bar.

Expand **Why this skill?** to pause at a cast. The lesson uses saved [skill data](https://wiki.guildwars2.com/wiki/API:2/skills) and practical tips. A base recharge in a lesson is a reference value. Reimport an older guide to cache its descriptions.

![Firebrand practice with an expanded skill lesson](practice-lesson.png)

## Match your controls

### Equipped weapons

The helper checks the character’s [active equipment tab](https://wiki.guildwars2.com/wiki/API%3A2/characters/%3Aid/equipmenttabs) once per minute with the saved account key. It uses both land sets, including [shared main-hand or off-hand slots](https://wiki.guildwars2.com/wiki/Weapon_swap). **Visible weapons** means equipment data is unavailable and only the confirmed on-screen pair is being used. **Last known weapons** keeps the exercise available when the game stops updating.

Open **Your keybinds → Equipped weapon skills · 1–5** to inspect both sets and their possible skills. Variants on the same slot share a line. The catalog maps skill IDs to slots even if the import lacks slot information. A visible icon can identify a set only when it distinguishes the sets. A shared dagger alone cannot identify the offhand. The helper still checks for a replacement bar such as Tome of Justice. If you change equipment templates, the list may take a minute to catch up.

On Firebrand with Axe/Torch and no pistol in either set, the exercise skips pistol casts, their delays and unnecessary swaps. Tome chapters and utility actions stay in the sequence. Unlocking a weapon alone does not add its skills. Equipping it allows compatible steps to return without another import. **Adapted practice** keeps the original order of the remaining steps. It is not a new benchmark. Saved imports and manual sequences stay intact.

During playback the helper requests a HUD scan every 80 ms. A scan still in progress skips the next request. The key label stays above the utility row while the outlines move between skills. Dragging the strip keeps it in place until you reopen it.

On Firebrand, Tome of Justice replaces slots 1–5 with chapters. The helper uses the recorded chapter IDs even when the import omits slot names. It checks the visible bar before marking a chapter and clears previous cooldown readings when the bar changes. After stowing, it waits for the weapon icons to return.

### Live cooldowns

Select an imported plan and return to GW2. Detection runs by default. The helper locates the skill bar in the lower center of the foreground game window. No preset or mouse selection is needed. [MumbleLink](https://wiki.guildwars2.com/wiki/API:Mumble) supplies profession and specialization when available. Opening the world map or playing a known different specialization suspends readings. Use the **Live cooldowns** checkbox to disable automatic reading.

The panel and strip show [recharge numerals](https://wiki.guildwars2.com/wiki/Recharge) after two consistent observations. A dash means unknown. GW2 needs to display the numbers for this to work. Companion leaves game settings alone. The visible slot may belong to a different weapon, kit or tome. Charges, overlapping windows and UI scale can affect recognition.

Timed practice shows **WAIT · CD** when the current skill already has a confirmed cooldown as the cue starts or resumes. Playback continues when the reading disappears or expires. This does not confirm the skill is ready. A cooldown that first appears during the cue can be the result of your cast and does not hold that step. Auto-attacks, swaps and conditional steps are exempt. For skills with charges or to rehearse uninterrupted timing, clear **Live cooldowns → Wait for cooldowns in timed practice**. Follow play uses its own cast signals.

After three consistent readings, supported key labels appear under **Your keybinds** as **GW2 label**. They last for this character and specialization in the open helper. The experimental reader recognizes a limited set of nine-pixel Latin glyphs, including some Shift combinations and M4. Other layouts keep the suggested keys or saved overrides. Verify the source beside a skill before relying on its key.

### Profession keys

Expand **Profession skills** to enter your own keys for [F1 through F7](https://wiki.guildwars2.com/wiki/Controls). Key labels apply across builds. The **Slot** button beside a profession skill or unclassified cast lets you correct its slot for this build. You can also right-click the overlay during that step. Multiple skills can share one slot, for example when changing stances. A saved personal key takes priority until you assign a slot again.

On [Amalgam](https://wiki.guildwars2.com/wiki/Amalgam), **Tool belt and morphs** shows F1 for the healing skill's tool belt action and F5 for Evolve. Choose the three morphs on your bar for F2–F4. Selecting an equipped morph swaps positions. **Restore build slots** removes custom slot assignments while keeping your key labels. Reimport older guides to fetch the suggested order, or assign it yourself. A morph outside the selected three stays unassigned. No extra casts are inserted.

![Amalgam opener with the next two morph keys highlighted](profession-keys.png)

For [Antiquary](https://wiki.guildwars2.com/wiki/Antiquary), recognized offensive artifacts use F2 and defensive ones F3. The displayed artifact comes from the practice sequence. The helper cannot predict the next random draw.

### Utilities and playback

A **!** beside a utility means the last equipped build reported a different skill there. The helper keeps your practice order and hides the timer for that step. Check which build tab is active before changing a saved assignment.

1. **Utility skills and keys** shows where the order came from. A saved order wins. For a matching specialization with the same three utilities, the helper can use the [active land build](https://wiki.guildwars2.com/wiki/API:2/characters/:id/buildtabs) with an existing account key granting `characters` and `builds`. This check can lag behind swaps and runs at most once per 90 seconds per unchanged character and specialization. Otherwise the helper uses guide order when known. Correct a slot if necessary. Choosing an equipped skill swaps the two positions.
2. Check the other suggested keys. Edit unassigned skills and exceptions in **Your keybinds**. A question mark means no key was assigned. Personal overrides take priority. Selecting a utility slot again clears the override for that skill and its linked follow-up.
3. Choose a step, **Start here** and **End here**. Turn on **Loop** to practise a short section. Start at 75% or use **Step** at your own pace. The timer starts on the first selected cast. Close the helper to remove the overlay and release its shortcut.

![Compact practice overlay](practice-strip.png)

Opening Combat helper with an imported plan and automatic reading enabled opens the 304 × 46 strip. It docks on the game monitor before skill recognition and stays visible when Companion is minimized. Closing the helper closes both layers. Use **Highlight in GW2** to reopen a dismissed strip. Return to GW2 in Windowed Fullscreen. After three stable observations the current step gets a mint outline and a key label. A label such as **Slot F1** identifies the game slot when the physical binding is unconfirmed. During a tome transition the strip shows the opening or stowing action and keeps the requested chapter or weapon key queued. **Wait** means the active bar could not yet be confirmed. A thinner purple border shows the next slot. Amber indicates a confirmed cooldown. When consecutive steps use the same slot, the current step takes priority.

Hover over either outline for the skill and a short explanation. The outlines and tips let mouse input through to GW2. The strip stays interactive. Drag the skill name to move it. Click the current key or use **Page Up** if available to play or pause. Right-click to pause and step, restart the selection or assign a slot. Close the strip to remove both layers.

The outlines require automatic reading and a visible mapped slot. They clear when GW2 loses focus, the bar disappears, the world map opens, or [MumbleLink](https://wiki.guildwars2.com/wiki/API%3AMumble) reports a mount. Manual sequences and unmapped actions still have the strip. Highlights follow the practice timeline even if you miss a cast.

### Follow play

Select **Follow play** on an imported plan, return to the game with the strip open and use **Page Up** to start. Speed is disabled in this mode. Try a short range first. The current cue waits for evidence, even when the recorded benchmark has already moved on.

- **HUD** watches the expected slot for the start of a new cooldown. The reader needs two clear frames followed by two consistent numbers. A timer already in progress when the bar appears does not count.
- **HUD + HIT** adds direct personal hits with an exact skill ID from the same local ArcDPS bridge as the DPS meter. The meter can stay hidden. The practice listener releases its connection when paused. Pet hits, incoming damage and condition ticks cannot advance the cue.
- **Ctrl+Alt+N** steps over an action while the overlay is open if the shortcut is available. You can also use **Step** or right-click the strip. Use this for swaps, charges, support skills or a missed signal. Check the last reason in the helper. Uncheck **Follow play** to resume timed practice.

The [ArcDPS event reference](https://www.deltaconnected.com/arcdps/evtc/README.txt) marks animation start and stop as unavailable in real time. These observations cannot prove a cast. Skill changes on the same slot, delayed hits and rapid repeats can still cause incorrect or missed steps. No gameplay keys are monitored.

## What the helper knows

- Timed practice spaces out imported actions by default, including simultaneous casts. At 75% speed, the minimum interval is 800 ms. A confirmed bar change can complete a swap earlier. Clear **Live cooldowns → Space out fast actions in timed practice** to use recorded intervals. Manual plans and Follow play keep their own timing.
- When a benchmark is unavailable the helper can use numbered guide sections at one second per step at 100%. Conditional lines can require checking the original guide. Guide changes may affect import. **Manual steps** accepts one line per action, for example `Shift+Q | Grenade Kit | 800` with the delay in milliseconds.
- Guide order is suggested only when a single five-skill bar matches heal, three utilities and elite in the [GW2 skill API](https://api.guildwars2.com/v2/skills?ids=5802,6020,5812,5927,76993). A linked [flip skill](https://api.guildwars2.com/v2/skills?ids=13026,56898) can inherit the utility key. Legends, transformed skills and missing API records may need manual corrections.
- The HUD reader processes visible pixels locally without saving images. The helper does not read gameplay keystrokes or send input to GW2. Pausing, moving or missing a cast in game does not adjust the timer. See [ArenaNet's third-party program policy](https://help.guildwars2.com/hc/en-us/articles/360013625034-Policy-Third-Party-Programs).
- Saved practice plans, bindings, favorite and trial ratings are local in `%LOCALAPPDATA%\Gw2LegendaryTracker\practice.json`. Imports request public guides, linked reports and skill IDs. Practising an imported sequence works offline. Trial ratings are separate from combat performance.

## Review a session

In the archive compare with the previous attempt. **Recent pulls** uses up to five earlier qualifying attempts and needs at least two. The comparison groups the same player, encounter, difficulty, phase and matching reported game build. Missing build numbers cannot establish patch equality. The DPS difference uses the previous median. Recurring Quickness or Alacrity below 90% and damage gaps of at least three seconds are prompts for review. Check mechanics, invulnerability, role and fight length before drawing conclusions.
