using HarmonyLib;
using Il2Cpp;
using Il2CppI2.Loc;
using MelonLoader;

namespace BallXPitArchipelago;

/// <summary>
/// Converts vanilla progression triggers into Archipelago location checks. Character unlock,
/// level access, and blueprints for Trophies/the generation-time pool chain/CharHousing
/// buildings are all suppressed (the vanilla grant is blocked, a check is sent instead, and
/// the real grant only ever happens via ItemReceiver applying the matching AP item) - land
/// expansion and elevator upgrades are the only systems left non-suppressed, since purchases/
/// upgrades stay unrestricted vanilla and just report a check afterward. See
/// GainBlueprintLocationPatch/SuppressibleBuildingTypes for exactly which buildings get
/// suppressed and why (some categories genuinely can't be, safely).
///
/// Location name convention (must match the ballxpit apworld's location table):
///   "Character: {display}"    - vanilla SaveMgr.UnlockChar call site (suppressed unless
///                                 the call came from ItemReceiver applying an AP item)
///   "Blueprint: {display}"    - vanilla SaveMgr.GainBlueprint call site, for buildings
///                                 whose location keeps its real name (currently just the
///                                 7 remaining Trophies)
///   "{Level} pooled blueprint #{n}" / "{Level} char-housing blueprint #{n}" - the same
///                                 GainBlueprint call site, but for buildings whose location
///                                 was renamed positionally (see Rules.py/Locations.py's
///                                 redesign) - BlueprintShuffle.LocationNameFor(bt) is the
///                                 single source of truth for which name a given building
///                                 actually needs; never hardcode "Blueprint: {display}"
///                                 for a blueprint check, always go through that helper.
///   "Complete Level: {display}" - LevelData[i].DidComplete flips false -> true
///   "Elevator Upgrade #{n}"   - vanilla BaseMgr.RunElevatorUpgrade call site (not
///                                 suppressed - the upgrade still happens normally)
///   "Land Expansion #{n}"     - vanilla BaseGridMgr.ConfirmExpansion call site (not
///                                 suppressed either, same reasoning as Elevator Upgrade -
///                                 see ConfirmExpansionLocationPatch for why it used to
///                                 block and no longer does)
///
/// See Phase 2 findings (project memory / plan doc) for why levels/chunks need polling
/// instead of a direct property-setter patch: LevelData.DidComplete and
/// BaseChunkInst.IsPurchased are raw IL2CPP field accessors with no backing method.
/// </summary>
internal static class LocationHooks
{
    /// <summary>Must match the apworld's Items.py ELEVATOR_UPGRADE_COUNT.</summary>
    internal const int ElevatorUpgradeCount = 7;

    /// <summary>
    /// Must match the apworld's Items.py LAND_EXPANSION_COUNT. Confirmed real: 25 total
    /// land tracts, 1 already owned at the start, leaving 24 purchasable.
    /// </summary>
    internal const int LandExpansionCount = 24;

    /// <summary>The 8 base-game biomes - LevelType ordinals 0..7.</summary>
    internal const int LevelCount = 8;

    /// <summary>The 8 biomes plus the Ballbylon Rise DLC's 4 levels (LevelType ordinals 8..11).</summary>
    internal const int LevelCountWithDlc = 12;

    /// <summary>Must match the apworld's Locations.py DLC_ELEVATOR_UPGRADE_COUNT.</summary>
    internal const int DlcElevatorUpgradeCount = 3;

    /// <summary>How many levels the goal needs beaten: all 12 for a DLC goal, otherwise the 8 biomes.</summary>
    internal static int RequiredLevelCount => EvosanityOptions.GoalIncludesDlc ? LevelCountWithDlc : LevelCount;

    /// <summary>Whether this level counts toward the goal - DLC levels only for a DLC goal.</summary>
    private static bool IsRequiredLevel(LevelType lt) => EvosanityOptions.GoalIncludesDlc || !DlcContent.IsDlc(lt);

    internal static MelonLogger.Instance Log;

