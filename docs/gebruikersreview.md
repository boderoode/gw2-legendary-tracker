# Tyria Companion als tweede scherm

17 december 2026 · Productreview voor een vaak solo spelende PvE-speler met weinig vaste speeltijd.

## Wat ik zou veranderen

De grootste drempel zit tussen het kiezen van een activiteit en het daadwerkelijk beginnen. De tracker kent veel materiaaltekorten en het handboek kent honderd schalen. Bij het inloggen wil ik eerst weten welke stap ik vanavond kan doen. In een gevecht wil ik met één blik zien wat me de vorige keer de das omdeed.

De onderstaande forumdiscussies geven voorbeelden van ervaringen van individuele spelers. De volgorde komt uit het interview en de huidige functies van deze app. Het is geen representatieve peiling.

| Moment | Wat ik als speler tegenkom | Beslissing |
| --- | --- | --- |
| Na een pauze | Continue vermeldde alleen een activiteit. [Terugkerende spelers op het officiële forum](https://en-forum.guildwars2.com/topic/164065-returning-player-feeling-overwhelmed/) beschrijven hoe ze zich op één doel richten. | Continue noemt nu de laatst gekozen fractal of raidboss. Behoud de vier tegels. Laat achterstallige taken en streaks weg. |
| In de fractallobby | De lijst gaf geen antwoord op welke schaal vandaag telt. [Quickplay-spelers bespreken dit onderscheid](https://en-forum.guildwars2.com/topic/162846-quickplay-new-players-and-the-long-term). | Vandaag toont de opties voor jouw tier. Recommended heeft één exacte schaal. Een pijl geeft de keuze aan. AR komt van je eigen invoer. [Kalender en spelregels](https://wiki.guildwars2.com/wiki/Fractals_of_the_Mists#Daily_Fractals). |
| Bij de volgende pull | De gids vergde dezelfde invoer voor iedere boss. [Spelers bespreken bewerkbare encounterkaarten en navigatie in GW2 TLDR](https://www.reddit.com/r/Guildwars2/comments/1xkg1do/i_made_a_blish_hud_module_for_gw2_tldr_so/). | Focus mode laat de kaartstatus, gevaren, DPS-actie en eigen notitie staan. Bij raids wissel je met Previous en Next. |
| Na de pull | Een gemiddelde over alle vijanden zegt weinig over één boss. [Spelers bespreken hoe rol, adds en encounter de uitkomst beïnvloeden](https://en-forum.guildwars2.com/topic/126033-dps-checks/). | Houd de aanduiding All targets zichtbaar. Vergelijk alleen runs met dezelfde omstandigheden en valideer de live meting eerst. |

## Welke uitbreiding levert het meest op?

1. **Twee builds uitproberen.** Je plezier is belangrijker dan de ranglijst. Begin met je vertrouwde Engineer Amalgam en een Revenant-variant uit het [profiel](profession-finder-profile.md). Neem dezelfde bekende fractal. Beoordeel tempo, bewegingsvrijheid en of je na een dodge je rotatie terugvindt. Beslis pas daarna welke je nog eens wilt spelen. [Spelers over het kiezen van een main](https://www.reddit.com/r/Guildwars2/comments/17ry31i/finding_your_main/). Succes betekent dat je zonder gearaankoop of API-sleutel twee ervaringen kunt vergelijken en een favoriet kunt wijzigen.
2. **Oefenen met concrete feedback.** Splits een build op in opener, herhaalbare kern en herstel na onderbreking. Laat een speler bij de trainingsgolem één onderdeel herhalen. Houd simulatie en meting zichtbaar gescheiden. Vergelijk pas met eerdere pogingen als doel, rol en buffs overeenkomen. [Discussie over instappen in raids](https://www.reddit.com/r/Guildwars2/comments/1ph8af8/tips_for_newcomers_to_raids/). De [ArcDPS-interface](https://www.deltaconnected.com/arcdps/api/README.txt) levert events vertraagd. Gebruik die gegevens voor terugkijken.
3. **Eén volgende stap voor een legendary.** Laat bij een gekozen item eerst zien wat je via gameplay of een tijdslot moet verdienen en welke bestaande activiteit tegelijk meetelt. Laat daarna de materiaallijst zien. [Spelers bespreken de aanpak van hun eerste legendary](https://en-forum.guildwars2.com/topic/137036-starting-full-legendary-equipment-grind-where-to-start/). Succes betekent dat je direct een concrete taak ziet met bron en vereisten, zonder stiekem de craftingvolgorde te wijzigen.
4. **Masteries en Collections toegankelijker maken.** Maak het eerste scherm bruikbaar zonder importbestand, toon wat voor een unlock ontbreekt en houd één route in beeld. Laat een lege syncstatus onbekend blijven. Gebruik dezelfde termen voor dezelfde acties in het Engelstalige handboek, de oudere tracker en de overlay.

## Controle en resterende risico’s

De WPF-weergave is met voorbeelddata beoordeeld op brede en smalle vensters. De dagselectie is via het gekoppelde knopcommando getest. Tests beslaan alle 15 sets, de vier tiers, UTC-reset, schrikkeldag, live kaartfilters met voorbeeldsignalen, AR en notities na herladen uit SQLite. Een echte fractal, raid, wissel van personage en de leesbaarheid vanaf de speelplek op de tweede monitor blijven praktijktests. Het schema komt uit een lokale kopie van de tabellen. Wijzigingen door ArenaNet kunnen een update vereisen. De app detecteert geen dagelijkse voltooiingen en herkent geen bossfase.
