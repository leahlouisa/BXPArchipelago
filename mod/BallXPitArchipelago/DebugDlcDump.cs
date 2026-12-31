#if DEBUG
using Il2Cpp;
using Il2CppI2.Loc;

namespace BallXPitArchipelago;

/// <summary>
/// Ground-truth dump for designing DLC ("Ballbylon Rise") support. Debug-only, never ships.
///
/// ZERO Harmony patches: pure reads plus calls to vanilla's own query methods. Intended to be run
/// twice - once with the DLC enabled in Steam and once disabled - and the two logs diffed, so the
/// design rests on what actually changes for a non-owner rather than on guesses.
///
/// Two one-shot passes, both tagged [DLCDUMP]:
///   1. Static data, as soon as InfoDB exists: ownership checks, every level with IsDLC and its
///      display name, the base and DLC level orders, elevator gear costs for both elevators, and
///      every building / character / harvest upgrade with its IsInGame / MinVersion / DLCVersion,
///      plus every ball that isn't IncludeInGame or sits past the base range.
///   2. Per-save data, once a save slot is loaded: both elevator levels, NG+ levels, latest
///      unlocked level on each side, and each DLC level's completion state.
/// </summary>
internal static class DebugDlcDump
{
    private const string Tag = "[DLCDUMP]";
    private static bool _staticDumped;
    private static bool _saveDumped;

    internal static void Tick()
    {
        if (!_staticDumped && InfoDB.I != null)
        {
            _staticDumped = true;
            DumpStatic();
        }

        if (!_saveDumped && MetaSaveData.I != null)
        {
            _saveDumped = true;
            DumpSave();
        }
    }

    private static void Log(string s) => LocationHooks.Log?.Msg($"{Tag} {s}");

    private static void DumpStatic()
    {
        var db = InfoDB.I;
        Log("=== begin static ===");

        Log($"OWNERSHIP|ownsDLC={Safe(() => Il2CppToybox.Port.PlatformDLCMgr.OwnsDLC(DLCId.kBallbylonRise).ToString())}" +
            $"|ownsDLCNoDebug={Safe(() => Il2CppToybox.Port.PlatformDLCMgr.OwnsDLCNoDebug(DLCId.kBallbylonRise).ToString())}" +
            $"|canAccessDLC={Safe(() => DLCUtl.CanAccessDLC(DLCId.kBallbylonRise).ToString())}" +
            $"|cheatShowPaidDLC={Safe(() => PlayerPrefsMgr.sCheatShowPaidDLC.ToString())}");

        Safe(() =>
        {
            var levels = db.Levels;
            for (var i = 0; i < levels.Length; i++)
            {
                var l = levels[i];
                if (l == null) { Log($"LEVEL|idx={i}|<null>"); continue; }
                Log($"LEVEL|idx={i}|type={Safe(() => l.Type.ToString())}|isDLC={Safe(() => l.Type.IsDLC().ToString())}" +
                    $"|name={Safe(() => l.Name)}|loc={Safe(() => Translate(l.Name))}|slug={Safe(() => l.Slug)}");
            }
            return "";
        });

        Log($"ORDER|base={Safe(() => string.Join(",", LevelMgr.kLevelOrder))}");
        Log($"ORDER|dlc={Safe(() => string.Join(",", LevelMgr.kLevelOrderDLC))}");

        for (var lvl = 0; lvl <= 12; lvl++)
        {
            var l = lvl;
            Log($"GEARS|elevatorLvl={l}|base={Safe(() => BuildingUtl.GetNumGearsRequiredToUgpradeElevator(l, false).ToString())}" +
                $"|dlc={Safe(() => BuildingUtl.GetNumGearsRequiredToUgpradeElevator(l, true).ToString())}");
        }

        Safe(() =>
        {
            foreach (var b in db.Buildings)
            {
                if (b == null) continue;
                Log($"BUILDING|type={Safe(() => b.Type.ToString())}|name={Safe(() => b.Name)}|loc={Safe(() => Translate(b.Name))}" +
                    $"|cat={Safe(() => b.Cat.ToString())}|isInGame={Safe(() => b.IsInGame.ToString())}" +
                    $"|minVersion={Safe(() => b.MinVersion.ToString())}|dlcVersion={Safe(() => b.DLCVersion.ToString())}" +
                    $"|buildCost={Safe(() => CostStr(b.BuildCost))}|upgradeCost={Safe(() => CostStr(b.BaseUpgradeCost))}");
            }
            return "";
        });

        Safe(() =>
        {
            foreach (var c in db.Chars)
            {
                if (c == null) continue;
                Log($"CHAR|type={Safe(() => c.Type.ToString())}|name={Safe(() => c.Name)}|loc={Safe(() => Translate(c.Name))}" +
                    $"|isInGame={Safe(() => c.IsInGame.ToString())}|minVersion={Safe(() => c.MinVersion.ToString())}" +
                    $"|dlcVersion={Safe(() => c.DLCVersion.ToString())}");
            }
            return "";
        });

        Safe(() =>
        {
            foreach (var h in db.HarvestUpgrades)
            {
                if (h == null) continue;
                Log($"HARVEST|type={Safe(() => h.Type.ToString())}|name={Safe(() => h.Name)}|loc={Safe(() => Translate(h.Name))}" +
                    $"|isInGame={Safe(() => h.IsInGame.ToString())}|dlcVersion={Safe(() => h.DLCVersion.ToString())}");
            }
            return "";
        });

        Safe(() =>
        {
            var heroes = db.Heroes;
            for (var i = 0; i < heroes.Length; i++)
            {
                var h = heroes[i];
                if (h == null) continue;
                var include = Safe(() => h.IncludeInGame().ToString());
                if (include == "True" && i < 90)
                    continue;
                Log($"BALL|idx={i}|type={Safe(() => h.Type.ToString())}|isInGame={Safe(() => h.IsInGame.ToString())}" +
                    $"|includeInGame={include}|minVersion={Safe(() => h.MinVersion.ToString())}" +
                    $"|reqLevel={Safe(() => h.GetRequiredLevel().ToString())}");
            }
            return "";
        });

        Log("=== end static ===");
    }