    private static readonly Dictionary<LevelType, bool> LastLevelComplete = new();
    private static bool _establishedLevelBaseline;
    private static IntPtr _baselineSave;
    private static bool _goalReported;
    private static bool _reportedEvosanityGoalPending;

    internal static void SendCheck(string locationName)
    {
        var session = ApConnection.Session;
        if (session == null)
        {
            if (ItemReceiver.RecordUnsentCheck(locationName))
                Log?.Warning($"Not connected - kept location check '{locationName}' to send when you reconnect.");
            else
                Log?.Warning($"Would send location check '{locationName}' but not connected to Archipelago.");
            return;
        }

        var id = session.Locations.GetLocationIdFromName(ApConnection.GameName, locationName);
        if (id < 0)
        {
            Log?.Warning($"Unknown location '{locationName}' (not in this slot's data package).");
            return;
        }

        // A vanilla trigger can legitimately fire more than once for the same location (e.g.
        // replaying a level can re-offer an already-discovered blueprint) - re-sending an
        // already-checked location is a harmless no-op server-side, but logging it as if it
        // were new is misleading when diagnosing "nothing happened" reports.
        if (session.Locations.AllLocationsChecked.Contains(id))
        {
            Log?.Msg($"Location '{locationName}' already checked - vanilla re-trigger, no new check sent.");
            return;
        }

        // CompleteLocationChecks (the sync variant) blocks the calling thread - confirmed by
        // decompiling Archipelago.MultiClient.Net: it calls socket.SendPacket(...), which
        // internally does SendMultiplePacketsAsync(...).Wait(). Every call site here runs on
        // Unity's main thread (Harmony patches execute inline with vanilla's own call stack;
        // Mod.OnUpdate is the per-frame Update loop) - a network hiccup during that .Wait()
        // freezes the ENTIRE game, not just AP features. Confirmed live: a real, otherwise
        // unexplained full freeze at the exact moment a check should have been sent, no
        // exception, no further log output, required a forced quit. The async variant plus a
        // non-blocking continuation avoids this. The continuation runs on a thread-pool thread, so
        // it only QUEUES its log line for FlushBackgroundLog on the main thread: logging straight
        // from there raced the main thread's own logging, and MelonLoader's log then ran lines
        // together and dropped some (confirmed live 2026-12-31: a burst of checks at connect
        // swallowed the "[StartingResources] Granted" line entirely).
        // Recorded before sending, so a check that never arrives is re-sent on the next connect.
        ItemReceiver.RecordSentCheck(id);
        if (!ApConnection.IsLive)
        {
            Log?.Warning($"Connection lost - kept location check '{locationName}' to send when you reconnect.");
            return;
        }
        session.Locations.CompleteLocationChecksAsync(id).ContinueWith((System.Threading.Tasks.Task t) =>
        {
            if (t.IsFaulted)
            {
                var ex = t.Exception == null ? "unknown error" : t.Exception.GetBaseException().Message;
                BackgroundLog.Enqueue((true, $"Failed to send location check '{locationName}': {ex}"));
            }
            else
            {
                BackgroundLog.Enqueue((false, $"Sent location check: {locationName}"));
            }
        });
    }

    /// <summary>Log lines produced off the main thread, written by FlushBackgroundLog.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentQueue<(bool warning, string text)> BackgroundLog = new();

    /// <summary>Queues a log line from a background thread; FlushBackgroundLog writes it.</summary>
    internal static void LogFromBackground(bool warning, string text) => BackgroundLog.Enqueue((warning, text));

    /// <summary>Call from Mod.OnUpdate (the main thread): writes out lines queued by background threads.</summary>
    internal static void FlushBackgroundLog()
    {
        while (BackgroundLog.TryDequeue(out var line))
        {
            if (line.warning)
                Log?.Warning(line.text);
            else
                Log?.Msg(line.text);
        }
    }

