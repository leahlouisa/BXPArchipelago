using Il2Cpp;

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
