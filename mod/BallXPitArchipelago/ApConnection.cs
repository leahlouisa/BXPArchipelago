using System;
using System.Collections.Generic;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.BounceFeatures.DeathLink;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Models;
using Archipelago.MultiClient.Net.Packets;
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

    // Heartbeat. A connection that dies without closing (Wi-Fi off, host PC asleep) never raises
    // SocketClosed or ErrorReceived, and Socket.Connected stays true while sends quietly pile up in
    // a buffer (confirmed live 2027-01-01, Deck Wi-Fi off: nothing changed). The only reliable
    // signal is an answer from the server, so every HeartbeatInterval we ask it for a data storage
    // key nobody sets - it always answers with a Retrieved packet - and call the connection lost
    // if nothing at all has arrived from the server within HeartbeatTimeout of an unanswered ask.
    // (Not a Bounce to our own slot: BouncePacket.Data is typed with the JToken from the library's
    // own bundled Newtonsoft.Json, which this project can't reference alongside 13.0.3.)
    private const string HeartbeatKey = "bxp_heartbeat";
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromSeconds(20);
    private static DateTime _lastHeartbeatSent;
    // The first ask sent since the last packet arrived; MinValue when nothing is outstanding.
    // Measured from an ask rather than from the last packet, so a long pause in Tick (the Deck
    // suspended, a long load) doesn't count as silence from the server.
    private static DateTime _oldestUnansweredAsk;
    private static long _lastPacketTicks; // DateTime.UtcNow.Ticks of the last packet; written by the socket thread

    private static void OnPacketReceived(ArchipelagoPacketBase packet) =>
        System.Threading.Interlocked.Exchange(ref _lastPacketTicks, DateTime.UtcNow.Ticks);

    private static void TickHeartbeat()
    {
        var now = DateTime.UtcNow;
        var lastPacket = new DateTime(System.Threading.Interlocked.Read(ref _lastPacketTicks), DateTimeKind.Utc);
        if (lastPacket >= _oldestUnansweredAsk)
            _oldestUnansweredAsk = DateTime.MinValue;
        else if (now - _oldestUnansweredAsk > HeartbeatTimeout)
        {
            _lostReason ??= $"no reply from the server for {HeartbeatTimeout.TotalSeconds:0} seconds";
            return;
        }

        if (now - _lastHeartbeatSent < HeartbeatInterval)
            return;
        _lastHeartbeatSent = now;
        if (_oldestUnansweredAsk == DateTime.MinValue)
            _oldestUnansweredAsk = now;
        try
        {
            Session.Socket.SendPacketAsync(new GetPacket { Keys = new[] { HeartbeatKey } });
        }
        catch (Exception e)
        {
            _lostReason ??= e.Message;
        }
    }

    /// <summary>Call from Mod.OnUpdate (the main thread): reports a lost connection once.</summary>
    public static void Tick(MelonLogger.Instance log)
    {
        if (Session == null || ConnectionLost)
            return;
        TickHeartbeat();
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

        // Reconnecting: the old session is only replaced once the new one has logged in. If the
        // attempt fails, the old one stays, so checks keep being saved for the next try. Clearing
        // it first (as Reconnect once did) left no session at all after a failed try, and every
        // check patch bails out on a null session (confirmed live 2027-01-01: a land expansion
        // bought after a timed-out Reconnect was never recorded).
        if (Session != null)
            Disconnect();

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
        session.Socket.PacketReceived += OnPacketReceived;
        SlotName = config.Slot;
        var success = (LoginSuccessful)result;
        // A fresh session has nothing outstanding; the first ask goes out on the next Tick.
        System.Threading.Interlocked.Exchange(ref _lastPacketTicks, DateTime.UtcNow.Ticks);
        _oldestUnansweredAsk = DateTime.MinValue;
        _lastHeartbeatSent = DateTime.MinValue;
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
        closing.Socket.PacketReceived -= OnPacketReceived;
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