    /// <summary>Call periodically from Mod.OnUpdate() once SaveMgr/MetaSaveData exist.</summary>
    internal static void PollForChanges()
    {
        if (Log == null || ApConnection.Session == null || !SaveState.IsSaveLoaded())
            return;

        // A different save than the one the baseline came from (the player went back to the title
        // and picked another slot): start a fresh baseline, or every level that save already had
        // complete would look newly completed and send a false check.
        if (MetaSaveData.I.Pointer != _baselineSave)
        {
            _baselineSave = MetaSaveData.I.Pointer;
            _establishedLevelBaseline = false;
            LastLevelComplete.Clear();
        }

        var lvlData = MetaSaveData.I.LvlData;
        if (lvlData == null)
            return;

        // First pass just establishes the baseline (the game's starting/loaded state isn't
        // a "new" completion) - only report transitions from the second pass onward. Keyed
        // by LevelType, not array position: MetaSaveData.LvlData's array ordering/contents
        // are not guaranteed stable (e.g. across a reconnect within the same process), and
        // indexing by position previously caused a burst of false "just completed" reports
        // for every level on reconnect once the array looked different than before.
        var firstPass = !_establishedLevelBaseline;
        _establishedLevelBaseline = true;

        foreach (var lvl in lvlData)
        {
            if (lvl == null)
                continue;

            // The Ballbylon Rise update added the DLC levels (kSewers, kAlleys, kCastle, kSpire) to
            // LvlData whether or not the player owns the DLC. In a seed without the DLC they have no
            // "Complete Level" location, so skip them (v0.3.2: tracking them anyway made
            // AllLevelsComplete() permanently false, so the goal never fired). In a DLC seed their
            // locations always exist - excluded with a base goal - so they're tracked, and
            // IsRequiredLevel decides whether they count toward the goal.
            if ((int)lvl.Type < 0 || (int)lvl.Type >= LevelCountWithDlc)
                continue;
            if (DlcContent.LeaveVanilla(lvl.Type))
                continue;

            var wasComplete = LastLevelComplete.TryGetValue(lvl.Type, out var prev) && prev;
            if (lvl.DidComplete && !wasComplete && !firstPass)
                SendCheck($"Complete Level: {GameNames.LevelDisplay(lvl.Type)}");

            LastLevelComplete[lvl.Type] = lvl.DidComplete;
        }

        // Evosanity ball discoveries (no-op unless the yaml turned it on) - see BallHooks.cs for
        // why this is a poll rather than a patch on the merge path.
        BallDiscoveryTracker.Poll();

        ReportGoalIfComplete();
    }

    /// <summary>
    /// Tells the Archipelago server the player has won once all 8 biomes are genuinely
    /// beaten in-game (not just access-granted) - the apworld's completion_condition only
    /// covers what the generator needs to guarantee a solvable seed, it can't detect real
    /// in-game completion itself. SetGoalAchieved cannot be un-sent, so _goalReported guards
    /// against calling it more than once per process (same lifetime as _establishedLevelBaseline).
    ///
    /// Under goal=evosanity the 8 biomes are necessary but not sufficient - every evolved ball has
    /// to be discovered too (see BallHooks.cs). The generator's completion_condition is identical
    /// for both goals, deliberately: holding all 7 Progressive Level Access copies already implies
    /// every biome is reachable and therefore every ball obtainable, so the goal option only
    /// changes what's checked HERE, not what the generator has to guarantee.
    /// </summary>
    private static void ReportGoalIfComplete()
    {
        if (_goalReported)
            return;

        if (!IsGoalMet(out var reason))
        {
            // Every biome beaten but the real goal not met yet (the evosanity case) is worth
            // saying out loud exactly once: it's the precise moment a player of the vanilla goal
            // would have won, so silence would look like the mod had failed to notice. Every
            // other "not met" reason is the ordinary mid-game state and says nothing.
            if (AllLevelsComplete() && !_reportedEvosanityGoalPending)
            {
                _reportedEvosanityGoalPending = true;
                Log?.Msg($"Goal not yet met: {reason}");
            }

            return;
        }

        _goalReported = true;

        // SetGoalAchieved() -> SetClientState() -> Socket.SendPacket(...) is ALSO a blocking
        // call under the hood (same class of bug as SendCheck above, confirmed the same way -
        // decompiling the client library) - it has no async variant to call instead, so the
        // fix here is to run it on a background thread rather than block Mod.OnUpdate's
        // per-frame main-thread tick. Fire-and-forget is fine: nothing needs its result, and
        // _goalReported already guards against ever calling it twice.
        var session = ApConnection.Session;
        System.Threading.Tasks.Task.Run(() => session.SetGoalAchieved());
        Log?.Msg($"Goal {EvosanityOptions.GoalName} met ({reason}) - reported goal achieved to Archipelago.");
    }

