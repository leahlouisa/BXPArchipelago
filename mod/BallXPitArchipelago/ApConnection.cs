using System;
using System.Collections.Generic;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.BounceFeatures.DeathLink;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Models;
using MelonLoader;

namespace BallXPitArchipelago;

public static class ApConnection
{
    /// <summary>
    /// Must match the `game` string the ballxpit apworld registers under.
    /// </summary>
    public const string GameName = "Ball x Pit";

    public static ArchipelagoSession Session { get; private set; }
    public static string SlotName { get; private set; }
    public static Dictionary<string, object> SlotData { get; private set; }
    public static DeathLinkService DeathLinkService { get; private set; }
    public static bool DeathLinkEnabled { get; private set; }

    /// <summary>
    /// The connection died while Session was still set: the server went away, the network
    /// dropped, or the host PC slept. Session stays set, so slot data and the mod's patches keep
    /// working for the rest of the run. Checks made meanwhile are recorded and re-sent on
    /// reconnect (see ApState.SentLocationIds). Before this existed the player got no warning at
    /// all (confirmed live 2026-12-31, the host PC slept).
    /// </summary>
    public static bool ConnectionLost { get; private set; }

    private static volatile string _lostReason;

    /// <summary>Connected and the connection is still alive, so a check sent now can arrive.</summary>
    public static bool IsLive => Session != null && !ConnectionLost && _lostReason == null && Session.Socket.Connected;

    /// <summary>Call from Mod.OnUpdate (the main thread): reports a lost connection once.</summary>
    public static void Tick(MelonLogger.Instance log)
    {
        if (Session == null || ConnectionLost)
            return;
        var reason = _lostReason;
        if (reason == null && Session.Socket.Connected)
            return;

        ConnectionLost = true;
        log.Warning($"Lost the connection to Archipelago ({reason ?? "socket no longer connected"}). " +
                    "Checks made from now on are kept and sent when you reconnect.");
        ApGui.ShowToast("Lost connection to Archipelago! Reconnect from the AP panel - checks you make meanwhile are kept.");
    }

