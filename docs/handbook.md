# Encounter handbook

Choose **Fractals** or **Raids** on Home. The handbook stores your last manual choice for each activity. The short guides focus on normal-mode DPS play. Check your squad’s assignments before the pull. The wiki link opens the guide for the area in a browser.

## Fractals

Open **Today** for the three tier dailies and the exact Recommended scale for tiers 1–3. Click a run to open the corresponding guide. The arrow shows the current selection. The app does not check completion. If a live island is filtering the list, turn off **Follow game map** to browse the full schedule.

Enter the value shown for your current equipment in **My AR (manual)**. Recheck it when changing equipment or character. The value stays in memory until the app closes. Meeting the AR target does not guarantee success or unlock a scale.

The offline [rotation](../src/Gw2LegendaryTracker.Core/Handbook/FractalRotation.cs) uses the [daily schedule](https://wiki.guildwars2.com/wiki/Template:Daily_Fractal_Schedule), [Recommended schedule](https://wiki.guildwars2.com/wiki/Template:Daily_Recommended_Fractal_Schedule) and [day index](https://wiki.guildwars2.com/wiki/Template:Day_of_year_index) as checked on 17 December 2026. Recheck each source after rotation changes. The schedule switches at 00:00 UTC and reserves February 29 even in a common year.

Choose a tier or browse all 100 scales. The selected scale shows the island, recommended Agony Resistance and a short encounter guide. Several scales share the same island and general tactics. Check the in-game panel for instabilities and the exact instance settings. Quickplay can assign a different island from the standard scale list.

Your account reward level comes from the optional [fractal_level field](https://wiki.guildwars2.com/wiki/API:2/account) when the connected key has progression access. It only appears after a successful online sync and never selects your scale. Recommended AR is a target, not a reading of your equipped gear.

## During a fight

Use **Edit my encounter note** and **Save note** for a reminder of up to 240 characters. Notes are local and shared across characters. Each fractal island shares one note across tiers. Raid notes belong to individual encounters. Clear the text and choose **Remove note** to delete it. Unsaved drafts survive navigation until the app closes.

**Focus mode** keeps the connection state, current encounter, two mechanics, DPS tip and saved note visible in the handbook. Use **Show setup** to change the selection. **DPS meter** opens the separate [overlay](dps-meter.md).

## Raids

Select a wing or standalone encounter, then choose a boss or event. The selector includes the eight wings and fifteen standalone instances. A map match opens a wing but cannot identify its current boss. Select the boss manually. **Next** and **Previous** step through the guide without marking anything complete. Changing wings while following a recognized raid switches to manual browsing.

## Game connection

While the handbook is visible, the app checks the existing [MumbleLink](https://wiki.guildwars2.com/wiki/API:MumbleLink) reader once a second. Only the map ID and signal state are used by the handbook. Follow game map filters the scale picker to the matching island or selects a matching raid. If the last scale doesn't belong to the detected island, select one of the four possible scales. A stale signal, an unknown map or a map outside the current activity returns to manual browsing. Disable Follow game map to keep browsing a different guide.

No automatic combat, boss phase, weekly completion or Challenge Mode detection is performed.

## Maintaining the catalog

The [catalog](../src/Gw2LegendaryTracker.Core/Handbook/HandbookCatalog.cs) is bundled for offline use. It was prepared on 17 December 2026. Recheck it when the game adds an encounter or reorders scales.

- Cross-check the [fractal scale and AR table](https://wiki.guildwars2.com/wiki/Fractals_of_the_Mists#Fractal_levels) against the island pages and the [public map list](https://api.guildwars2.com/v2/maps?ids=all&lang=en). Several public maps share the generic Fractals of the Mists name.
- Compare mechanics with the GW2 Wiki area pages, [Hardstuck fractal guides](https://hardstuck.gg/gw2/guides/fractal-maps/solitary-throne/), the [raid index](https://wiki.guildwars2.com/wiki/Raid), [normal-mode wing guides](https://guide.guildwar.win/en/content/instanced/raids/guides/) and [Hall of Chains guide](https://metabattle.com/wiki/Guide:Raid_Wing_5_-_Hall_of_Chains).
- Run HandbookTests and HomeViewModelTests. In game, compare the live label with the selected island and wing, change maps, switch to manual mode and check that stale map data is cleared after leaving the character.