    /// <summary>
    /// The single source of truth for "has this slot actually won?", factored out of
    /// ReportGoalIfComplete so the decision can be evaluated without the irreversible side effect
    /// of reporting it. DebugGoalOverride's dry-run calls this exact method, so what it reports is
    /// the real rule rather than a parallel reimplementation that could drift.
    ///
    /// `reason` explains a false result, for logging.
    /// </summary>
    internal static bool IsGoalMet(out string reason)
    {
        var required = RequiredLevelCount;
        if (!AllLevelsComplete())
        {
            var done = 0;
            foreach (var pair in LastLevelComplete)
            {
                if (pair.Value && IsRequiredLevel(pair.Key))
                    done++;
            }

            reason = $"{done}/{required} levels complete";
            return false;
        }

        var balls = EvosanityOptions.RequiredEvolvedBallCount;
        if (EvosanityOptions.GoalIsEvosanity && !BallDiscoveryTracker.AllEvolvedBallsDiscovered())
        {
            var found = BallDiscoveryTracker.EvolvedBallsDiscovered();
            reason =
                $"all {required} levels complete, but goal={EvosanityOptions.GoalName} also needs every evolved " +
                $"ball: {found}/{balls} discovered so far. Keep going!";
            return false;
        }

        reason = EvosanityOptions.GoalIsEvosanity
            ? $"all {required} levels complete and all {balls} evolved balls discovered"
            : $"all {required} levels complete";
        return true;
    }

    /// <summary>
    /// Whether every level the goal requires has been genuinely beaten in-game (the 8 biomes, plus
    /// the 4 DLC levels for a DLC goal). The baseline pass has to have seen all of them at least once (LastLevelComplete is populated lazily from MetaSaveData), so a
    /// short dictionary means "don't know yet", not "not complete".
    /// </summary>
    private static bool AllLevelsComplete()
    {
#if DEBUG
        if (DebugGoalOverride.ForceAllLevelsComplete)
            return true;
#endif

        var seen = 0;
        foreach (var pair in LastLevelComplete)
        {
            if (!IsRequiredLevel(pair.Key))
                continue;
            if (!pair.Value)
                return false;
            seen++;
        }

        return seen >= RequiredLevelCount;
    }
}

[HarmonyPatch(typeof(SaveMgr), nameof(SaveMgr.UnlockChar))]
internal static class UnlockCharLocationPatch
{
    private static bool Prefix(CharType ct)
    {
        // The Influencer/False Messiah unlocks via vanilla's Twitch Extension integration,
        // not earnable progression - deliberately left untouched by the randomizer (no
        // item, no location - see Items.py/Locations.py), so never intercept its unlock.
        if (ct == CharType.kInfluencer)
            return true;

        // Not connected (mod installed but unconfigured, or mid-setup): behave as vanilla.
        if (ApConnection.Session == null || ItemReceiver.IsApplyingItem)
            return true;

        // A Ballbylon Rise character in a seed without the DLC: no location, no item - vanilla
        // unlocks it. Without this, a DLC owner never got DLC characters at all (see DlcContent).
        if (DlcContent.LeaveVanilla(ct))
            return true;

        LocationHooks.SendCheck($"Character: {GameNames.CharacterDisplay(ct)}");
        return false;
    }
}