    /// <summary>Attempts to connect. Returns null on success, or an error message to show the player.</summary>
    public static string Connect(ApConfig config, MelonLogger.Instance log)
    {
        ArchipelagoSession session;
        try
        {
            session = ArchipelagoSessionFactory.CreateSession(config.Host, config.Port);
        }
        catch (Exception e)
        {
            var msg = $"Could not create a session for {config.Host}:{config.Port}: {e.Message}";
            log.Error(msg);
            return msg;
        }

        LoginResult result;
        try
        {
            result = session.TryConnectAndLogin(
                GameName,
                config.Slot,
                ItemsHandlingFlags.AllItems,
                password: config.Password);
        }
        catch (Exception e)
        {
            var msg = $"Connection to {config.Host}:{config.Port} failed: {e.Message}";
            log.Error(msg);
            return msg;
        }

        if (!result.Successful)
        {
            var failure = (LoginFailure)result;
            log.Error($"Failed to connect to {config.Host}:{config.Port} as {config.Slot}:");
            foreach (var error in failure.Errors)
                log.Error($"    {error}");
            foreach (var errorCode in failure.ErrorCodes)
                log.Error($"    {errorCode}");
            return string.Join("\n", failure.Errors);
        }

        Session = session;
        ConnectionLost = false;
        _lostReason = null;
        // Both events fire on the socket's own thread, so they only set a flag; Tick reports it
        // on the main thread. They check that this session is still the current one, so closing
        // an old session (Disconnect, or a Reconnect) isn't reported as a lost connection.
        session.Socket.SocketClosed += reason =>
        {
            if (Session == session) _lostReason = string.IsNullOrEmpty(reason) ? "the connection closed" : reason;
        };
        session.Socket.ErrorReceived += (e, message) =>
        {
            if (Session == session) _lostReason = message ?? e?.Message ?? "socket error";
        };
        SlotName = config.Slot;
        var success = (LoginSuccessful)result;
        SlotData = success.SlotData;
        log.Msg($"Connected to {config.Host}:{config.Port} as {config.Slot} " +
                $"(team {success.Team}, slot {success.Slot}).");

        // InfoDB may not be ready this early (it wasn't for the equivalent debug dump - see
        // project memory) - Mod.OnUpdate() retries via BlueprintShuffle.ApplyFromSlotData()
        // the same way ItemReceiver retries pending items, so a no-op here just means it
        // applies a little later instead of failing.
        // LevelUnlockOrder FIRST: BlueprintShuffle needs the difficulty order to know which
        // BlueprintsByLevel slot vanilla will actually read for each level (see
        // BlueprintShuffle.SlotIndexFor). It retries on the next tick if this is out of order, but
        // there's no reason to make it wait.
        // Before anything that patches DLC-relevant behaviour reads it (see DlcContent).
        DlcContent.ApplyFromSlotData(success.SlotData);
        LevelUnlockOrder.ApplyFromSlotData(success.SlotData);
        BlueprintShuffle.ApplyLocationNameOverrides(success.SlotData);
        BlueprintShuffle.ApplyPlaceholderFromSlotData(success.SlotData);
        BlueprintShuffle.ApplyFromSlotData(success.SlotData, config.Slot, session.RoomState.Seed);
        BlueprintShuffle.PopulateCharHousingBuildings();
        EconomyOptions.ApplyFromSlotData(success.SlotData);
        EvosanityOptions.ApplyFromSlotData(success.SlotData);
        EconomyOptions.ApplyBuildingCostScaling();

        // No session.Items.ItemReceived subscription: that event fires on the network
        // thread, and item application (SaveMgr/IL2CPP calls) isn't safe off the main
        // thread. Mod.OnUpdate() polls ItemReceiver.RetryPending() on the main thread
        // instead, so CatchUp here just establishes the state - it'll pick up from here.
        ItemReceiver.CatchUp(session.Items, config.Slot, session.RoomState.Seed, log);
        ItemReceiver.ResendUnconfirmedChecks(session);

        session.MessageLog.OnMessageReceived += ItemSendNotifier.OnMessageReceived;

        // DeathLinkService.OnDeathLinkReceived has the exact same network-thread hazard as
        // session.Items.ItemReceived (both are driven by the same socket.PacketReceived
        // event under the hood) - DeathLinkHandler.OnReceived only queues, it doesn't touch
        // GameMgr directly. See DeathLinkHandler.cs for the main-thread drain.
        DeathLinkService = session.CreateDeathLinkService();
        DeathLinkEnabled = IsDeathLinkEnabled(success.SlotData);
        if (DeathLinkEnabled)
        {
            DeathLinkService.EnableDeathLink();
            DeathLinkService.OnDeathLinkReceived += DeathLinkHandler.OnReceived;
            log.Msg("DeathLink enabled for this slot.");
        }

        return null;
    }

    private static bool IsDeathLinkEnabled(Dictionary<string, object> slotData)
    {
        if (slotData == null || !slotData.TryGetValue("death_link", out var value))
            return false;

        try
        {
            return Convert.ToBoolean(value);
        }
        catch
        {
            return false;
        }
    }

    public static void Disconnect()
    {
        if (Session == null)
            return;

        if (DeathLinkEnabled)
            DeathLinkService.OnDeathLinkReceived -= DeathLinkHandler.OnReceived;

        Session.MessageLog.OnMessageReceived -= ItemSendNotifier.OnMessageReceived;

        DeathLinkService = null;
        DeathLinkEnabled = false;
        SlotName = null;
        SlotData = null;

        var closing = Session;
        Session = null;
        ConnectionLost = false;
        _lostReason = null;
        // Can fault on a socket that's already dead; nothing to do about that, so observe it.
        try
        {
            closing.Socket.DisconnectAsync().ContinueWith((System.Threading.Tasks.Task t) => { _ = t.Exception; });
        }
        catch (Exception)
        {
            // Already dead; nothing to close.
        }
    }
}
