# Tyria Companion

See the [player review and forum research](docs/gebruikersreview.md) for priorities. Start the next usability test with a two-build trial, then validate training feedback and a single actionable Legendary step.

Interview roadmap · 17 December 2026 · Windows desktop · English UI

**First release goal** — With Guild Wars 2 running fullscreen, glance at the second monitor, choose an activity and see one useful next step. Every choice is optional. No streaks, overdue tasks or mandatory lessons.

Tyria Companion is the working display name. Keep the existing WPF application, project names, installer identity and data paths. Use a simple compass icon, charcoal surfaces, a blue-violet focus accent and clear English labels. Reserve gold for Legendary items. Keep status text readable without color.

## 1. First release — Choose a session

Start with Home and one working path through Masteries. Reuse that layout for the other three activities before shipping. Keep the existing tools accessible throughout.

```text
Tyria Companion                       Last sync  ·  Sync now  ·  Settings

What do you feel like doing today?

  [ Masteries        ]                [ Story            ]
  [ Fractals         ]                [ Raids            ]

  Continue last session

  Legendaries          Collections       Fashion Studio
```

- [x] **Home.** Add a Home view in [the WPF app](src/Gw2LegendaryTracker.App/Views/MainWindow.xaml). Open it on launch. Replace the automatic last-tab restore with an optional Continue action when a session exists. Preserve navigation to Account, Collections and Masteries from existing commands.
- [x] **Layout.** Use four large keyboard-accessible tiles in a 2×2 grid. Reflow on smaller windows. Keep the sync status and settings visible. Move explanations, charts and guides behind a detail action.
- [ ] **Masteries.** Read `NextStep` from [MasteriesViewModel](src/Gw2LegendaryTracker.App/ViewModels/MasteriesViewModel.cs). Show the objective, location if available, why it matters and Open plan. If the plan is empty, offer import. If complete, show completion and a way to choose another activity.
- [x] **Session view.** Show one current action with prerequisites, Why this helps, Show another and Change activity. Keep the selected step visible without hovering, dismissing popups or interacting with the game. Store session state independently of goal order and checkmarks.
- [x] **Story.** Let the player pick a chapter and save the next objective manually. Resume it after a restart. Label manual progress and never assume a chapter is complete.
- [x] **Fractals.** Start with a Tier 1 example. Show one preparation step, a short encounter summary and one DPS action. Offer an optional explanation of infusions and Agony Resistance.
- [x] **Raids.** Start with one beginner encounter. Show a short pre-fight summary covering the main danger and what a DPS player should do. Link to an optional explanation of subgroups.
- [ ] **Second monitor.** Remember window bounds, display and maximized state. Restore within the available work area if the second display disappears. Never force the overlay or take focus on sync. Test switching focus with fullscreen GW2 and document any game minimization.
- [ ] **English.** Translate existing Dutch UI strings, tooltips, errors and accessibility labels across the main window, dialogs and overlay. Centralize reusable copy. Keep user notes and imported text unchanged.
- [ ] **Offline and privacy.** Keep local plans, saved choices and cached progress available without a connection. Display last successful sync, distinguish unknown from zero and keep account setup optional for manual guidance. Keep API keys out of logs, exports and example profiles.

### Release checks

The local Windows preview includes the activity tiles, session persistence and window placement. The new views use English. Existing tracker screens still need translation. Offscreen WPF renders covered 2560×1440, 2048×1152, 1707×960 and narrow windows with sample data. Physical monitor changes and fullscreen focus still need a live check.

- [ ] At 2560×1440 with 100%, 125% and 150% scaling, all four tiles fit without scrolling. Verify keyboard focus and a narrower single-monitor fallback. Confirm the next action is readable from the game seat.
- [ ] From a fresh profile, reach a useful Fractal or Raid tip in one selection without an API key. With an existing plan, match the exact next Mastery step in the main view and optional overlay.
- [ ] Test upgrading an existing profile, switching activities, restarting offline and reconnecting with partial permissions. Verify plans, Legendary material allocations, Collections, Fashion Studio and settings remain intact.

## 2. Find an enjoyable main

Use the [interview profile](docs/profession-finder-profile.md) for the first comparison. Make a two-build trial usable before expanding the catalog.

- [x] Start with the familiar Engineer and a Revenant alternative. Show the build, weapon set, playstyle, chief drawback and guide link. Allow a trial without buying gear or linking an account.
- [ ] Save an editable local preference profile. Ask separately about pace, rotation complexity, timing, mobility, range, role flexibility, weapon variety and visual effects. Allow an unknown answer.
- [ ] Compare specific builds across all nine professions. Record source URL, balance version, weapons, role, range, rotation type and movement restrictions. Flag missing or outdated information.
- [ ] Show five candidates with a reason to try each one and a drawback. Count only weapons used by the build. Show alternative roles on the same character separately. Keep damage benchmarks out of the enjoyment ranking.
- [ ] Allow the player to mark dealbreakers, review exceptions and change preferences. Test that a fast, simple build can rank above a complex one and that an unknown attribute never counts as a match.
- [x] Let the player compare two builds after playing. Ask whether timing felt satisfying, movement felt free and they would play another encounter. Save a favorite and let them change it.

