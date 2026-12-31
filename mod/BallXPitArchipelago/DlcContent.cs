using HarmonyLib;
using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace BallXPitArchipelago;

/// <summary>
/// Whether a character, building or level belongs to the Ballbylon Rise DLC, and whether the
/// connected seed includes the DLC (the apworld's ballbylon_rise option).
///
/// The rule every patch applies through <see cref="LeaveVanilla(CharType)"/> and its overloads:
/// DLC content in a seed WITHOUT the DLC stays completely vanilla. Before this existed, a DLC
/// owner connected to any seed had their DLC broken - building a DLC character's house sent a
/// check for a location the seed doesn't have and blocked the unlock, and every DLC level tile was
/// forced locked, because those levels aren't in the seed's unlock order.
///
/// What counts as DLC comes from the game's own data, never a hardcoded list: CharInfo and
/// BuildingInfo carry DLCVersion (1 for every DLC entry, 0 otherwise - identical on owner and
/// non-owner games, confirmed by DebugDlcDump), and LevelType has vanilla's own IsDLC().
/// </summary>
internal static class DlcContent
{
    /// <summary>The seed's ballbylon_rise option. False when unknown - an older apworld has no key.</summary>
    internal static bool InSeed { get; private set; }

    private static bool _ownershipChecked;

    private static HashSet<CharType> _dlcChars;
    private static HashSet<BuildingType> _dlcBuildings;

    internal static void ApplyFromSlotData(Dictionary<string, object> slotData)
    {
        // Convert.ToBoolean, like IsDeathLinkEnabled: slot data values may arrive as bool or as a
        // Newtonsoft JValue depending on the client library's deserialization.
        InSeed = false;
        if (slotData != null && slotData.TryGetValue("ballbylon_rise", out var raw))
        {
            try { InSeed = Convert.ToBoolean(raw); }
            catch (Exception e) { LocationHooks.Log?.Warning($"[DlcContent] unreadable ballbylon_rise '{raw}': {e.Message}"); }
        }
        LocationHooks.Log?.Msg($"[DlcContent] ballbylon_rise={InSeed}");
        _ownershipChecked = false;
    }

