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

    /// <summary>
    /// Experiment: what happens to crystals granted BEFORE a save has reached the DLC (the game UI
    /// hides the crystal counter until then)? Both keys need a loaded save slot. Use a disposable
    /// slot, and don't connect to Archipelago - with no session the mod passes GainBlueprint
    /// straight through as vanilla.
    ///   F5  grant the Crystal Monolith blueprint (a crystal-generating building) via vanilla's own
    ///       SaveMgr.GainBlueprint.
    ///   F6  grant 100 crystals (ResourceType.kGem) via SaveMgr.AddResources, logging before/after.
    /// </summary>
    internal static void HandleHotkeys(UnityEngine.Event e)
    {
        if (e == null || e.type != UnityEngine.EventType.KeyDown)
            return;
        if (e.keyCode == UnityEngine.KeyCode.F4 || e.keyCode == UnityEngine.KeyCode.F3)
        {
            e.Use();
            ForceShowCrystalCounter(withLayoutRefresh: e.keyCode == UnityEngine.KeyCode.F3);
            if (e.keyCode == UnityEngine.KeyCode.F3)
            {
                LogResourceGeometry("F3");
                LogHierarchy();
            }
            return;
        }
        if (e.keyCode == UnityEngine.KeyCode.F1)
        {
            e.Use();
            ForceShowCrystalCounter(withLayoutRefresh: false);
            LengthenBackingMeasured();
            return;
        }
        if (e.keyCode == UnityEngine.KeyCode.F2)
        {
            e.Use();
            ForceShowCrystalCounter(withLayoutRefresh: false);
            WidenResourceBackingForCrystals();
            return;
        }
        if (e.keyCode != UnityEngine.KeyCode.F5 && e.keyCode != UnityEngine.KeyCode.F6)
            return;
        e.Use();

        if (SaveMgr.I == null || MetaSaveData.I == null)
        {
            ApGui.ShowToast("[DBG] Load a save slot first");
            return;
        }

        var state = $"slot={Safe(() => PlayerPrefsMgr.sSaveSlot.ToString())}|elevatorDLCLvl={Safe(() => MetaSaveData.I.ElevatorDLCLvl.ToString())}";
        if (e.keyCode == UnityEngine.KeyCode.F5)
        {
            var before = Safe(() => SaveMgr.I.HasBlueprint(BuildingType.kCrystalMonolith).ToString());
            var result = Safe(() => { SaveMgr.I.GainBlueprint(BuildingType.kCrystalMonolith); return "called"; });
            var after = Safe(() => SaveMgr.I.HasBlueprint(BuildingType.kCrystalMonolith).ToString());
            Log($"F5|{state}|GainBlueprint(kCrystalMonolith)={result}|hasBlueprint {before}->{after}");
            ApGui.ShowToast($"[DBG] Crystal Monolith blueprint: {before} -> {after}");
        }
        else
        {
            var before = Safe(() => SaveMgr.I.GetNumResources(ResourceType.kGem).ToString());
            var result = Safe(() => { SaveMgr.I.AddResources(ResourceType.kGem, 100, false, false); return "called"; });
            var after = Safe(() => SaveMgr.I.GetNumResources(ResourceType.kGem).ToString());
            Log($"F6|{state}|AddResources(kGem,100)={result}|crystals {before}->{after}");
            ApGui.ShowToast($"[DBG] Crystals: {before} -> {after}");
        }
    }

    /// <summary>
    /// F4/F3 experiment: the base HUD hides the crystal counter until a save reaches the DLC, even
    /// though crystals are stored and spendable before then (confirmed 2026-12-30). Logs every
    /// BaseUI.TxtResources counter's type and visibility, then switches the kGem one on. HUD only -
    /// touches no save data.
    ///
    /// First attempt called RefreshResourceRect AND RefreshDLCResourceRect after switching it on,
    /// and the counter ended up hidden again - RefreshDLCResourceRect presumably re-applies
    /// vanilla's "no DLC yet, hide crystals" rule. So now:
    ///   F4  switch it on and nothing else (does it show, even if the panel isn't resized?)
    ///   F3  switch it on, then ONLY RefreshResourceRect (does that resize without re-hiding?)
    /// </summary>
    private static void ForceShowCrystalCounter(bool withLayoutRefresh)
    {
        var key = withLayoutRefresh ? "F3" : "F4";
        var ui = BaseUI.I;
        if (ui == null)
        {
            ApGui.ShowToast("[DBG] No base HUD here - try in the base");
            return;
        }

        var texts = ui.TxtResources;
        for (var i = 0; i < texts.Length; i++)
        {
            var t = texts[i];
            Log($"{key}|counter idx={i}|type={Safe(() => t.TgtType.ToString())}" +
                $"|activeSelf={Safe(() => t.gameObject.activeSelf.ToString())}" +
                $"|activeInHierarchy={Safe(() => t.gameObject.activeInHierarchy.ToString())}");
        }

        var shown = false;
        for (var i = 0; i < texts.Length; i++)
        {
            var t = texts[i];
            if (t != null && t.TgtType == ResourceType.kGem)
            {
                Log($"{key}|switching on crystal counter idx={i}: {Safe(() => { t.gameObject.SetActive(true); return "ok"; })}");
                shown = true;
            }
        }

        var refresh = withLayoutRefresh
            ? $"|RefreshResourceRect={Safe(() => { ui.RefreshResourceRect(); return "ok"; })}"
            : "|no layout refresh";
        var activeAfter = Safe(() => System.Linq.Enumerable.Any(texts, t => t != null && t.TgtType == ResourceType.kGem && t.gameObject.activeSelf).ToString());
        Log($"{key}{refresh}|crystalCounterActiveAfter={activeAfter}");
        ApGui.ShowToast(!shown ? "[DBG] No crystal counter found (see log)"
            : $"[DBG] {key}: crystal counter on={activeAfter} - how does it look?");
    }

    private static string RtStr(UnityEngine.RectTransform rt) => rt == null ? "<null>" :
        $"pos={rt.anchoredPosition}|size={rt.sizeDelta}|pivot={rt.pivot}|anchorMin={rt.anchorMin}|anchorMax={rt.anchorMax}|rect={rt.rect}";

    /// <summary>Logs the resource panel's geometry, so the right backing size can be worked out.</summary>
    private static void LogResourceGeometry(string key)
    {
        var ui = BaseUI.I;
        if (ui == null) return;
        Log($"{key}|GEOM backing|{Safe(() => RtStr(ui.XfmResourceBacking))}");
        Log($"{key}|GEOM resources|{Safe(() => RtStr(ui.XfmResources))}");
        Safe(() =>
        {
            var rects = ui.ResourceTextRect;
            for (var i = 0; i < rects.Length; i++)
                Log($"{key}|GEOM ResourceTextRect[{i}]={rects[i]}");
            return "";
        });
        Safe(() =>
        {
            var texts = ui.TxtResources;
            for (var i = 0; i < texts.Length; i++)
            {
                var t = texts[i];
                Log($"{key}|GEOM counter idx={i}|type={t.TgtType}|active={t.gameObject.activeSelf}|" +
                    RtStr(t.GetComponent<UnityEngine.RectTransform>()));
            }
            return "";
        });
    }

    /// <summary>
    /// F2 experiment: with the crystal counter switched on, the counters spread out for five but
    /// the black backing keeps its four-counter size, leaving gold hanging off its left edge
    /// (screenshots, 2026-12-30). Widens the backing by one counter's spacing, keeping its right
    /// edge where it is so it grows leftward. Logs geometry before and after.
    /// </summary>
    private static void WidenResourceBackingForCrystals()
    {
        var ui = BaseUI.I;
        if (ui == null) return;
        LogResourceGeometry("F2-before");
        var result = Safe(() =>
        {
            var texts = ui.TxtResources;
            var gold = texts[0].GetComponent<UnityEngine.RectTransform>();
            var wheat = texts[1].GetComponent<UnityEngine.RectTransform>();
            var spacing = UnityEngine.Mathf.Abs(wheat.anchoredPosition.x - gold.anchoredPosition.x);
            var backing = ui.XfmResourceBacking;
            var size = backing.sizeDelta;
            var pos = backing.anchoredPosition;
            backing.sizeDelta = new UnityEngine.Vector2(size.x + spacing, size.y);
            // Growing the width moves both edges around the pivot; shift so only the left edge moves.
            backing.anchoredPosition = new UnityEngine.Vector2(pos.x - spacing * (1f - backing.pivot.x), pos.y);
            return $"widened by {spacing}";
        });
        Log($"F2|{result}");
        LogResourceGeometry("F2-after");
        ApGui.ShowToast($"[DBG] F2: backing {result} - how does it look?");
    }

    /// <summary>
    /// Logs the resource panel's UI hierarchy - every element under WrapperResources and under the
    /// backing's parent, with name, active state, sizeDelta and on-screen (world) bounds - to find
    /// the decorative frame pieces (corner ornament, dashed border) that F1 left behind.
    /// </summary>
    private static void LogHierarchy()
    {
        var ui = BaseUI.I;
        if (ui == null) return;
        Log($"HIER|backing parent={Safe(() => ui.XfmResourceBacking.parent.name)}|wrapper={Safe(() => ui.WrapperResources.name)}" +
            $"|resources parent={Safe(() => ui.XfmResources.parent.name)}");
        Safe(() => { Walk(ui.WrapperResources.transform, 0); return ""; });
        if (Safe(() => ui.XfmResourceBacking.parent.gameObject == ui.WrapperResources ? "same" : "different") != "same")
            Safe(() => { Walk(ui.XfmResourceBacking.parent, 0); return ""; });
    }

    private static void Walk(UnityEngine.Transform t, int depth)
    {
        if (t == null || depth > 5) return;
        var rt = t.TryCast<UnityEngine.RectTransform>();
        var bounds = rt == null ? "<no rect>" : Safe(() =>
        {
            var b = WorldBounds(rt);
            return $"world x {b.minX:F1}..{b.maxX:F1} y {b.minY:F1}..{b.maxY:F1}|size={rt.sizeDelta}|pos={rt.anchoredPosition}|rotZ={rt.localEulerAngles.z:F0}";
        });
        Log($"HIER|{new string('.', depth * 2)}{t.name}|active={t.gameObject.activeSelf}|{bounds}");
        for (var i = 0; i < t.childCount; i++)
            Walk(t.GetChild(i), depth + 1);
    }

    /// <summary>World-space corners of a RectTransform: (minX, maxX, minY, maxY).</summary>
    private static (float minX, float maxX, float minY, float maxY) WorldBounds(UnityEngine.RectTransform rt)
    {
        var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector3>(4);
        rt.GetWorldCorners(corners);
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        for (var i = 0; i < 4; i++)
        {
            minX = UnityEngine.Mathf.Min(minX, corners[i].x); maxX = UnityEngine.Mathf.Max(maxX, corners[i].x);
            minY = UnityEngine.Mathf.Min(minY, corners[i].y); maxY = UnityEngine.Mathf.Max(maxY, corners[i].y);
        }
        return (minX, maxX, minY, maxY);
    }

    /// <summary>
    /// F1 experiment, after F2 showed the backing is rotated 90 degrees: its local WIDTH (42) runs
    /// vertically on screen and its local HEIGHT (360) is its on-screen length. So lengthen along
    /// local height by one counter's on-screen spacing, converting with the backing's own measured
    /// world-length-per-unit, then shift it so its on-screen right edge doesn't move. Everything is
    /// measured from world corners, so rotation, scale and pivot don't need to be known.
    /// </summary>
    private static void LengthenBackingMeasured()
    {
        var ui = BaseUI.I;
        if (ui == null) return;
        var result = Safe(() =>
        {
            var texts = ui.TxtResources;
            var gold = texts[0].GetComponent<UnityEngine.RectTransform>();
            var wheat = texts[1].GetComponent<UnityEngine.RectTransform>();
            var worldSpacing = UnityEngine.Mathf.Abs(wheat.position.x - gold.position.x);

            var backing = ui.XfmResourceBacking;
            var before = WorldBounds(backing);
            var worldPerUnit = (before.maxX - before.minX) / backing.rect.height;
            var addUnits = worldSpacing / worldPerUnit;

            var size = backing.sizeDelta;
            backing.sizeDelta = new UnityEngine.Vector2(size.x, size.y + addUnits);

            // The decorative frame (corner ornament + dashed border) is a CHILD of the backing,
            // "BorderResources", with the same 42x360 size and no stretch anchors - so it keeps its
            // old length unless grown too (first F1 attempt: the black ran past the ornament).
            // Grow every child that matched the backing's original length by the same amount.
            var grown = new System.Collections.Generic.List<string>();
            for (var i = 0; i < backing.childCount; i++)
            {
                var child = backing.GetChild(i).TryCast<UnityEngine.RectTransform>();
                if (child == null || UnityEngine.Mathf.Abs(child.sizeDelta.y - size.y) > 0.01f)
                    continue;
                child.sizeDelta = new UnityEngine.Vector2(child.sizeDelta.x, child.sizeDelta.y + addUnits);
                grown.Add(child.name);
            }

            var after = WorldBounds(backing);
            backing.position += new UnityEngine.Vector3(before.maxX - after.maxX, 0f, 0f);
            var final = WorldBounds(backing);

            return $"worldSpacing={worldSpacing:F2}|worldPerUnit={worldPerUnit:F3}|addUnits={addUnits:F1}" +
                   $"|grewChildren={string.Join(",", grown)}" +
                   $"|world x {before.minX:F1}..{before.maxX:F1} -> {final.minX:F1}..{final.maxX:F1}" +
                   $"|world y {before.minY:F1}..{before.maxY:F1} -> {final.minY:F1}..{final.maxY:F1}";
        });
        Log($"F1|{result}");
        LogResourceGeometry("F1-after");
        ApGui.ShowToast("[DBG] F1: backing lengthened (measured) - how does it look?");
    }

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