/// <summary>
/// Whether suppressing this building's grant is safe. A level's "undiscovered blueprints"
/// pool is walked sequentially by SaveMgr.HasBlueprint(bt) - suppressing unconditionally
/// (the original design) left HasBlueprint permanently false, so vanilla kept re-offering
/// the *same* blueprint forever instead of progressing (confirmed live). Three categories
/// are safe to suppress despite that: the 7 remaining Trophy (kXIdol) buildings, since
/// level-completion trophies are one-time events with no pool to get stuck on;
/// BlueprintShuffle's ~62 pool-eligible buildings, now that Rules.py encodes the real
/// per-level dependency chain (position N needs position N-1's item) so the generator
/// never places something unreachable behind it; and BlueprintShuffle's CharHousing
/// buildings (e.g. Cozy Home), also a one-shot-per-character event with no pool to get
/// stuck in - confirmed live these were being granted for real (a bug, not the intended
/// design: getting the real Cozy Home from beating a level with a new character, in
/// addition to an unrelated randomized check reward). kMoonIdol (Void Trophy) is handled
/// separately in GainBlueprintLocationPatch, not here - see BlueprintShuffle.cs. Buildings
/// not in any of these three sets (not-yet-tracked ones) still stay non-suppressing - real
/// grant plus a check layered on top - since there's no evidence suppressing those is safe.
/// </summary>
internal static class SuppressibleBuildingTypes
{
    private static readonly System.Collections.Generic.HashSet<BuildingType> Trophies = new()
    {
        BuildingType.kGraveyardIdol, BuildingType.kBattlefieldIdol, BuildingType.kSavannaIdol,
        BuildingType.kHellIdol, BuildingType.kHeavenIdol, BuildingType.kShroomIdol,
        BuildingType.kDesertIdol,
        // Ballbylon Rise. Only reached in a DLC seed - GainBlueprintLocationPatch leaves DLC
        // buildings to vanilla otherwise.
        BuildingType.kSewersIdol, BuildingType.kAlleysIdol, BuildingType.kCastleIdol,
        BuildingType.kSpireIdol,
        // The Void Trophy is a normal trophy in a Ballbylon Rise seed, where the Outstretched Trophy
        // is the placeholder instead. In any other seed it's the placeholder and never gets here.
        BuildingType.kMoonIdol,
    };

    internal static bool Contains(BuildingType bt) =>
        Trophies.Contains(bt) ||
        BlueprintShuffle.PoolEligibleBuildings.Contains(bt) ||
        BlueprintShuffle.CharHousingBuildings.Contains(bt);
}

[HarmonyPatch(typeof(SaveMgr), nameof(SaveMgr.GainBlueprint))]
internal static class GainBlueprintLocationPatch
{
    private static bool Prefix(BuildingType bt)
    {
        // Void Trophy is deliberately excluded from the randomizer entirely and permanently
        // repurposed as BlueprintShuffle's placeholder sentinel for the per-level discovery
        // chain (see BlueprintShuffle.cs) - its ownership flag must never be set by
        // anything else, including its own original level-completion trigger, EVER, even
        // while not connected to an AP session. Unlike every other suppression in this mod
        // (which only applies while connected, since there's no session to send a check to
        // otherwise), this one has to be checked before the connection gate: a single real
        // grant here - e.g. completing Vast Void for the first time during an offline play
        // session with the mod merely installed - would permanently flip HasBlueprint(kMoonIdol)
        // to true, and since vanilla skips anything already-owned, every level's discovery
        // chain would desync at once, forever, the next time AP is actually used. No check
        // is sent for it either way; it isn't a real location any more.
        // The placeholder is the Void Trophy, or in a Ballbylon Rise seed the Outstretched Trophy -
        // see BlueprintShuffle.Placeholder/IsPlaceholder, which also covers the not-connected case.
        if (BlueprintShuffle.IsPlaceholder(bt))
        {
            if (ApConnection.Session != null)
                BlueprintShuffle.HandleVoidTrophyGrant();
            return false;
        }

        if (ApConnection.Session == null || ItemReceiver.IsApplyingItem)
            return true;

        // A Ballbylon Rise building in a seed without the DLC: vanilla grants it. GameNames lists
        // the DLC buildings, so without this they'd be intercepted below.
        if (DlcContent.LeaveVanilla(bt))
            return true;

        // BuildingType has enum values with no confirmed real building behind them (unused/
        // cut content - see GameNames.cs). Only intercept the ones we've verified are real
        // and part of the randomizer; anything else is ignored (vanilla already runs as-is).
        if (!GameNames.BuildingNames.ContainsKey(bt))
            return true;

        LocationHooks.SendCheck(BlueprintShuffle.LocationNameFor(bt));

        var suppress = SuppressibleBuildingTypes.Contains(bt);

        // This building came from something other than the Void Trophy chain (that's the
        // only path that reaches GainBlueprintLocationPatch with bt == kMoonIdol) - if it's
        // one of BlueprintShuffle's managed positions, tell it so the chain doesn't later
        // waste a pickup re-discovering something already resolved this way. See
        // BlueprintShuffle.HandleSideChannelGrant for why this exists generically rather
        // than chasing each individual side channel.
        if (suppress)
            BlueprintShuffle.HandleSideChannelGrant(bt);

        return !suppress;
    }
}