    /// <summary>
    /// Whether this copy of the game owns (and has enabled) Ballbylon Rise - vanilla's own
    /// PlatformDLCMgr answer, the one thing that differs between owner and non-owner games
    /// (DebugDlcDump). False if it can't be read.
    /// </summary>
    internal static bool OwnsDlc()
    {
        try
        {
            return Il2CppToybox.Port.PlatformDLCMgr.OwnsDLC(DLCId.kBallbylonRise);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Call from Mod.OnUpdate while connected. Once per connection: a seed generated with
    /// ballbylon_rise on, played on a game without the DLC, can't be completed - the DLC's items
    /// and checks are part of it - so say so loudly rather than letting it fail quietly later.
    /// </summary>
    internal static void CheckOwnershipOnce()
    {
        if (_ownershipChecked || !InSeed)
            return;
        _ownershipChecked = true;

        if (OwnsDlc())
        {
            LocationHooks.Log?.Msg("[DlcContent] This seed includes Ballbylon Rise, and the game owns it.");
            return;
        }

        LocationHooks.Log?.Error(
            "[DlcContent] This seed was generated with ballbylon_rise: true, but this game doesn't have the " +
            "Ballbylon Rise DLC (not owned, or disabled in Steam). Its DLC checks can't be reached - enable " +
            "the DLC, or regenerate with ballbylon_rise: false.");
        ApGui.ShowToast("WARNING: this seed needs the Ballbylon Rise DLC, which this game doesn't have enabled!");
    }

    internal static bool IsDlc(CharType ct)
    {
        EnsureCached();
        return _dlcChars != null && _dlcChars.Contains(ct);
    }

    internal static bool IsDlc(BuildingType bt)
    {
        EnsureCached();
        return _dlcBuildings != null && _dlcBuildings.Contains(bt);
    }

    internal static bool IsDlc(LevelType lt)
    {
        try
        {
            return lt.IsDLC();
        }
        catch (Exception e)
        {
            LocationHooks.Log?.Warning($"[DlcContent] LevelType.IsDLC({lt}) threw: {e.Message}");
            return false;
        }
    }

    /// <summary>True when this is DLC content and the seed doesn't include the DLC: leave it to vanilla.</summary>
    internal static bool LeaveVanilla(CharType ct) => !InSeed && IsDlc(ct);

    /// <inheritdoc cref="LeaveVanilla(CharType)"/>
    internal static bool LeaveVanilla(BuildingType bt) => !InSeed && IsDlc(bt);

    /// <inheritdoc cref="LeaveVanilla(CharType)"/>
    internal static bool LeaveVanilla(LevelType lt) => !InSeed && IsDlc(lt);

    /// <summary>
    /// Builds both sets from InfoDB the first time it's available. Every caller is a patch on a
    /// game method that only runs once the game's data is loaded, so InfoDB being null here would
    /// be unexpected; if it is, nothing counts as DLC yet and the next call tries again.
    /// </summary>
    private static void EnsureCached()
    {
        if (_dlcChars != null || InfoDB.I == null)
            return;

        var chars = new HashSet<CharType>();
        foreach (var c in InfoDB.I.Chars)
        {
            if (c != null && c.DLCVersion > 0)
                chars.Add(c.Type);
        }

        var buildings = new HashSet<BuildingType>();
        foreach (var b in InfoDB.I.Buildings)
        {
            if (b != null && b.DLCVersion > 0)
                buildings.Add(b.Type);
        }

        _dlcChars = chars;
        _dlcBuildings = buildings;
        LocationHooks.Log?.Msg($"[DlcContent] {chars.Count} DLC characters, {buildings.Count} DLC buildings in this game's data.");
    }
}

/// <summary>
/// Opens the Ballbylon Rise DLC on the 8th "Progressive Level Access" copy instead of vanilla's
/// "beat the Vast Void with 8 different characters" chant - Leah's design: Sewers is the 9th level
/// in the unlock order (Rules.py's DLC_LEVEL_UNLOCK_ORDER), never reachable on its own. Within the
/// DLC, each level's tile is then gated per level by LevelSelectItemInit(Locked)Patch, exactly like
/// the base biomes.
///
/// DLCUtl.CanAccessDLC is vanilla's own "may this save use the DLC" answer: false for a non-owner,
/// and for an owner it reads the loaded save (it throws with no save loaded, confirmed by
/// DebugDlcDump). Overriding it in both directions keeps AP authoritative: a save that already did
/// the chant still can't reach the DLC early, and one that never did gets in on time.
///
/// A Prefix that skips the original rather than a Postfix, because the original throws when
/// MetaSaveData isn't loaded, and a Postfix would never see that call.
/// </summary>
[HarmonyPatch(typeof(DLCUtl), nameof(DLCUtl.CanAccessDLC))]
internal static class CanAccessDlcPatch
{
    private static bool? _lastAnswer;

    private static bool Prefix(ref bool __result)
    {
        if (ApConnection.Session == null || !DlcContent.InSeed || MetaSaveData.I == null || !DlcContent.OwnsDlc())
            return true;

        var open = LevelUnlockOrder.IsReachable(LevelType.kSewers);
        if (_lastAnswer != open)
        {
            _lastAnswer = open;
            LocationHooks.Log?.Msg(
                $"[DlcContent] CanAccessDLC -> {open} (Progressive Level Access: {ItemReceiver.ProgressiveLevelAccessCount}; " +
                "the DLC opens at the copy that unlocks Flooded Sewers).");
        }

        __result = open;
        return false;
    }
}

/// <summary>
/// Shows the base HUD's crystal counter in a DLC seed before the save has reached the DLC. Vanilla
/// hides it until then, but crystals are stored and spendable all along (confirmed 2026-12-30), and
/// a DLC seed hands them out early as filler and starting resources - so without this a player
/// receives crystals they can't see.
///
/// The recipe was worked out live with DebugDlcDump's F1-F4 experiments (see project notes):
///   1. Switch on the BaseUI.TxtResources entry whose TgtType is kGem. Don't call
///      RefreshDLCResourceRect afterwards - that re-applies vanilla's hide rule.
///   2. The black backing (XfmResourceBacking) is rotated 270 degrees, so its on-screen length is
///      its local sizeDelta.y. Lengthen that by one counter's spacing, measured in world units and
///      converted with the backing's own world-length-per-unit, then shift it so its on-screen
///      right edge stays put.
///   3. Grow its same-sized children (the "BorderResources" frame) by the same amount, or the black
///      runs past the ornament.
///
/// BaseUI is rebuilt with each base scene, so this re-checks every tick. It never touches a
/// counter vanilla is already showing, and remembers the backing length it set, so it only
/// lengthens again if vanilla has reset it. HUD only - no save data.
/// </summary>
internal static class CrystalCounter
{
    private static IntPtr _uiSeen;
    private static float _lengthenedTo = float.NaN;
    private static bool _loggedFailure;

    /// <summary>Whether the mod switched this BaseUI's counter on (so the backing is ours to lengthen).</summary>
    private static bool _shownByUs;

    /// <summary>The counter spacing measured on the previous tick - see TryLengthen.</summary>
    private static float _lastSpacing = float.NaN;

    internal static void Tick()
    {
        if (ApConnection.Session == null || !DlcContent.InSeed || !DlcContent.OwnsDlc())
            return;

        var ui = BaseUI.I;
        if (ui == null)
            return;

        try
        {
            if (ui.Pointer != _uiSeen)
            {
                _uiSeen = ui.Pointer;
                _lengthenedTo = float.NaN;
                _shownByUs = false;
                _lastSpacing = float.NaN;
            }

            var texts = ui.TxtResources;
            if (texts == null)
                return;

            ResourceText gem = null;
            foreach (var t in texts)
            {
                if (t != null && t.TgtType == ResourceType.kGem)
                    gem = t;
            }

            if (gem == null)
                return;

            if (!gem.gameObject.activeSelf)
            {
                gem.gameObject.SetActive(true);
                _shownByUs = true;

                // A hidden counter doesn't follow resource changes: confirmed live 2026-12-31, starting
                // crystals granted while it was hidden left it showing the old 54 until the next change
                // (then it jumped by +600 at once). Run vanilla's own change handler now, the same path a
                // real change takes, so it catches up (with vanilla's "+N" pop if anything arrived).
                gem.OnResourceChanged();
                LocationHooks.Log?.Msg("[CrystalCounter] Showing the crystal counter (hidden by vanilla until the save reaches the DLC).");
            }

            // Lengthening is separate from switching the counter on, and retried every tick until it
            // succeeds: right after a save loads the HUD hasn't settled yet (confirmed live 2026-12-31 -
            // switched on 0.7 s after load, the backing was measured too early, never lengthened, and
            // nothing retried because the counter was already on).
            var backing = ui.XfmResourceBacking;
            if (_shownByUs && backing != null && texts.Length >= 2 && !UnityEngine.Mathf.Approximately(backing.sizeDelta.y, _lengthenedTo))
                TryLengthen(backing, texts[0].GetComponent<UnityEngine.RectTransform>(), texts[1].GetComponent<UnityEngine.RectTransform>());
        }
        catch (Exception e)
        {
            if (!_loggedFailure)
            {
                _loggedFailure = true;
                LocationHooks.Log?.Warning($"[CrystalCounter] Couldn't show the crystal counter: {e.Message}");
            }
        }
    }

    /// <summary>
    /// Lengthens the backing once the layout is stable: the counter spacing has to measure the same
    /// on two consecutive ticks (about 0.5 s apart), so a HUD still re-spacing itself for the fifth
    /// counter or animating in is never measured mid-change.
    /// </summary>
    private static void TryLengthen(UnityEngine.RectTransform backing, UnityEngine.RectTransform first, UnityEngine.RectTransform second)
    {
        var worldSpacing = UnityEngine.Mathf.Abs(second.position.x - first.position.x);
        var before = WorldBounds(backing);
        var worldPerUnit = (before.maxX - before.minX) / backing.rect.height;
        var stable = worldSpacing > 0f && UnityEngine.Mathf.Abs(worldSpacing - _lastSpacing) < 0.01f;
        _lastSpacing = worldSpacing;
        if (!stable || worldPerUnit <= 0f)
            return;

        var addUnits = worldSpacing / worldPerUnit;
        var size = backing.sizeDelta;
        backing.sizeDelta = new UnityEngine.Vector2(size.x, size.y + addUnits);

        for (var i = 0; i < backing.childCount; i++)
        {
            var child = backing.GetChild(i).TryCast<UnityEngine.RectTransform>();
            if (child == null || UnityEngine.Mathf.Abs(child.sizeDelta.y - size.y) > 0.01f)
                continue;
            child.sizeDelta = new UnityEngine.Vector2(child.sizeDelta.x, child.sizeDelta.y + addUnits);
        }

        var after = WorldBounds(backing);
        backing.position += new UnityEngine.Vector3(before.maxX - after.maxX, 0f, 0f);
        _lengthenedTo = backing.sizeDelta.y;
        LocationHooks.Log?.Msg(
            $"[CrystalCounter] Lengthened the resource panel by {addUnits:F1} units (counter spacing {worldSpacing:F2}, " +
            $"{worldPerUnit:F3} world/unit) to {_lengthenedTo:F1}.");
    }

    private static (float minX, float maxX) WorldBounds(UnityEngine.RectTransform rt)
    {
        var corners = new Il2CppStructArray<UnityEngine.Vector3>(4);
        rt.GetWorldCorners(corners);
        float minX = float.MaxValue, maxX = float.MinValue;
        for (var i = 0; i < 4; i++)
        {
            minX = UnityEngine.Mathf.Min(minX, corners[i].x);
            maxX = UnityEngine.Mathf.Max(maxX, corners[i].x);
        }
        return (minX, maxX);
    }
}
