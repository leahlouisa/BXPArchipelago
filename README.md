# Ball X Pit Archipelago

An [Archipelago](https://archipelago.gg) randomizer integration for [Ball X Pit](https://store.steampowered.com/app/2765070/BALL_X_PIT/), made of two parts:

- `mod/BallXPitArchipelago` - a [MelonLoader](https://melonloader.co) mod that connects the game to an Archipelago server, receives items, and sends location checks.
- `apworld/ballxpit` - the Python "world" package that plugs into Archipelago's multiworld generator so `Ball x Pit` can be included in a multiworld.

---

## Randomizer Info (read before installing)

### Use a fresh save

Start every new seed on a new save slot. On an existing save, checks you already earned in vanilla (characters unlocked, levels beaten, land bought) can never fire, and a save that already owns the trophy the mod uses behind the scenes (see the Void Trophy note below) gets no randomized blueprints at all. Each save slot should only ever be used with one seed.

### Goal

Complete all 8 biome levels. Optionally (`goal: evosanity`) also discover all 69 evolved balls — see "Evosanity" below. With the Ballbylon Rise DLC on, two more goals are available: all 12 levels, or all 12 levels plus all 89 evolved balls — see "Ballbylon Rise DLC" below.

### Checks (140 by default, up to 230 with evosanity - see the table below)

- Unlocking a character (21 - see "What doesn't get randomized" below for the 22nd)
- Unlocking a building blueprint (80), in three flavors:
  - **62 buildings** are drawn from every level's real vanilla blueprint-discovery pool, in vanilla's real order and count for that biome - unlike an earlier version of this mod, this composition is now fixed, not shuffled, specifically so a hint naming a check tells you something true about vanilla play. These locations are named positionally rather than by building name (e.g. "Boneyard pooled blueprint #4") since a real building name only helps if you already have vanilla's biome-by-biome layout memorized - what you actually *receive* for finding one is still fully randomized.
  - **7 per-level first-completion "Trophies"** work similarly - suppressed and replaced by a random check reward the first time you beat that biome. These keep their real names (e.g. "Boneyard Trophy") since there's exactly one per level, no ambiguity to resolve.
  - **11 buildings** are tied to unlocking a specific character via in-game housing, through a real vanilla mechanism this mod hasn't been able to fully pin down (the trigger and, for one of the 11, even the home biome remain unconfirmed) - named positionally where a likely home biome is known (e.g. "Boneyard char-housing blueprint #1", not live-verified - treat it as a rough hint, not a guarantee), or "Char-housing blueprint (unconfirmed level)" for the one that isn't. These never hold anything critical to completing the seed, specifically because their real timing is unknown.
  - One specific building, the **Void Trophy**, is deliberately excluded from all of the above and never appears as a reward - it's permanently repurposed as internal plumbing that keeps the blueprint-discovery chain correct. With the Ballbylon Rise DLC on, the **Outstretched Trophy** (from the DLC's last level) takes over that job instead, and the Void Trophy becomes an ordinary check and item.
- Completing a biome level for the first time (8)
- Upgrading the elevator - still costs gears and works exactly as in vanilla, only the reward is randomized (7)
- Purchasing a base land expansion chunk - still costs resources and works exactly as in vanilla, only the reward is randomized (24 - the game has 25 total land tracts, 1 of which you start with)
- **Discovering a ball**, if `evosanity` is enabled (69 or 90 - off by default). See "Evosanity" below.

### Evosanity (optional)

`evosanity` adds a check for every unique ball you discover, in the spirit of Stardew Valley's fishsanity/cooksanity. Off by default.

- `evosanity: evolutions` adds **69** checks, one per **evolved ball** - the ones you construct by merging two or more level-3 balls at the Fusion Reactor (Bomb, Frozen Flame, Holy Laser, Nosferatu, Satan...). Each is also an in-game encyclopedia entry.
- `evosanity: all_balls` adds those 69 plus **21** more for the **base balls** (Burn, Freeze, Iron...) - i.e. every ball entry in the encyclopedia, 90 checks total.

Checks fire the instant a ball is discovered, mid-run; you don't have to finish the run. Balls you've already discovered on the current save are checked as soon as you connect, so evosanity is best started on a fresh save.

Fused balls are **not** included - those are the thousands of arbitrary two-ball combinations, which the game doesn't track individually and which have no encyclopedia entries.

Only 7 of the 90 balls are gated by anything in vanilla (one per biome, for the first 7 biomes - Vast Void unlocks no balls at all), and those stay completely vanilla here: beating the biome unlocks its ball as normal, with no AP item involved. Each ball check is logically gated behind the biomes its recipe transitively needs, so 42 of the 69 evolutions are available in your very first run and the rest unlock steadily as biomes do.

Two caveats worth knowing before you pick it:

- **It's long.** Collecting every evolution takes many runs, since you can only carry a handful of balls at a time and each ingredient must reach level 3.
- **It's filler-heavy.** Evosanity adds up to 90 locations without adding any items of its own, so everything filling them is filler by construction. Half of that is the run-scoped Free Level Up / Fusion Reactor rewards rather than resources, which keeps it from being both monotonous and inflationary - but if you also raise `filler_*_amount`, expect to end up very rich.

### Ballbylon Rise DLC (optional)

`ballbylon_rise: true` adds the Ballbylon Rise DLC to your seed. **You must own the DLC and have it enabled in Steam**; if you connect to a DLC seed without it, the mod warns you on screen. Off by default.

- **Access.** The DLC's 4 levels come after the base game, in their fixed order: 4 more copies of Progressive Level Access open the Flooded Sewers, Shadowed Alleys, Castle Ramparts and Outstretched Spire, one by one, after the Vast Void. This replaces vanilla's "beat the Vast Void with 8 characters" requirement.
- **Checks and items.** It adds 35 of each: the 8 DLC characters, 20 blueprints (16 from the DLC levels' blueprint pools, 3 DLC trophies and the Void Trophy), completing each DLC level, and 3 DLC elevator upgrades. The DLC elevator works as in vanilla, 8 gears per upgrade.
- **You're never forced into the DLC.** You can keep a base goal (`all_biomes` or `evosanity`) with the DLC on. Then the DLC's checks never hold anything you or anyone else needs to finish, but you still receive its characters and buildings as items. To make the DLC part of winning, pick `all_levels_with_dlc` (beat all 12 levels) or `evosanity_with_dlc` (all 12 levels plus all 89 evolved balls).
- **DLC balls.** The DLC's 24 balls (20 evolved, 4 base) only get evosanity checks with one of the DLC goals. With a base goal you can still use them - some DLC characters start with one - but they're never checks.
- **Crystals**, the DLC's resource, appear as `Crystal` / `Crystal Cache` filler. Crystals you receive before reaching the DLC are kept and spendable; the game normally hides the crystal counter until then, so the mod shows it.

### Items (always matching the check count exactly)

- Characters (21) and Blueprints (80) - unlock that specific character/building directly, independent of however you'd normally earn it in vanilla. Unlocking a character doesn't require ever building their real housing building - receiving the item is enough.
- Progressive Level Access (7 copies of one item) - each copy received unlocks whichever biome is next in your own real difficulty order (not the same as the order levels are listed in-game), regardless of when or from where it arrives in the multiworld; this is what actually gates progress toward the goal
- Wood / Stone / Wheat / Gold - filler resource grants (land expansion purchases aren't gated by items in this randomizer, only by the vanilla resource cost - these checks just grant Wood/Stone/Wheat like any other filler)
- Wood Crate / Stone Crate / Wheat Crate / Gold Cache - the same resources in a different denomination (`filler_bundle_multiplier` times as much, default 1x - i.e. flavour unless you raise it). Only appear in seeds that need extra filler, i.e. with `evosanity` and/or `evosanity_jumpstart` on.
- **Free Level Up** and **Fusion Reactor** - run-scoped rewards that help only the run you're currently playing, rather than piling more into the permanent base economy. **Half of all filler is these**, in every configuration. If you receive one while you're not in a level, it's held and delivered as soon as you're properly into your next one (including waiting out any Gemsmith/Antique Shop bonus-pick screen).
  - *Free Level Up* grants a full level's worth of XP, so it's worth the same wherever you happen to be in the XP bar.
  - *Fusion Reactor* drops a real fuser pickup at your feet, exactly like a naturally-spawned one - you still have to collect it. Particularly welcome in an evosanity run, since one of a fuser's three options is the evolution option.

Note that balls themselves are **not** items - evosanity contributes checks only. Ball unlocks stay exactly as they are in vanilla.

### Counts by configuration

Items always match checks exactly. `evosanity_jumpstart` moves 12 blueprints out of the pool into your starting inventory and backfills them with filler, so it changes the mix without changing the totals.

| | `none` | `evolutions` | `all_balls` | `all_balls` + jumpstart |
|---|---:|---:|---:|---:|
| **Checks** | | | | |
| Characters | 21 | 21 | 21 | 21 |
| Building blueprints | 80 | 80 | 80 | 80 |
| Complete a biome | 8 | 8 | 8 | 8 |
| Elevator upgrades | 7 | 7 | 7 | 7 |
| Land expansions | 24 | 24 | 24 | 24 |
| Evolved balls | – | 69 | 69 | 69 |
| Base balls | – | – | 21 | 21 |
| **Total** | **140** | **209** | **230** | **230** |
| **Items** | | | | |
| Characters | 21 | 21 | 21 | 21 |
| Building blueprints | 80 | 80 | 80 | 68 *(+12 to start)* |
| Progressive Level Access | 7 | 7 | 7 | 7 |
| Filler | 32 | 101 | 122 | 134 |
| **Total** | **140** | **209** | **230** | **230** |

Roughly half of the filler in any column is run-scoped (Free Level Up / Fusion Reactor) and half is resources; an odd filler total splits one off-centre.

**With `ballbylon_rise: true`**, add 35 to both totals, whatever the goal: 8 characters, 20 blueprints, 4 levels and 3 DLC elevator upgrades as checks; 8 characters, 20 blueprints, 4 Progressive Level Access and 3 filler as items. With a DLC goal, evosanity also covers the DLC's balls: `evolutions` becomes 89 checks and `all_balls` 114.

### What doesn't get randomized

The Influencer (unlocked in vanilla only via Twitch Extension integration - linking a Twitch account, letting your audience vote on in-run events) is left completely untouched: no item, no location. Randomizing it would force every player to set up Twitch integration just to get a "real" unlock from this mod, which isn't something this randomizer wants to require. If you go through vanilla's own Twitch steps, you'll unlock them exactly as in an unmodded game.

### Options

- `death_link` - if enabled, dying in Ball x Pit kills every other DeathLink-enabled player's character, and dying in their game ends your current run.
- `goal` - `all_biomes` (default) or `evosanity`. `evosanity` requires discovering all 69 evolved balls **and** beating all 8 biomes; it's a superset of `all_biomes`, not an alternative, deliberately, since no ball comes from the 8th biome and "evolve everything" alone would leave it skippable. Setting this doesn't enable the checks - set `evosanity` too. With `ballbylon_rise: true` there are also `all_levels_with_dlc` (all 12 levels) and `evosanity_with_dlc` (all 12 levels and all 89 evolved balls).
- `ballbylon_rise` - include the Ballbylon Rise DLC. See "Ballbylon Rise DLC" above. Default off.
- `evosanity` - `none` (default), `evolutions` (69 checks) or `all_balls` (90 checks). See "Evosanity" above.
- `evosanity_jumpstart` - start with the 12 buildings that make evolving easier (Jeweler, Necromancer, Matchmaker, Candle Maker, Gambler's Den, Casino, Wishing Well, Evolution Chamber, Exorcist, Gemsmith, Bag Maker, Adventurer's Guild) plus resources to place them. None of them changes which evolutions are *possible*, only how fast you get there, so this never affects whether a seed can be completed. Deliberately grants no biome access - that stays the randomizer's main progression. Their blueprint items leave the pool and are replaced with filler, so their locations still hold something worth finding. Default off.
- `jumpstart_gold_amount` / `jumpstart_wood_amount` / `jumpstart_stone_amount` / `jumpstart_wheat_amount` - how much `evosanity_jumpstart` grants. Defaults 5000/1000/1000/1000; you'll need less if you also discount buildings via `building_cost_percent`.
- `filler_wood_amount` / `filler_stone_amount` / `filler_wheat_amount` / `filler_gold_amount` - how much of that resource a single filler grant is worth. Vanilla-matching defaults: 50/50/50/200.
- `filler_crystal_amount` - how many crystals a single Crystal filler grants. Default 50. Only matters with `ballbylon_rise` on.
- `starting_gold` / `starting_wood` / `starting_stone` / `starting_wheat` / `starting_crystals` - resources granted once, as soon as you're first in your base or a run. Default 0. These work with any goal, and are added on top of the `jumpstart_*` amounts if you use both. `starting_crystals` needs `ballbylon_rise`.
- `filler_bundle_multiplier` - how much more a Crate/Cache grants than its plain counterpart. Default 1 (bundles are flavour unless you raise it). Raise `filler_*_amount` OR this, not both - at 3x with raised amounts a single Gold Cache can hand you thousands of gold and flatten the building economy.
- `building_cost_percent` - scales every building's blueprint and upgrade cost (Wood/Stone/Wheat/Gold) to this percent of its real vanilla cost, e.g. 25 turns an 800 Gold/200 Wheat building into 200 Gold/50 Wheat. Default 100 (unchanged). Doesn't affect elevator upgrade gear costs, which always stay vanilla.
- `land_expansion_cost_percent` - same idea, independently, for land expansion chunks' Gold cost. Default 100 (unchanged).

---

## How to install

Important: this expects your own legitimate copy of Ball X Pit on Steam.

### Windows

- Make sure you have [.NET 6.0](https://dotnet.microsoft.com/en-us/download/dotnet/6.0) installed.
- Download and install [MelonLoader](https://melonloader.co) into your Ball X Pit install. This mod is built and tested against **v0.7.5**; use at least v0.3.3 of this mod with it (older versions of the mod can silently lose received items on MelonLoader 0.7.4+).
- Launch the game once, then close it - this lets MelonLoader finish generating its interop files.
- Download `BallXPitArchipelago.zip` from the [latest release](https://github.com/leahlouisa/BXPArchipelago/releases/latest) and extract it:
    - `BallXPitArchipelago.dll` goes in your game's `Mods` folder.
    - `Archipelago.MultiClient.Net.dll` and `Newtonsoft.Json.dll` go in your game's `UserLibs` folder.
    - `THIRD-PARTY-NOTICES.txt` holds the licenses for those two libraries (both MIT). It doesn't need to go anywhere in particular.
- Launch the game again - a connect box will appear on screen. Enter your Archipelago server's host/port, your slot name, and password (if any), then connect.
- If the connection drops (a network outage, or the server's PC going to sleep), the box changes to **Connection lost!** within about 20 seconds and a Reconnect button appears. Keep playing if you like: checks you make meanwhile are saved and sent as soon as you reconnect. Each Reconnect attempt can freeze the game for a few seconds while it waits, so try again once your network is back.
- To uninstall, delete `BallXPitArchipelago.dll` from `Mods` (and the two dependency DLLs from `UserLibs`, if nothing else in your mod setup needs them).
- **Updating to a new version**: only replace the DLLs above - don't delete or wipe the whole `Mods`/`UserLibs` folders. Your connection settings and per-seed progress (which blueprint chain positions you've already found) live in `UserData/BallXPitArchipelago.*` instead, specifically so a routine DLL update can't accidentally wipe them.

### SteamOS / Steam Deck (via Proton)

MelonLoader officially supports Wine/Steam Proton, and this mod has no Windows-specific code of its own - it's ordinary .NET/Harmony code, so it runs the same way under Proton as it does natively. A few extra one-time setup steps are needed first though:

1. **Pick Proton 10.0-4.** As of December 2026, Steam's default (Proton 11.0-3) shows only a black screen for Ball X Pit, even without any mods installed. In Steam, right-click Ball X Pit -> Properties -> Compatibility, for "Select compatibility tool" choose Proton 10.0-4.
2. Switch to Desktop Mode and open a terminal.
3. Install Protontricks via Flatpak (SteamOS's root filesystem is read-only, so this can't go through a normal package manager like `pacman`/AUR):
   ```
   flatpak install flathub com.github.Matoking.protontricks
   ```
   Every `protontricks` command below needs the `flatpak run com.github.Matoking.protontricks` prefix in place of bare `protontricks`.
4. Find Ball X Pit's AppID: `flatpak run com.github.Matoking.protontricks -s "BALL x PIT"`.
5. Install the .NET 6.0 Desktop Runtime into the game's Proton prefix: `flatpak run com.github.Matoking.protontricks [appid] dotnetdesktop6`.
6. In Steam, right-click Ball X Pit -> Properties -> General -> Launch Options, and set:
   ```
   WINEDLLOVERRIDES="winhttp=n,b" %command%
   ```
7. Install MelonLoader manually rather than via its Windows installer: download the MelonLoader release zip, then right-click Ball X Pit -> Manage -> Browse local files to open the install folder directly, and extract the zip's contents (the `MelonLoader/` folder and `winhttp.dll`) straight into it.

   **Upgrading from MelonLoader 0.7.3 or older?** Since v0.7.4, MelonLoader's proxy file is `winhttp.dll` instead of `version.dll`, so change `version=n,b` to `winhttp=n,b` in your launch options and delete the old `version.dll` from the game folder.
8. Launch the game once to let MelonLoader finish its setup, then follow the same steps as the Windows instructions above (download `BallXPitArchipelago.zip`, place the DLLs in `Mods`/`UserLibs`).

If MelonLoader doesn't seem to load (no `MelonLoader/Latest.log` appears in the game folder), double-check the launch option is exact and that step 5 actually completed - those are the two most common points of failure.

If you're generating/hosting the multiworld rather than just playing in one, you'll also need `ballxpit.apworld` from the same release - drop it in Archipelago's `custom_worlds` folder before generating.

---

## For developers: building from source

Prerequisites:
- Your own legitimate copy of Ball X Pit, with [MelonLoader](https://melonloader.co) installed and the game launched at least once (so `MelonLoader\Il2CppAssemblies\` exists - the mod links against these to call into the game).
- [.NET 6 SDK](https://dotnet.microsoft.com/download/dotnet/6.0).

Steps:
1. In `mod/BallXPitArchipelago/`, copy `GameDir.props.example` to `GameDir.props` and edit the path inside to point at your own local Ball X Pit install. This file is gitignored - it's yours alone, never commit it.
2. `dotnet build mod/BallXPitArchipelago/BallXPitArchipelago.csproj` (or pass `-p:GameDir="C:\path\to\BALLxPIT"` instead of using the props file, if you prefer).
3. Copy `bin/Debug/net6.0/BallXPitArchipelago.dll` into your game's `Mods` folder, and `Archipelago.MultiClient.Net.dll` + `Newtonsoft.Json.dll` from the same output folder into `UserLibs`.

We don't (and can't) redistribute anything from the game itself - no assemblies, no assets. Everything under `mod/` is original code that references your own local copy of the game's interop assemblies only at build time; the resulting DLL is portable across any install of the same game version. There's also no CI build for this project: building requires the interop assemblies generated from your own legally-owned copy of the game, which can't be fetched by a public build server.

To package the apworld yourself instead of using a release build: zip the contents of `apworld/ballxpit/` into a folder named `ballxpit` inside `ballxpit.apworld` (a `.apworld` file is just a zip archive).

## Project status

MVP complete: Characters, Blueprints, Levels, Elevator Upgrades, and Land Expansion are all randomized (against vanilla's real per-biome blueprint composition, not a shuffled one), the Ballbylon Rise DLC is supported (optional), DeathLink is supported, received items pop an on-screen notification, and goal completion is reported to the server automatically. See `shared/game_data.json` for the generated list of characters/buildings/levels the integration is built around.