/// <summary>
/// Gates which biomes are selectable: vanilla decides via LevelSelectItem.Init (unlocked)
/// vs InitLocked (locked), so redirecting InitLocked -> Init when the player has received
/// the matching "Level Access" item is enough to override vanilla's ElevatorLvl-based
/// unlock decision - PROVIDED vanilla actually calls InitLocked in the first place. See
/// LevelSelectItemInitPatch below for the other half of this: vanilla picks which of the
/// two to call based on its own ElevatorLvl state, not ours, so this patch alone only ever
/// closes the gap in one direction.
/// </summary>
[HarmonyPatch(typeof(LevelSelectItem), nameof(LevelSelectItem.InitLocked))]
internal static class LevelSelectItemInitLockedPatch
{
    private static bool Prefix(LevelSelectItem __instance, LevelInfo inf, int ngPlus)
    {
        if (ApConnection.Session == null)
            return true;

        if (ngPlus != 0 || inf == null)
            return true; // NG+ levels are out of v1 scope - leave vanilla behavior alone.

        // A DLC level in a seed without the DLC isn't in the unlock order at all - leave it to
        // vanilla's own chant/DLC-elevator gating (see DlcContent).
        if (DlcContent.LeaveVanilla(inf.Type))
            return true;

        var unlocked = LevelUnlockOrder.IsReachable(inf.Type);
        LocationHooks.Log?.Msg(
            $"LevelSelectItem.InitLocked({inf.Type}): AP-unlocked={unlocked}, " +
            $"ProgressiveLevelAccessCount={ItemReceiver.ProgressiveLevelAccessCount}");

        if (!unlocked)
            return true;

        // Forcing vanilla's own Init to run here is a cross-call vanilla never makes on its
        // own (it only ever calls Init for a level IT already considers unlocked) - confirmed
        // live that the symmetric case (forcing InitLocked below) can throw a
        // NullReferenceException inside vanilla's own code for a level vanilla itself
        // considers unlocked, presumably because InitLocked assumes state that's only valid
        // while genuinely vanilla-locked. Guard defensively here too: an uncaught exception
        // here would propagate out of LevelSelectUI.Activate() entirely, aborting Init/
        // InitLocked for every OTHER level tile queued after this one in the same pass -
        // confirmed live as the actual cause of an unrelated level's blueprint-count display
        // going blank, collateral damage from a crash on a completely different level.
        try
        {
            __instance.Init(inf, ngPlus);
        }
        catch (Exception e)
        {
            LocationHooks.Log?.Warning($"[LevelSelectItemInitLockedPatch] vanilla Init threw for {inf.Type} - leaving this tile as-is rather than letting the exception break every other level's init: {e.Message}");
        }

        return false;
    }
}

