using Il2Cpp;

namespace BallXPitArchipelago;

/// <summary>
/// Whether a save slot is genuinely loaded and being played - the precondition for granting items
/// or reading save progress.
///
/// MetaSaveData.I alone is NOT enough, in either direction:
///   - It's null on the title screen until a slot is first picked (2026-12-30), which is why
///     ItemReceiver waits for it at all.
///   - Once a slot HAS been picked, it stays set after going back to the title screen: it's a plain
///     IL2CPP object, not a Unity one, so nothing nulls it when that slot's scenes unload. Confirmed
///     live 2026-12-31: a player played slot 8 unconnected, returned to the title, deleted slot 8,
///     connected, and the seed's starting resources were granted at once - into the stale
///     in-memory slot 8, which was then discarded. The new game started without them.
///
/// So also require positive evidence of a play scene: the base (BaseMgr) or a run (GameMgr), and
/// the main menu not up. Those are Unity objects, whose == null is true once their scene is gone.
/// </summary>
internal static class SaveState
{
    internal static bool IsSaveLoaded()
    {
        if (SaveMgr.I == null || MetaSaveData.I == null)
            return false;

        if (MainMenuUIMgr.I != null)
            return false;

        return BaseMgr.I != null || GameMgr.I != null;
    }
}