### First comparison

Use the following Snow Crows raid builds as examples for the first playtest. Check unlocks and equipment before suggesting a purchase. Solo suitability needs its own assessment.

| Profession | Build | Question for the player |
| --- | --- | --- |
| Engineer | [Condition Amalgam](https://snowcrows.com/builds/raids/engineer/condition-amalgam-steamshrieker-spear) | Does the repeating loop stay enjoyable when you have to dodge? |
| Revenant | [Condition Quickness Conduit](https://snowcrows.com/builds/raids/revenant/condition-quickness-conduit-spear-mace-axe) | Does timing stance swaps feel rewarding or distracting? |
| Guardian | [Power Willbender](https://snowcrows.com/builds/raids/guardian/power-willbender-spear-greatsword) | Does the pace outweigh the forced movement? |
| Warrior | [Power Berserker](https://snowcrows.com/builds/raids/warrior/power-berserker-tactics-spear-greatsword) | Do animation locks interrupt the flow? |
| Elementalist | [Power Evoker](https://snowcrows.com/builds/raids/elementalist/power-evoker-scepter-dagger/) | Is the extra learning effort worth it? |

## 3. Learn while playing

- [x] Add optional daily Fractal choices by tier, manual AR comparison and direct links from the schedule to encounter guidance.
- [x] Add Focus mode, local encounter notes, raid navigation and direct DPS access. Show the saved scale or boss on Continue.

- [x] Prototype a short replayable animation showing how subgroups and boon distribution work. Follow with squad roles, infusions and Agony Resistance.
- [x] Replace rotating tips with the [handbook](docs/handbook.md) for all 100 Fractal scales, eight wings and standalone encounters. Filter by map, keep the exact scale and boss selectable, and show account reward level separately.
- [x] Separate collection routes, progress and settings. Keep the current Mastery step beside the plan. Split project costs, inventory, vendors, settings and Fashion Studio tools into focused views.
- [ ] Confirm live map matching during a Fractal and raid with the game running. Expand normal-mode notes with replayable mechanic animations and separate Challenge Mode strategies.
- [ ] Explain the purpose of key traits and skill combinations for the selected build.
- [x] Investigate permitted Snow Crows imports using [Condition Antiquary](https://snowcrows.com/builds/raids/thief/condition-antiquary-dagger-only). Distinguish openers, repeating loops and conditional priorities. If import fails, show the original guide and allow manual entry.
- [x] Build a practice panel on the second monitor with editable bindings, highlighted current and next keys, adjustable speed, pause, resume from a chosen step and restart opener. Label timed guidance clearly. Never present a guess as a detected cast.
- [x] Offer an optional compact [practice strip](docs/combat-helper.md) with current and next keys, pause, step and utility assignment.
- [x] Import verified five-skill guide bars and save custom utility order, keys and linked follow-up skills.
- [x] Edit profession keys F1–F7, assign multiple skills per slot, import Amalgam morph order and distinguish Antiquary artifact types.
- [x] Locate the skill bar automatically, confirm visible timers and recognize supported key labels locally.
- [x] Match the active specialization, suggest practice and use the equipped land utility order when verified.
- [x] Add short profession exercises and optional skill explanations during playback.
- [x] Add Follow play using observed cooldown starts and matching direct ArcDPS strikes, with manual advance for missing signals.
- [ ] Validate an active countdown against the visible game after a player cast, including charges and bar changes. Test additional fonts and UI scales.
- [ ] Validate an active GW2 countdown against the HUD reader, including Alacrity, Chilled, kits and Amalgam F4–F5.
- [x] Review recent pulls using median DPS and recurring boon or damage gaps.
- [ ] Verify hotkey conflicts, focus and right-click utility assignment with GW2 in Windowed Fullscreen.
- [ ] Test separate utility layouts for Revenant legends and verify transformed skill keys.
- [x] Add an optional personal DPS overlay with [ArcDPS bridge documentation](docs/dps-meter.md).
- [x] Use ArcDPS as the only live DPS source.
- [ ] Compare live ArcDPS totals and recorded reports for a training golem with pets, strike and condition damage.
- [ ] Check ArenaNet rules and available data before committing to live skill detection, automatic keybinding import or combat log integration. Keep practice usable without additional tools.

## 4. Plan longer goals

- [x] Browse Mastery Insights by expansion and map, hide collected points and estimate the filtered route using personal times, plan estimates or a budget.

- [x] Show armor route introductions and compare the next action on two projects without changing materials or priority.

- [ ] Explain Legendary armor routes and show prerequisites, existing unlocks and next steps. Reuse tracker data for weapons, trinkets, runes and sigils.
- [ ] Connect optional Mastery, story, achievement and Fashion Studio goals where activities overlap.
- [ ] Offer a comparison of the player's next two Legendary goals using available materials and play preferences. Require an explicit selection to change crafting priority.
- [ ] If a supported data source is available, add opt-in training history per build and comparable practice conditions. Keep DPS feedback separate from profession recommendations.