    private static void DumpSave()
    {
        var m = MetaSaveData.I;
        Log("=== begin save ===");
        Log($"SAVE|slot={Safe(() => PlayerPrefsMgr.sSaveSlot.ToString())}" +
            $"|elevatorLvl={Safe(() => m.ElevatorLvl.ToString())}|elevatorDLCLvl={Safe(() => m.ElevatorDLCLvl.ToString())}" +
            $"|dlcNGPlusLvl={Safe(() => m.DLCNGPlusLvl.ToString())}" +
            $"|latestUnlocked={Safe(() => m.GetLatestUnlockedLevel(false).ToString())}" +
            $"|latestUnlockedDLC={Safe(() => m.GetLatestUnlockedLevel(true).ToString())}" +
            $"|latestNGPlus={Safe(() => m.GetLatestNGPlusLevel(false).ToString())}" +
            $"|latestNGPlusDLC={Safe(() => m.GetLatestNGPlusLevel(true).ToString())}");

        // Every resource total by ResourceType - to confirm crystals are kGem, compare kGem's
        // number against the crystal count the game's own UI shows for this save.
        Log("RESOURCES|" + string.Join("|", System.Enum.GetValues(typeof(ResourceType)).Cast<ResourceType>()
            .Where(rt => rt != ResourceType.kNum)
            .Select(rt => $"{rt}={Safe(() => SaveMgr.I.GetNumResources(rt).ToString())}")));

        Safe(() =>
        {
            foreach (var ld in m.LvlData)
            {
                if (ld == null) continue;
                Log($"SAVELEVEL|type={Safe(() => ld.Type.ToString())}|isDLC={Safe(() => ld.Type.IsDLC().ToString())}" +
                    $"|didComplete={Safe(() => ld.DidComplete.ToString())}");
            }
            return "";
        });

        Log("=== end save ===");
    }

    /// <summary>A Cost as "kGold=100,kWood=20,...", nonzero slots only. Cost.Num is indexed by ResourceType.</summary>
    private static string CostStr(Cost c)
    {
        if (c == null) return "<null>";
        var num = c.Num;
        var parts = new System.Collections.Generic.List<string>();
        for (var i = 0; i < num.Length; i++)
            if (num[i] != 0)
                parts.Add($"{(ResourceType)i}={num[i]}");
        return parts.Count == 0 ? "free" : string.Join(",", parts);
    }

    private static string Translate(string key)
    {
        if (string.IsNullOrEmpty(key))
            return "<no key>";
        var t = LocalizationManager.GetTranslation(key);
        return string.IsNullOrEmpty(t) ? "<untranslated>" : t;
    }

    private static string Safe(System.Func<string> f)
    {
        try { return f() ?? "<null>"; }
        catch (System.Exception e) { return $"<{e.GetType().Name}: {e.Message}>"; }
    }
}
#endif