/// <summary>
/// Symmetric counterpart to LevelSelectItemInitLockedPatch, closing a real bug (confirmed
/// live): vanilla decides which of Init/InitLocked to call based on its own ElevatorLvl
/// progress, not on AP-received "Level Access" items - so once real elevator-upgrade
/// progress (still 100% vanilla, un-suppressed - see RunElevatorUpgradeLocationPatch)
/// outpaces AP item delivery, vanilla starts calling Init directly for a level whose access
/// item hasn't actually been received yet, which LevelSelectItemInitLockedPatch never even
/// sees (it only patches the "locked" call). Reported live: a single early elevator upgrade
/// granted real, playable access to Snowy with no Level Access item received for it.
/// Redirecting Init -> InitLocked here whenever AP doesn't yet consider the level reachable
/// closes the loophole from the other side, regardless of which of the two vanilla decides
/// to call first.
/// </summary>
[HarmonyPatch(typeof(LevelSelectItem), nameof(LevelSelectItem.Init))]
internal static class LevelSelectItemInitPatch
{
    private static bool Prefix(LevelSelectItem __instance, LevelInfo inf, int ngPlus)
    {
        if (ApConnection.Session == null)
            return true;

        if (ngPlus != 0 || inf == null)
            return true;

        // A DLC level in a seed without the DLC: never in the unlock order, so IsReachable says
        // no and this used to force every DLC tile locked for DLC owners (see DlcContent).
        if (DlcContent.LeaveVanilla(inf.Type))
            return true;

        if (LevelUnlockOrder.IsReachable(inf.Type))
            return true;

        LocationHooks.Log?.Msg(
            $"LevelSelectItem.Init({inf.Type}): vanilla considers this unlocked but AP doesn't yet - redirecting to InitLocked.");

        // Confirmed live: vanilla's real InitLocked can throw a NullReferenceException here
        // for a level vanilla itself considers already unlocked (this is exactly that case -
        // we're forcing InitLocked specifically because vanilla thinks it's unlocked and we
        // disagree) - presumably InitLocked relies on "still locked" state that vanilla no
        // longer keeps once its own progress has crossed the threshold. An uncaught exception
        // here propagates out of LevelSelectUI.Activate() and aborts every OTHER level tile's
        // Init/InitLocked queued after this one in the same pass - confirmed live as the
        // actual cause of an unrelated level's blueprint-count display going blank. Swallow
        // it and leave this one tile uninitialized rather than corrupting every other level's
        // display over a single level's rendering glitch.
        try
        {
            __instance.InitLocked(inf, ngPlus);
        }
        catch (Exception e)
        {
            LocationHooks.Log?.Warning($"[LevelSelectItemInitPatch] vanilla InitLocked threw for {inf.Type} - leaving this tile as-is rather than letting the exception break every other level's init: {e.Message}");
        }

        return false;
    }
}

/// <summary>
/// Overrides vanilla's "Undiscovered Blueprints" count on the level-select screen with our
/// own ground truth (BlueprintShuffle's per-level pending-chain length) - see
/// BlueprintShuffle.GetRemainingCount for why vanilla's own counter can't be trusted once
/// items are flowing in from the wider multiworld instead of only from playing that level.
/// Harmony still runs this Postfix even when LevelSelectItemInitPatch's Prefix redirected
/// the call to InitLocked instead - the IsReachable recheck here skips it in that case, so
/// a locked tile never gets a stale "blueprints left" count applied to it.
/// </summary>
[HarmonyPatch(typeof(LevelSelectItem), nameof(LevelSelectItem.Init))]
internal static class LevelSelectItemBlueprintCountPatch
{
    private static void Postfix(LevelSelectItem __instance, LevelInfo inf, int ngPlus)
    {
        if (ApConnection.Session == null || inf == null || ngPlus != 0)
            return;

        if (DlcContent.LeaveVanilla(inf.Type))
            return;

        if (!LevelUnlockOrder.IsReachable(inf.Type))
            return;

        var remaining = BlueprintShuffle.GetRemainingCount(inf.Type);
        if (remaining == null)
            return;

        __instance.ParamsBlueprintsLeft?.SetParameterValue("num", remaining.Value.ToString());
    }
}

