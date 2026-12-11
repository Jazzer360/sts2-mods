# Backlog plan

The ordered plan the long-tail rounds take their work from: every open item in [TRACKER.md](TRACKER.md) that waits on nothing (not the owner's call, an in-game check, a hold or a report still to come), grouped into rounds of about two and a half hours and ordered by value to the player. Wrong or `?` predictions in normal runs come first, then the audits that would catch them, then coverage, cleanup and performance. Keep it current: a round that finishes is marked done here (with its decisions) and its items checked off in TRACKER; an item found or closed on the way moves in or out; a round that turns out larger than planned is split, with what's left written down. Rounds are named by their items' text in TRACKER, so a search there finds each one.

Written in round 189 (2026-12-10, decision #724) from TRACKER's 183 open items.

## Rounds

Each round: its title, the TRACKER items it closes, what it changes on screen, and its risk.

### 1. Dampen's give-back followed — done (round 189, decision #723)
- **Items:** "Dampen's upgrades given back mid-play" (§14). Left as its sub-item: the `?` where the card being played is one Dampen downgraded, or where something later reads a card it may have upgraded.
- **On screen:** a play that kills the last Magi Knight that cast Dampen on you shows its outcome, where it showed `?` (the `?` the dev streams met most that today's code still gives).
- **Risk:** low: the upgrade takes the path random upgrades already take (`SimEngine.UpgradeCards`).

### 2. Small silent wrongs in single-player — part done (round 190, decisions #727, #728)
- **Done:** the Ki Chant item's last clause (each kind a play makes into a full hand followed into your discard pile, a card of unknown kind there as one: decision #727); "Replay: Reboot's later plays put the hand the board had into your draw pile" (decision #728); "Monologue replayed while a copy is already there" struck as stale (decisions #196, #434; a replay test pins it).
- **Round 2b (round 192):** done: "Drum of Battle with several cards exhausted" (decision #732; its energy after its exhaust's other listeners, one card or several), and part (h)'s note on Simpleton given from your hand (a drawn card now one its picks could take). Left: part (h) itself.
- **Left (round 2b), as round 190 wrote it:** "Drum of Battle with several cards exhausted" (one exhaust action per card, its reactions in turn; round 190 found the order wrong for one card too: its TRACKER note has the fix); "Mid-play card costs" part (h) (not silent today: a `?`; its TRACKER note says what to hold first).
- **On screen:** right numbers in rare plays (Mummified Hand's free card, Drum of Battle's energy at 0 energy with Dark Embrace).
- **Risk:** low to medium: each is local, with the golden fights to hold single-player.

### 3. `?`s after a made or picked card — done (round 194, decisions #735, #736, #737)
- **Done:** a made card's act when exhausted and keyword Ethereal read from its profile (decision #736; what Stampede or Simpleton could pick was read since decision #591); picked, rolled, whole-hand, Cleanse's and draw-pile auto-play exhausts joining `PileAutoPlays.ExhaustCards` (decision #735, round 192's plan); a copy that brings itself back auto-played from your hand followed (decision #737). Left as TRACKER notes: the exhausts still followed only by count (listed in "Picked exhausts..."), the copies whose pile needs your hand by card (the held refactor), part (h) (not cheap: `HandHeld` and `ListedHand` must hold Unplayable cards first), and a new finding, a card made into your hand with Hex on you (Hex's AfterCardEnteredCombat makes it Ethereal; the made profile isn't afflicted: a silent wrong, its own round; done in round 196, decision #739: made profiles built as they enter the fight).
- **Items:** "Aeonglass upgrading the Withers..." second half (a made card's other hand facts read from its profile in `SimEngine.AddToHand`: acting when exhausted, what Stampede or Simpleton could pick); "Picked exhausts aren't in `PileAutoPlays.ExhaustCards`"; "Auto-plays of cards in your piles, what's left" (the exhaust pile followed only by count, a card a list's auto-play listed that left its pile); "Cards that bring themselves back to your hand, what's left `?`" (a copy whose pile isn't followed).
- **On screen:** fewer `?` with Stampede, Simpleton, Eidolon and Knife Trap after a card is made or picked.
- **Risk:** medium: hand lists and pile profiles, the performance tests' bytes.

### 3b. One record of the exhaust pile (round 196 read it and left it: a round of its own) — fold done (rounds 198, 199: decisions #743 to #746)
- **Done:** round 196's three findings fixed on the two records as they are (decision #743: a copy leaving the pile takes its list entry by its exhausted profile and goes back as that entry; a card played from the list finds its held copy); an upgrade of the pile giving each listed profile its `UpgradedTo` (decision #744). The fold (round 199): the list is the player's own record (decision #745), the followed copies there are cards of it, each with its own profile, a group that went there in an order not held marked (decision #746); no golden fight, snapshot or performance count moved. **Left:** Soul Storm's Souls (the list built where Soul Storm is in your hand); the exhausts still followed only by count.
- **Items:** "Your exhaust pile's cards kept twice" (its TRACKER note has round 196's reading and the plan: one ordered list of exhausted profiles on `SimPlayer`, the followed copies a view of it, every move on it alone); then on that record, round 193's two: an upgrade of the exhaust pile giving each listed profile its `UpgradedTo` (today `ExhaustUpgraded`'s `?`), and Soul Storm's Souls a count of the list as the play goes ("Calculated damage and hit counts still read at the board"); then the exhausts still followed only by count ("Picked exhausts...": a card made and exhausted in one move, the turn-end Ethereal exhaust, an upgraded pile auto-play, `TakeAfterActing`).
- **On screen:** nothing from the fold itself (the golden, snapshots and performance counts must hold); after it, fewer `?` for Eidolon and Knife Trap after an upgrade or a copy's return, Soul Storm's damage after a Soul exhausts in the same prediction.
- **Risk:** medium to high: the state key's makeup (what merges) and the copies' identity change.

### 4. The Intent Forecast: an enemy that dies for certain in the coming enemy turn
- **Items:** from "The intent check's skips": "projection: an enemy died, which a projection doesn't work out" (43 skips in the dev streams, the intent check's most frequent; Phantasmal Gardener and Exoskeleton dying to Poison as the enemies' turn starts). The item spells out the work: `SimState.EnemyLoses` letting a lethal loss through while `FollowsEnemyHp`; the death guards admitting an enemy's death there; `Certain` keeping an enemy alive where only some branches killed it; the check skipping only a death the projection didn't have.
- **On screen:** an enemy certain to die in the coming enemy turn no longer has later turns in the Intent Forecast.
- **Risk:** medium to high (the projection's guards). **Ask first:** owner question 13 is about deaths in the projection's later turns; this is the first enemy turn's certain deaths only, but it's close enough that the owner should say it's in scope.

### 5. Multiplayer: what a teammate's cards and piles do — part done (round 191, decisions #729, #730)
- **Done:** a teammate's Stampede and Simpleton `?` in what's shown while their hand holds cards (decision #729); "Replay: a teammate's draws (Huddle Up)" (their piles by count, decision #730); The Fool's Covering Fire and Compost struck as stale (read from their code); Ignition's Plasma found modelled (the item kept open as the skip for a card added later).
- **Also (round 188's concern):** an enchantment read whole that the simulator can't compile is unread at run time and fails a catalog test (decision #731).
- **Left:** the Death Skull on Teammate Incoming Damage (a new mark: the owner's call); a teammate's draw pile by card (what they draw: their cards aren't read, `?` where a pick reads them).
- **Items:** "'aimed at a teammate; the simulator applies it to you' (Ignition's Plasma)" (the card's effects on the teammate it's aimed at); "Replay: a teammate's draws (Huddle Up)"; "The Fool, still open: Covering Fire and Compost (teammates)"; "Decision #93: what a teammate doesn't get yet" (their end-of-turn auto-plays and draw pile, the Death Skull on Teammate Incoming Damage); the Decision #92 sub-item that Incoming Damage, the Death Skull and lethal tabs should carry `?` while a teammate has Stampede (check first whether `WithoutTeammateHands` already does).
- **On screen:** co-op predictions for cards aimed at or acting through teammates; `?` where a teammate's Stampede decides.
- **Risk:** medium to high; may need two rounds. Single-player golden untouched.

### 6. Upgrades still unknown — part done (round 193, decision #734)
- **Done:** I Am Invincible alone in a draw pile not followed by card, and Howl from Beyond in your hand or exhaust pile, upgraded with every card there (decision #734). A card upgraded a second time looked at and left (its TRACKER note: only Dingy Dagger). Thrash's replay looked at and left (its TRACKER note: the take as a branch per Attack needs the hand held by profile).
- **Items:** "`CardCmd.Upgrade` still unknown" (I Am Invincible on top of an upgraded draw pile, Howl from Beyond in an upgraded exhaust pile, a card upgraded a second time); "Thrash's replay (its damage grows by the exhausted card's)".
- **On screen:** fewer `?` after Apotheosis-like upgrades with those cards; Thrash replayed shows its outcome.
- **Risk:** medium; rare cards.

### 7. Counts still read at the board — part done (round 193, decision #733)
- **Done:** Stack's discard pile (decision #442 had unblocked it: the count asked as the gain runs, decision #733). Soul Storm looked at and left (its TRACKER note: a count of Souls kept per class on a played card's exhaust).
- **Items:** "Calculated damage and hit counts still read at the board": Soul Storm (a per-class exhaust count); "A card's calculated base read at the board": Stack's discard pile (check first whether decision #442's discards into the followed discard pile unblock it).
- **On screen:** right numbers for those cards when they auto-play after a change in the same turn (rare).
- **Risk:** medium. Perfected Strike, Crescent Spear, Wah Symphony and Squeeze stay with the hand-by-card hold (their count's transforms need it).

### 8. Play check: the auto-played cards inside a play — part done (round 195, decision #738)
- **Done:** your own auto-plays inside a play held to the cards the game played, each at its target (Havoc, Cascade, The Devil, Uproar, Catastrophe, Beat Down, The Fool, Cho Chorus, Sly cards a discard took): the play's prediction made again with them, and the lethal, preview, state after the play, block, damage, budget, powers, drawn, returned, shuffle and no-tab checks held to it. Left (the TRACKER item's numbered list): a hand choice's pick auto-played, a teammate's card, a card made during the play, an exhaust pile not followed one by one; then the counts under the two new reasons.
- **Items:** "Auto-plays inside a play" (the auto-played card's identity per branch, the play held to the branches that played the same cards). The play check's largest gap group in the dev streams: about 145 skips (budget, state after the play, lethal, no tab, preview: "random auto-plays", "auto-played cards"; Calculated Gamble's Sly cards among them).
- **On screen:** nothing shown: the audit checks those plays.
- **Risk:** high; likely two rounds.

### 9. Play check: plays it can't hold yet
- **Done (round 197):** "another action ran during your choice" (decision #741: what the other action did taken back out of the state the play or potion left; its TRACKER item stays `[~]` for the cases still skipped). Left: the other items, none with a skip in the dev streams (stale tabs, The Hanged Man's extra turn, orbs channeled on a replay, Intangible's flash).
- **Items:** "'another action ran during your choice'" (15 skips); "'its tabs were computed before another play finished'"; "'an extra turn (no enemy turn to compare)' (The Hanged Man)"; "The play check's orbs channeled on a replay"; "Pipeline gaps found by the check": a player's Intangible flash on an enemy hit.
- **On screen:** nothing shown: audit.
- **Risk:** medium.

### 10. Play check: a play's simulation at its target, and the fight's end
- **Done (round 197):** a winning play's damage shortfalls (decision #742: its unlogged hits read as they're told to `Hook.AfterDamageGiven`; 34 skips in the dev streams).
- **Left (round 197's notes in TRACKER):** a player's death stopping the simulation (held for the owner: what Incoming Damage counts after your death, decision #459); the play's simulation at its target (no skip from a build after decision #680 yet); the power tabs' and Razor Tooth's checks on a winning play; the fight's end asked inside an action; block shortfalls on a winning play.
- **Items:** "'fired after a random hit or kill; no simulation to tell', ..." (the play's simulation at the target it was played at built when missing); "The fight's end, what's left" (a winning play's damage read from HP before and after, the power tabs' checks and Razor Tooth's on a play that ended the fight, a player's death stopping the simulation, the fight's end asked inside an action).
- **On screen:** nothing shown, except a player's death stopping the simulation (what follows your death isn't predicted).
- **Risk:** medium.

### 11. The forecast and intent audits' own gaps — part done (round 200)
- **Done:** the forecast frozen with its search still on its way as the turn ended (decision #747: built from its search once it has a result). Left in its item: a search with no result once the whole enemy turn is over (none in the dev streams). A teammate's end-of-turn picks held by the forecast and intent checks (decision #748). Left in "Multiplayer skips": a teammate's hand changing a play's tabs, and a teammate's pick from a hand not read (none of either in the dev streams). Not started: "Decisions, Decisions" (none of its skips in the dev streams; its plan is in its TRACKER item).
- **Items:** "The forecast audit skips 'the forecast was still on its way...'" (its search finished in the background, as a play check's is); "Multiplayer skips" (the audit holding the full-knowledge simulation); "Decisions, Decisions: one simulation of the whole play".
- **On screen:** nothing shown: audit.
- **Risk:** medium to high.

### 12. Play check: draw-reactive sources
- **Items:** "Draw-reactive sources ('fired on a drawn card; no simulation to tell'...)" (the drawn card's identity per branch held to the history's draws).
- **On screen:** nothing shown: audit.
- **Risk:** high.

### 13. Read from code: the engine's last rules for powers and relics — part done (rounds 202 to 204, decisions #753 to #756)
- **Done:** Kingly Kick's cost on draw (decision #753: its own cost change read as a step on the drawn card, the `?` after its own draw gone); "Cacophony (instanced copies)" struck as stale (read per copy since decision #196, a test pins it); Chains of Binding's BeforeCardPlayed (decision #754: the card played through a local; the class still stops at its AfterCardDrawn, so nothing runs from it); Stampede's and Simpleton's order (decision #755: the silent wrong, each now picking in its power's order on you, its amount read each round, one gained during the picks not picking; the engine's rule frozen on 300 generated fights, `Cases/stampede-simpleton-parity.txt`); Stampede's and Simpleton's end-of-turn auto-play read from code (decision #756: `AutoPlayFromHandStep`, a counter loop's live bound read each round for every read loop with `LoopBoundScanTests`, the phase's listeners split around I Am Invincible, no pick and no I Am Invincible once the fight is won; the parity case held but for 12 fights won during the phase). **Left, each with its plan in TRACKER's beta powers item:** Chains of Binding's AfterCardDrawn (Bound on the drawn card, a history count of this turn's Bound); Sword Sage (each Sovereign Blade's replay count followed, its three hooks); Drum of Battle's full reading (decision #529's three pieces).
- **Items:** "The beta powers neither read nor hand-written, ranked" group (1): Stampede's and Simpleton's end-of-turn `CardCmd.AutoPlay`, Chains of Binding, Sword Sage (with "The AfterRemoved left for the hand-written models": Sword Sage); "Part B3's card hooks": Kingly Kick's cost on draw, Drum of Battle's full reading; "Cacophony (instanced copies)".
- **On screen:** nothing shown (the same predictions from the game's code; engine rules retired, a game update followed without a hand edit).
- **Risk:** medium; parity tests on 300 generated fights as earlier conversions.

### 14. Read from code: enemies — part done (round 201, decisions #749, #750)
- **Done:** Reattach's `DoReattach` (decision #749): the board's move was built whole already (isReviving back to false and the heal); the scans reviewed it as not built, asking the abstract `DecimillipedeSegment` and its live-fight test of a model with no fight. Knowledge Demon's counter (decision #750): its branch's field read as its property's counter, its Curse's count kept on its guard and the live fight, and a scan for the next branch test of changing state decided when read. Nothing shown changed by either (the forecast's three turns never reach Knowledge Demon's branch after a projected Curse).
- **Part done:** Wuppy's `AfterCurrentHpChanged` (decision #751): its `CurrentHp` setter, kept in its field and its DynamicVar, reads now; the hook stops at its pet creature (`creature != CombatWuppy`, `CombatWuppy.CurrentHp`), with the way to finish in TRACKER's beta-powers item, (3) Wuppy. Nothing shown depends on it.
- **Items:** "Moves the enemy turn doesn't follow yet": Reattach's `DoReattach` (Decimillipede's heal of its segments); "Flags the simulator could follow instead of deciding when read": Knowledge Demon's counter; the beta relics' gap (3) Wuppy's `AfterCurrentHpChanged`.
- **On screen:** right Intent Forecast turns for Decimillipede and Knowledge Demon where they depend on these.
- **Risk:** medium.

### 15. Reader and scan robustness — part done (round 208, decision #766)
- **Done:** counter loops' start and step asked by every reader (decision #766); the first board's reads the load missed (the cards' powers applied and cards made, the monsters' own counters), so `FirstBoardReadTests` passes alone; "Hand room outside the engine's rule" struck as stale (a catalog check holds every play's hand change to the card leaving). **Left:** the value-key scan on main's models (main's DynamicVars keys can't be asked of a loaded game: they'd be read from each class's `CanonicalVars` code, its var classes' default keys from their constructors) and the adapter's own value keys (today's literal keys in the adapter are generic card values asked of any card: `Cards`, `Energy`, `CalculationBase`...); the card reading's IL walk (`RunReminders.CardsFrom`: a refactor of the run reminders' card reading onto the program). Round 209 sized it and left it for a round of its own: the program doesn't hold what the walk reads. A property of the model listing cards (the Trash Heap's `Cards`, Archaic Tooth's `TranscendenceUpgrades`) is a query in the program, not its getter's own program; a pool used without a reward (the Museum's curses) and a `ModelDb.Card<T>` that no step's value uses are in no step; and the walk's count of `CardCreationOptions` made is the check that the program holds every reward. So the reader first needs each such getter read as its own program and the option reading's values listed whole, then the walk becomes that check (`OptionCardsSnapshotTests` holding every option's cards the same).
- **Items:** "Counter loops' start and step" (ask `CountsFromZeroByOne` where readers assume it); "The value-key scan on main's models, and the adapter's own value keys"; "The card reading still reads from the IL what the program doesn't hold"; "`FirstBoardReadTests.AfterTheLoadsReadTheFirstBoardReadsNoCode` run alone fails"; "Hand room outside the engine's rule" (likely stale since decision #189's made cards through `SimEngine.RoomIn`: check `PerPlayRuleTests`' review of the clamp, then strike).
- **On screen:** nothing: a game update caught before players meet it.
- **Risk:** low.

### 16. Performance: board reads and copies — part done (round 208, decision #767)
- **Done:** §24 item 8, the board's own facts one shared object (about 3% less memory a simulation). **Left:** Simpleton's draw-pile profiles (keeping a card's play between reads needs to know what its play read, and building it only once a draw is possible needs every draw a turn could make told: each a round's design of its own); the merged locals as a sequence (a reader change: a new value kind binding a local once, made where the reader merges a local's ways, `ModelProgram`'s `WaysValue`, then taken by the evaluator, the hook reader's first-way rule and the read models' JSON, so every read model's snapshot moves; round 209 left it for a round of its own); §24 item 9 (an enemy's fixed parts: its fields go through the branch reuse guard's own Read and Written, so a shared part needs the guard taught first) and item 13 with it.
- **Items:** "Simpleton's draw-pile profiles" (9 ms a board read with 40 cards: keep each card's play between reads); "A read model's merged locals as a sequence" (Vulnerable's 42 KB); §24 items 8 and 9 (the board's facts and an enemy's fixed parts as shared objects), item 13 (reason strings in the key) only with them.
- **On screen:** smoother frames on Simpleton boards; less memory per state.
- **Risk:** medium; the performance tests' counts move by design (each with its reason).

### 17. Performance: searches that stop at their caps
- **Items:** §24 item 25 "The Fool's and The Devil's cap cases still stop at their caps" (a partial order, per-hook footprints, play counters, draws during an auto-play); "Decision #107 follow-up: chains inside one step run separately on every branch" (merge chains across branches).
- **On screen:** those boards' tabs settle instead of stopping at a cap (violet).
- **Risk:** high; likely two rounds or more.

### 18. Tests where the simulator is least held — part done (rounds 208, 209)
- **Done:** the auto-plays of your piles' cards' unfollowed cases (`Sim/SimEngine.AutoPlays.cs` 79.5% to 90.1%); the followed copies' moves (`Sim/SimEngine.Copies.cs` 87.6% to 96.2%, round 209); the hand-written models' helpers' one rule left unheld, which classes decide a play's count (round 209: the rest of `Sim/Models/SimModel.cs`'s misses are empty base hook bodies, line-chasing). **Left:** mutation testing file by file (a run per file is long: a round of its own).
- **Items:** "Tests: the simulator files coverage shows least run" (BlockModels, EnemyModels, ProcRelicModels); "Tests: mutation testing ... file by file".
- **On screen:** nothing.
- **Risk:** low.

## Not in a round

**Struck as stale in round 189** (each checked off in TRACKER with the decision that did it): your next turn's start's listeners (round 173's check, decision #646; Mayhem's card is its own owner item); an attack intent's damage adding its own power (decision #617's scan); the other turn's-end listeners at the enemies' turn end (round 173's check, decisions #713, #718); the remaining approximations (decisions #201, #182, #193); event options through a delegate (decisions #350, #356); ProcAudit's name lists (decisions #717, #720); Memento Mori's target (decision #320); the pipeline follow-ups (decisions #233, #494); Kunai's, Shuriken's and Game Piece's keys (decision #182); Ethereal cards exhausted at the end of the turn (decision #704); the fight's own listeners outside the ledger (decision #698); Dread mode's dominions (decisions #695, #698). Part (b) of "Mid-play card costs" (Tangled, decision #478) is struck inside its item.

**Ideas or wishes, not gaps** (left out of the rounds; each is a new feature or display call for the owner): grid snap while dragging; a reminder for Doubt, Shame and Debt; the health-bar preview; a shuffle tab on draw potions (a new source on potion tabs: indicator density); "Review accuracy" (no gap named: the coverage reports and snapshot checks already do it); draw profiles split by a condition's filter ("worth splitting only when a later play asks it"); Decision #95's totals of the forecast's odds; "every card's search repeats the end of turn" ("measure first"); a dev-only bookmark hotkey and replay export; Incoming Damage's distribution on hover; a floor for lethal chance tabs; the multiplayer shared queue's tabs through teammates; the owner's crossed tab for hand-counting relics; the Decision #87 stage 3 note (a note on the game's rules, which the engine follows: `SimEngine.RoomIn`).

**Watch, nothing to do until the game adds a case** (each item says so; a scan, snapshot or the coverage ledger catches the next one): card removal reacting relics; a card's damage to every creature; afflictions a loop gives; a death's removal of an enemy's powers; the power removals' order; a copy's values that aren't whole; a hook run that branches then asks again; the wake roll's BeforeSideTurnStart; Imbalanced on a hidden intent; a move changed by a monster whose hooks don't read whole; AfterFlush and BeforeFlush; the acting cards' timing; an enemy move's block; card commands not translated; `ApplyKeyword`, `GainArrowSlot` and the shapes not followed; the skip reasons without an item ("none in the dev streams").

**Waiting on the owner** (`.claude/owner-questions.md`): Mayhem's card; a stun the projection sees coming; the enemies' turn start's unmodelled listeners (`?` shown); the relic-pool icon; how many cards you pick; a potion thrown at a teammate; potion tabs for relics reacting to a potion; hand full, not compared; Entropic Brew; Imitation Learning's copy; the wake comparison without move rules; the next intent from the simulated state; a count of the fight's log a prediction can't follow; a dead Decimillipede segment's later turns; Unceasing Top's number; Possess Strength and Speed; the 2.0.1 reports left open.

**On hold:** your hand by card for the whole turn, and everything waiting on it (an exhaust's card still not known, Pael's Eye without a pick, Apotheosis with an Ethereal card whose upgrade takes Ethereal away, which card a random discard or exhaust takes, Flechettes, Tune's hand).

**Round 188's area:** enchantments read from their code ("Enchantments left"): done in round 188 but for Goopy's AfterCardPlayed (Slither read, listening from its card's place, decision #725; Imbued's first-turn auto-play and Clone's rest-site option told not run from their code, decision #726; Goopy's left with its TRACKER note, nothing shown missing it); "`CardCmd.Enchant` in a shape not followed" follows it.

**In-game checks, play tests and play-data reads** (every "Test in game", "Verify in game", "Play test", "Check in game" item, the per-frame and dashboard follow-ups, the Sentry quota, the black-screen watch, Decision #107's numbers from the `[sim]` logs, the Necrobinder report and the capture failures waiting on a report): they need the game or the owner's sessions, not a round.
