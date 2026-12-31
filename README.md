# Vassal Ambitions - v0.2.0 (Phases 0 to 7)

Target: Mount & Blade II: Bannerlord 1.3.7, base game.

AI vassal clans get an ambition (content, more fiefs, the crown, independence) and a discontent value from 0 to 100.
Discontent escalates through four stages: quiet wish, open grievance, plotting, action.

## Build

1. Check `GameFolder.props`: it must point at your Bannerlord install (the folder that contains `bin` and `Modules`).
2. From inside this folder run:

       dotnet build -c Release

3. The build assembles the finished module in `dist\VassalAmbitions\`:

       dist\VassalAmbitions\
         SubModule.xml
         bin\Win64_Shipping_Client\VassalAmbitions.dll

   Copy that one folder into `<Game>\Modules\` (so you get `<Game>\Modules\VassalAmbitions\SubModule.xml`) and enable
   "Vassal Ambitions" in the launcher. Nothing else from this project folder is needed in the game.

To skip the copying, build with `dotnet build -c Release /p:DeployToGame=true` and the module (and the options add-on below, if it was built) is copied into the game's
`Modules` folder for you (your `settings.txt` and `error.log` there are never overwritten).

On first launch the mod writes `settings.txt` next to `SubModule.xml` in the game's module folder. Edit it and run
`vassal_ambitions.reload` to apply changes (or use the in-game options, below). Errors from game actions are written to `error.log` in the same place as well as
shown in the message log.

## In-game options (Mod Configuration Menu)

If the Mod Configuration Menu (MCM, formerly MBOptionScreen) is installed, every setting can be changed in the game itself, under **Mod Options > Vassal Ambitions**
(from the main menu or the in-game Options screen). Changes take effect at once and MCM remembers them.

How it works: the build makes a second, optional module next to the main one.

    dist\VassalAmbitions\        the mod
    dist\VassalAmbitions.MCM\    the in-game options (only built if MCM is found)

- The build looks for `MCMv5.dll` in `<Game>\Modules\Bannerlord.MBOptionScreen\bin\Win64_Shipping_Client\` (and `Bannerlord.MCM`). If yours is somewhere else, build with
  `/p:McmDllPath="C:\...\MCMv5.dll"`. It reads MCM's module id from its `SubModule.xml` for you. If MCM is not found, the build says so and carries on without the add-on.
- Copy **both** folders into `<Game>\Modules\` and enable **Vassal Ambitions - in-game options** in the launcher as well. It needs MCM, so leave it off if you do not use MCM;
  the main mod never needs it and works the same without it.
- With the add-on on, MCM owns the settings: `settings.txt` is still read once at start-up so MCM starts from your values, but it is no longer re-read when a campaign starts,
  and `vassal_ambitions.reload` tells you to use the options screen. Turn the add-on off and `settings.txt` takes over again.
- The options page is generated from the settings list (135 options in 12 groups, each with its hint text). A later version of the mod regenerates it.
- Not compiled against MCM here. If the build reports errors in `McmAddon`, send them to me: the likeliest spots are the attribute names and namespaces
  (`SettingPropertyInteger`, `SettingPropertyFloatingInteger`, `SettingPropertyBool`, `SettingPropertyGroup(GroupOrder = ...)`, `AttributeGlobalSettings`) in your MCM version.

## What each phase does

**Phase 2, scoring.** Every week each vassal's discontent moves 20% of the way towards a target built from:
the leader's relation with the ruler, land shortfall for the clan's tier, honor / calculating / valor, whether the clan
rivals the ruling clan, the kingdom's wars, and the clan's wealth rank. Events nudge it directly: gaining or losing a fief,
a new war, another clan getting land while this one is short, a marriage tie to the ruling clan. Every weight is in `settings.txt`.
`vassal_ambitions.explain <clan>` prints each term.

**Loyalty overrides inclination.** A lord's temperament pushes him towards the crown or independence, but ties to the ruler can override it.
A *loyalty bond* from 0 to 1 is built from the leader's relation with the ruler (it starts to count above relation 30 and is full at 100),
his best relation with the ruling clan's other adults (up to +0.3), and a marriage tie to the ruling clan (+0.2).
- The score for the crown and for independence is multiplied by (1 - bond), so a bond of 0.7 leaves 30% of the wish; the score for wanting more land is reduced by half as much.
- At a bond of 0.6 or more, a clan that was after the crown or independence drops it at once and becomes content, with a message if it is in your kingdom
  ("has put aside any thought of the throne, out of loyalty to ...").
- At 0.5 or more it will not join anyone's plot or back a claim, and it will not be sent into a Diplomacy faction against the ruler.
- A bond also lowers discontent (up to 15 points at a perfect bond), and a loyal content lord says so when asked.
- `vassal_ambitions.explain <clan>` shows the bond and what it did to the scores. Every number is in `settings.txt` (`Loyalty...`); `LoyaltyOverrideStrength = 0` switches the whole thing off.
- A clan already inside a Diplomacy faction is not pulled out of it; the link only stops loyal clans from entering one.

**Phase 3, petitions.** A clan whose ambition is more fiefs and whose stage is open grievance or higher petitions the ruler
(at most once per 60 days). An AI ruler grants a spare castle or town (never its capital) or refuses. A player ruler gets a prompt:
grant one of your own fiefs, promise land within 90 days, or refuse. Refusals and broken promises cost relation and raise
discontent. A clan that reaches the action stage after a petition defects to the kingdom whose ruler it likes best
(never the player's).

**Phase 4, independence.** A clan with the independence ambition at the plotting stage starts a plot and recruits up to three
discontented friends. Rumours appear in the message log if you belong to that kingdom. After at least 21 days, once the leader
reaches the action stage, it sends an ultimatum. An AI ruler refuses. A player ruler chooses to grant independence (peaceful
split) or refuse. If refused, the clans leave with their fiefs, found a new kingdom and declare war. There is a 120-day cooldown
per kingdom and a cap on plots and kingdoms.

**Phase 5, the crown.** A clan with the crown ambition at the plotting stage starts a claim (same plot code as independence)
and recruits up to four backers. A clan backs the claim by a score that weighs its relation with the claimant and with the ruler,
its own discontent, how strong the claim looks next to the ruling clan, and honor. After at least 28 days, once the claimant reaches
the action stage, the civil war starts: the claimant and backers leave into a temporary kingdom and declare war on the loyalists.
If you are a vassal in that kingdom you are asked which side you are on (unless you had promised to back the claimant).
The war is decided by who holds the fiefs: rebels win at 75% of them (or if the ruling clan loses all its fiefs), and lose at
10% (or if the claimant loses all fiefs). After 200 days the side with more fiefs wins.
- Rebel victory: everyone merges back into the old kingdom, the claimant becomes its ruler, the temporary kingdom is destroyed.
  The deposed ruling clan stays as a vassal with a relation penalty (setting `CivilWarExileDeposed = 1` makes it leave). If that is you, you choose: swear fealty or go into exile.
- Rebel defeat: backers return with a relation penalty, the claimant is exiled (joins another kingdom or goes independent), the temporary kingdom is destroyed.
Both sides of a civil war are left alone by petitions and plots until it ends.

**Phase 6, player interaction.**
- Conversation with a clan leader gains three options: ask how they feel (honest only if they like you or are about to act),
  offer a gift (cost 400 per clan tier, once per 30 days, insults honorable leaders), and, if you are a vassal of the same kingdom,
  promise to stand with a lord plotting against the ruler. A promise means you join their new kingdom or civil war when it happens.
- Messages: grievances, rumours of plots and recruits, ultimatums, defections, breakaways and civil wars appear in the message log
  (amber for warnings, red for the big events). You only hear rumours about your own kingdom.
- Overview: Ctrl+Shift+O (or `vassal_ambitions.overview`) opens a text overview of your kingdom's vassals, their mood, and the plots you know of.
  A graphical screen and Mod Configuration Menu support are not included; `settings.txt` covers tuning.

**Phase 7, balance.**
- Caps: at most 2 breakaways, 1 civil war and 6 defections per in-game year (84 days) across the world, plus per-kingdom cooldowns
  (120 days after a breakaway, 240 after a civil war), a cap on plots, and a cap on the number of kingdoms.
- `vassal_ambitions.stats` shows what happened each year and the average per year, for tuning rebellion frequency
  (the open question in the roadmap: raise or lower the thresholds and caps in `settings.txt`).
- Feature switches in `settings.txt` (`EnablePetitions`, `EnableDefection`, `EnableIndependence`, `EnableCivilWar`, `EnableDialogue`):
  set one to 0 to find which feature conflicts with another mod.

## Diplomacy mod addon

If the Diplomacy mod (Bannerlord.Diplomacy) is loaded, Vassal Ambitions works as an addon to it. Diplomacy already has rebel
factions that demand abdication or secession (newer versions also let a clan claim the throne), and its own civil war. So instead of
running a second civil war system, this mod feeds clans into Diplomacy's factions:

- A clan whose ambition is **the crown** (and has reached open grievance or higher) joins, or starts, a faction that demands the throne
  (or abdication, if that Diplomacy version has no throne demand).
- A clan whose ambition is **independence** joins or starts a secession faction.
- Any other clan that **does not want the ruler**, meaning it is bitter (discontent 45+) and on bad terms with the ruler (relation -15 or worse),
  joins or starts an abdication faction.
- It joins the largest faction in its kingdom with the matching demand, or starts one if none exists. Diplomacy's own rules still apply
  (influence cost, cooldowns, tier needed, clans already in a faction), and if Diplomacy refuses, the clan simply tries again later.
- While the link is active, this mod's own breakaways and civil wars are switched off, so there is only one civil war system. Its plots stay
  secret too (no "plotting" notices for crown or independence). Petitions, defection, discontent, conversation, bribes and the overview carry on.
- Diplomacy decides when a faction starts its rebellion, by its own strength rules. Nothing here forces it.

Settings (`settings.txt`): `UseDiplomacyFactions` (0 turns the link off and brings back this mod's own plots and civil wars),
`DiplomacyAbdicateRelation`, `DiplomacyHostileMinDiscontent`, `DiplomacyJoinCooldownDays`, `DiplomacyMaxActionsPerWeek`, `DiplomacyTrace`.

Console: `vassal_ambitions.diplomacy` shows whether the link connected, the demand types it found and every faction in every kingdom,
and writes `diplomacy_api.txt` (Diplomacy's civil war classes and methods). `vassal_ambitions.dip_start <clan>` starts the rebellion of the
faction that clan is in. With the link active, `rebel` and `coup` put that clan (and up to three friendly clans) into a Diplomacy faction.
`diplomacy.log` in the module folder records what the link did each week and why anything was refused.

How it connects: this mod does not reference Diplomacy when it is built. It finds Diplomacy's classes (`CreateFactionAction`, `JoinFactionAction`,
`RebelFaction` and so on) by name when the game runs, so it loads fine without Diplomacy. I could not read Diplomacy's source to get the exact
method signatures, so the link works them out at runtime. If it cannot, it says so in a message at start-up and nothing breaks.

Diplomacy has separate builds for different game versions. You need the build that matches your game (1.3.7).

## Console commands

Open the in-game console and type these (clan names may be partial and contain spaces):

| Command | Does |
|---|---|
| `vassal_ambitions.list` | every vassal's ambition, stage and discontent |
| `vassal_ambitions.explain <clan>` | inputs, scores and every discontent term for one clan |
| `vassal_ambitions.review` | run a review now |
| `vassal_ambitions.reload` | re-read `settings.txt` |
| `vassal_ambitions.movements` | active independence plots and cooldowns |
| `vassal_ambitions.set_ambition <clan> <content/fiefs/crown/independence>` | testing: set and freeze an ambition |
| `vassal_ambitions.set_discontent <clan> <0-100>` | testing: set and freeze discontent |
| `vassal_ambitions.unfreeze <clan>` | let scoring take over again |
| `vassal_ambitions.petition <clan>` | testing: file a petition now |
| `vassal_ambitions.rebel <clan>` | testing: that clan leads an independence plot and sends its ultimatum now |
| `vassal_ambitions.coup <clan>` | testing: that clan claims the throne now, with friendly clans as backers |
| `vassal_ambitions.civilwars` | active civil wars and their fief shares |
| `vassal_ambitions.stats` | events per in-game year |
| `vassal_ambitions.overview` | open the vassal overview |
| `vassal_ambitions.diplomacy` | Diplomacy link status, its factions, and a dump of its API |
| `vassal_ambitions.dip_start <clan>` | testing: start the rebellion of that clan's Diplomacy faction |

If the console is unavailable, Ctrl+Shift+V prints the top eight clans to the message log, and Ctrl+Shift+O opens the overview.

## Quick test

1. Load a campaign, run `list`, save, reload, run `list` again: ambitions match.
2. Be a ruler (or join a kingdom), pick a vassal that holds land and run `rebel <clan>`. You get the ultimatum prompt.
   Refuse, and check that a new kingdom exists, the clans keep their fiefs and a war is declared. Run `movements` for the cooldown.
3. Civil war: pick a vassal that holds land and run `coup <clan>`. As ruler you get a notice; as a vassal you choose a side.
   Run `civilwars` to follow it. It ends by itself; afterwards `Kingdom` lists should show no leftover "Host of ..." kingdom and no stray war.
   To end it quickly, lower `CivilWarMinDays` and `CivilWarDecisiveShare` in `settings.txt`, then `vassal_ambitions.reload`.
4. Conversation: talk to a vassal lord. Ask how they feel; with a discontented one, try the gift and (as a vassal) the promise.
5. Run `set_ambition <clan> fiefs`, `set_discontent <clan> 40`, then `petition <clan>` as a ruler with two or more fiefs to see the petition prompt.

## If the build complains

I could not compile against the game DLLs. The game-changing calls are all in `GameActions.cs`; fix API differences there first:

- `CreateKingdom`: the most likely to differ between builds. A manual alternative is in a comment inside it.
- `ChangeKingdomAction.ApplyByJoinToKingdom`, `ChangeOwnerOfSettlementAction.ApplyByGift`, `DeclareWarAction.ApplyByDefault`,
  `ChangeRelationAction.ApplyRelationChangeBetweenHeroes`.
- `Settlement.GatePosition` (distance), `Kingdom.FactionMidSettlement`.
- `DefaultTraits` namespace (usings in `AmbitionEvaluator.cs`).
- `InquiryData` constructor and `InformationManager.ShowInquiry` (prompts in `PetitionSystem.cs` and `IndependenceSystem.cs`).
- `CampaignEvents.OnClanDestroyedEvent` signature (`AmbitionBehavior.RegisterEvents`). Marriage ties are found by polling (`Clan.Heroes`, `Hero.Spouse`) because this build has no `HeroesMarried` event.
- The Diplomacy link (`DiplomacyBridge.cs`) is reflection only, so it cannot cause compile errors, but it may not connect at runtime: see `vassal_ambitions.diplomacy`.
- `ChangeKingdomAction.ApplyByJoinToKingdom` takes a different parameter list in this build, so `GameActions.JoinKingdom` calls it by reflection and fills the parameters by type.
- New in 0.2: `ChangeRulingClanAction.Apply`, `DestroyKingdomAction.Apply`, `ChangeKingdomAction.ApplyByLeaveKingdom`,
  `GiveGoldAction.ApplyBetweenCharacters` (all in `GameActions.cs`); conversation tokens `hero_main_options` and `lord_pretalk`,
  `Hero.OneToOneConversationHero` and `MBTextManager.SetTextVariable` (`DialogueSystem.cs`).

## If the game crashes

The mod catches its own errors, but a crash inside the game's own code cannot be caught. So it writes down what it is about to do.

1. **Is it this mod?** In `settings.txt` (in the module folder, `Modules\VassalAmbitions`) set `EnableMod = 0` and play the same save. The mod then loads but does nothing.
   If the crash still happens, it is not coming from this mod's actions. (Unticking the mod in the launcher is the stronger test.)
2. **What was the mod doing?** Open `actions.log` in the module folder right after a crash. The last line is the last world-changing action the mod
   started (gifting a fief, moving a clan between kingdoms, founding or destroying a kingdom, declaring war, changing a relation). Lines starting
   `weekly:` show which part of the weekly update was running. `error.log` holds errors the mod caught.
3. **The game's own report.** Bannerlord writes one per crash, usually in `C:\ProgramData\Mount and Blade II Bannerlord\crashes\` (newest folder).
   Send me `actions.log`, `error.log` and the files from that folder (or the report the crash window shows) and I can say what happened.
4. **Narrow it down by switching features off** in `settings.txt` (then `vassal_ambitions.reload`, or restart): `EnableDefection`, `EnablePetitions`, `EnableIndependence`,
   `EnableCivilWar`, `EnableDialogue`, `UseDiplomacyFactions`. Turn them all off, confirm the crashes stop, then turn them on one at a time.

Safety measures built in: every weekly step, conversation option, hotkey, console command and prompt button is wrapped so an error is logged instead of
thrown; a weekly step that fails three times in a session is switched off until restart; clans are never moved while their leader is a prisoner or marching in an
army; no prompt opens during a battle; and hotkeys only work on the campaign map.

## If you lose your kingdom

`actions.log` (module folder) records every change the mod makes to kingdoms, with the in-game day. Look for these lines around the time it happened:
`set ruling clan of <kingdom> to <clan>` and `the player was deposed as ruler of <kingdom>` (a civil war succeeded), `leave kingdom: <clan>`,
`destroy kingdom <name>`, `refused to move the player's clan ...` (the mod stopped itself), `civil war decided in ...`. If none of them appear, the change did not
come from this mod (the Diplomacy mod has its own civil wars and abdication factions, and vanilla also destroys kingdoms that lose all their fiefs).

What protects you: the mod never moves your clan between kingdoms unless you chose it (promising a lord your support, picking a side in a civil war, or choosing exile);
it never destroys a kingdom that still has clans in it; a player ruler is never lost for holding no fiefs; you get a message or a prompt when a civil war
starts and when it ends; a breakaway is called off if it would leave your kingdom with fewer than 3 clans or 4 fiefs; and `CivilWarsAgainstPlayerRuler = 0`
stops anyone claiming the throne of a kingdom you rule. `EnableCivilWar = 0` switches off civil wars altogether.

## Before you publish

Play at least one long campaign each as a vassal, as a ruler and as an independent clan, and read `vassal_ambitions.stats` after a few
in-game years. Then test with other diplomacy or civil-war mods loaded: if something breaks, switch features off one at a time in `settings.txt`
to find the one that conflicts, and note it in your release notes. I have not been able to run any of this.