/// <summary>
/// Clicking the elevator to upgrade it stays completely normal vanilla gameplay (earn
/// gears as usual, spend them here as usual, ElevatorLvl still increments as usual so the
/// escalating gear costs for later upgrades still work) - it's a Postfix, not a suppressing
/// Prefix, specifically so none of that changes. The upgrade itself no longer directly
/// unlocks the next biome - that's now enforced by BOTH LevelSelectItemInitLockedPatch and
/// LevelSelectItemInitPatch together (see the latter for why one alone wasn't enough: a
/// real elevator upgrade like this one can make vanilla call Init directly, which the
/// InitLocked-only patch never sees). Instead this sends a location check, so what you get
/// back is "a random unlock" rather than always specifically the next biome.
/// </summary>
[HarmonyPatch(typeof(BaseMgr), nameof(BaseMgr.RunElevatorUpgrade))]
internal static class RunElevatorUpgradeLocationPatch
{
    private static void Postfix(bool isDLC)
    {
        if (ApConnection.Session == null)
            return;

        // The Ballbylon Rise DLC elevator runs through the same method, with its own level
        // counter. Before this was split out it fell through to the base ElevatorLvl below and
        // re-sent an already-sent base check. In a seed without the DLC there's no location.
        if (isDLC)
        {
            if (!DlcContent.InSeed)
                return;

            var d = MetaSaveData.I?.ElevatorDLCLvl ?? 0;
            if (d < 1 || d > LocationHooks.DlcElevatorUpgradeCount)
            {
                LocationHooks.Log?.Warning(
                    $"BaseMgr.RunElevatorUpgrade(isDLC) fired but ElevatorDLCLvl={d} is outside the expected 1..{LocationHooks.DlcElevatorUpgradeCount} range - no matching location, skipping.");
                return;
            }

            LocationHooks.SendCheck($"DLC Elevator Upgrade #{d}");
            return;
        }

        var n = MetaSaveData.I?.ElevatorLvl ?? 0;
        if (n < 1 || n > LocationHooks.ElevatorUpgradeCount)
        {
            LocationHooks.Log?.Warning(
                $"BaseMgr.RunElevatorUpgrade fired but ElevatorLvl={n} is outside the expected 1..{LocationHooks.ElevatorUpgradeCount} range - no matching location, skipping.");
            return;
        }

        LocationHooks.SendCheck($"Elevator Upgrade #{n}");
    }
}

/// <summary>
/// Land expansion purchases stay completely vanilla (resources spent, chunk unlocked, no
/// gating) - originally this blocked the purchase until enough of the land-expansion item
/// had been received, but that meant clicking a chunk you couldn't afford *yet* under
/// AP looked identical to clicking one you could afford in-game but hadn't been granted -
/// confusingly silent either way. Postfix instead, same non-blocking pattern as
/// RunElevatorUpgradeLocationPatch: the real purchase always happens, and afterward sends a
/// check for whichever "Land Expansion #n" that purchase corresponds to.
/// </summary>
[HarmonyPatch(typeof(BaseGridMgr), nameof(BaseGridMgr.ConfirmExpansion))]
internal static class ConfirmExpansionLocationPatch
{
    private static void Postfix()
    {
        if (ApConnection.Session == null)
            return;

        var purchased = MetaSaveData.I?.GetNumPurchasedChunks() ?? 0;
        if (purchased < 1 || purchased > LocationHooks.LandExpansionCount)
        {
            LocationHooks.Log?.Warning(
                $"BaseGridMgr.ConfirmExpansion fired but purchased={purchased} is outside the expected 1..{LocationHooks.LandExpansionCount} range - no matching location, skipping.");
            return;
        }

        LocationHooks.SendCheck($"Land Expansion #{purchased}");
    }
}
