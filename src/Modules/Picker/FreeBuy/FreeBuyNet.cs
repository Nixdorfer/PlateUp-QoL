using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Picker.Logic;
using PlateUpQoL.Picker.Net;
using Controllers;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker.FreeBuy;

/// <summary>
/// The shared night shop over the mod's request channel (see PickerNet). The host owns the one
/// <see cref="FreeBuySession" /> (cart, ready flags, who is in the game) and broadcasts its <see cref="FreeBuyState" />
/// after every change and every 2 seconds; every player's window shows that state. Any player changes the cart or
/// their ready flag with a request (FreeBuyOps); the host applies it. When every machine in the game is ready the
/// host spawns the cart's letters (FreeBuyShop.SpawnLetters) and the session is done: every window closes.
/// </summary>
public static class FreeBuyNet
{
	/// <summary>Seconds between the host's periodic state broadcasts (a player who joins mid-shopping gets the state).</summary>
	private const float BroadcastInterval = 2f;

	/// <summary>A client forgets the host's state when no broadcast came for this long (day started, host left).</summary>
	private const float StaleAfter = 6.5f;

	/// <summary>Finished nights of this game process; see <see cref="CompletedNights" /> for why a reload clears some.</summary>
	private static readonly CompletedNights Completed = new CompletedNights();

	/// <summary>The host world of the last kitchen frame (a different world, or a frame outside the kitchen in between: the restaurant was (re)loaded).</summary>
	private static World _kitchenWorld;

	private static bool _wasKitchen;

	/// <summary>
	/// Full world loads / saves of this game process (<see cref="FullWorldPersistencePatch" />). "Restart day", leaving
	/// practice mode and every other LoadFullAutosave clear and reload the scene inside the same world, without a host
	/// frame outside the kitchen (seen in game), so a load is counted where it happens.
	/// </summary>
	internal static int WorldLoads;

	internal static int WorldSaves;

	private static int _loadsSeen;

	private static int _savesSeen;

	/// <summary>Practice mode (SPracticeMode) was seen since the restaurant was last entered: the next reload in place is leaving it.</summary>
	private static bool _practiceSinceEntry;

	/// <summary>Self-test: the last restaurant entry was leaving practice mode.</summary>
	internal static bool LastEntryLeftPractice { get; private set; }

	/// <summary>Self-test: how the last restaurant entry was seen ("entered" = frames outside the kitchen in between, "reloaded in place", ...).</summary>
	internal static string LastEntryReason { get; private set; } = "";

	/// <summary>Self-test: times a restaurant was entered / loaded, nights it made shoppable again, the night save state at the last finish.</summary>
	internal static int RestaurantEntries { get; private set; }

	internal static int ForgottenNights { get; private set; }

	internal static bool LastFinishAfterNightSave { get; private set; }

	/// <summary>Decides once per restaurant entry whether a loaded night opens the shop by itself.</summary>
	private static readonly LoadedNightOpener Opener = new LoadedNightOpener();

	/// <summary>Self-test: sessions opened by themselves for a loaded night, and why the last session started.</summary>
	internal static int LoadedNightOpens { get; private set; }

	internal static string LastStartReason { get; private set; } = "";

	private static int _sessionCounter = 1 + new System.Random().Next(1, 100000) * 100;

	private static bool _dirty;

	private static float _nextBroadcast;

	private static FreeBuyState _remote;

	private static float _remoteTime = -100f;

	private static bool _subscribed;

	private static FreeBuyState _hostSnapshot;

	private static string _hostSnapshotKey;

	// Host world facts, refreshed every frame by FreeBuyHostSystem.
	internal static bool HostNight;

	/// <summary>The host's SMoney (-1: unknown), shown in the shop's right column.</summary>
	internal static int HostMoney = -1;

	/// <summary>Self-test: the kind of the next session regardless of the night (null: FreeBuyRules.KindOf).</summary>
	internal static FreeBuyKind? TestKind;

	internal static bool HostBlocked;

	internal static int HostDay;

	internal static string HostRestaurant = "";

	internal static int HostFrame = -100;

	/// <summary>Which game blockers hold the shop back (diagnostics, empty when none).</summary>
	internal static string BlockReason = "";

	/// <summary>Host: tonight's session (null: none).</summary>
	public static FreeBuySession Session { get; private set; }

	/// <summary>Raised on every machine when the state it shows changed.</summary>
	public static event Action Changed;

	/// <summary>Requests the host applied (self-test).</summary>
	public static int HostHandled { get; private set; }

	/// <summary>Sessions finished with every player ready, or ended by the host (self-test).</summary>
	public static int Finished { get; private set; }

	/// <summary>Sessions the host ended before everyone was ready ("Finish now", self-test).</summary>
	public static int FinishedByHost { get; private set; }

	/// <summary>Self-test: extra (fake) machines counted as players in the game.</summary>
	internal static readonly List<int> TestExtraMachines = new List<int>();

	/// <summary>This machine runs the shop (host / single player): only the host sees "Finish now".</summary>
	public static bool IsHost => !PickerNet.IsClient;

	/// <summary>This game instance (InputSourceIdentifier); local co-op players share it.</summary>
	public static int LocalMachine => InputSourceIdentifier.Identifier.Value;

	private static bool HostFresh => Time.frameCount - HostFrame <= 5;

	/// <summary>The night shop as this machine shows it, null when there is nothing to show.</summary>
	public static FreeBuyState State
	{
		get
		{
			if (PickerNet.IsClient)
			{
				EnsureSubscribed();
				if (_remote != null && (Time.unscaledTime - _remoteTime > StaleAfter || !PickerChannelView.IsAvailable))
				{
					_remote = null;
				}
				return _remote;
			}
			return HostState();
		}
	}

	internal static void EnsureSubscribed()
	{
		if (!_subscribed)
		{
			_subscribed = true;
			PickerChannelView.ResultReceived += OnResult;
		}
	}

	/// <summary>Client: a state from the host (broadcast, or the reply to one of our requests).</summary>
	private static void OnResult(PickerResult result)
	{
		if (!PickerNet.IsClient || result == null || !FreeBuyState.TryDecode(result.Message, out var state))
		{
			return;
		}
		if (!state.IsNewerThan(_remote) && Time.unscaledTime - _remoteTime < StaleAfter)
		{
			_remoteTime = Time.unscaledTime;
			return;
		}
		_remote = state;
		_remoteTime = Time.unscaledTime;
		RaiseChanged();
	}

	private static void RaiseChanged()
	{
		try
		{
			Changed?.Invoke();
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[Dory's Appliance Picker] Night shop update failed: " + ex.Message);
		}
	}

	/// <summary>
	/// Changes the shared shop: applied directly on the host, sent to the host by a client. False when there is no
	/// channel (the host does not run this mod version).
	/// </summary>
	public static bool Send(string op, int id = 0, int count = 0)
	{
		if (!PickerNet.IsClient)
		{
			HostApply(op, id, count);
			return true;
		}
		EnsureSubscribed();
		if (!PickerChannelView.IsAvailable)
		{
			return false;
		}
		return PickerChannelView.Send(new PickerRequest
		{
			Op = op,
			RequestId = PickerNet.NewRequestId(),
			PlayerId = PlayerUpdatePatch.LocalPlayerId,
			Id = id,
			Count = count
		});
	}

	/// <summary>Ready for the cart this machine shows (<paramref name="cartStamp" />, see FreeBuyState.CartStamp) or not ready.</summary>
	public static bool SetReady(bool ready, int cartStamp)
	{
		return Send(FreeBuyOps.Ready, LocalMachine, ready ? cartStamp : 0);
	}

	/// <summary>
	/// Host: a request from the channel (any player, the host's own loop-back included). Returns the state as the reply;
	/// a window heartbeat that changed nothing gets an empty reply (the periodic broadcast carries the state).
	/// </summary>
	internal static string HostExecute(PickerRequest request)
	{
		bool changed = HostApply(request.Op, request.Id, request.Count);
		if (request.Op == FreeBuyOps.Shown && !changed)
		{
			return "";
		}
		return HostState()?.Encode() ?? "";
	}

	/// <summary>
	/// The host's "Finish now": ends tonight's shop for everyone with the current cart (the next host frame spawns the
	/// letters and closes every window, as when everyone is ready). Host only: false on a client (a client's
	/// <see cref="FreeBuyOps.FinishNow" /> request is ignored by the host) or when there is nothing to end.
	/// </summary>
	public static bool HostFinishNow()
	{
		if (PickerNet.IsClient || !global::PlateUpQoL.Core.QolGate.Picker || Session == null)
		{
			return false;
		}
		Session.SetClock(Time.unscaledTime);
		if (!Session.HostFinishNow())
		{
			return false;
		}
		Debug.Log("[Dory's Appliance Picker] Night shop session " + Session.Id + ": the host ends it now (not ready: " + string.Join(",", Session.Present.Where((int m) => !Session.Ready.Contains(m) && !Session.Lost.Contains(m)).Select((int m) => m.ToString()).ToArray()) + ")");
		MarkDirty();
		return true;
	}

	/// <summary>This machine's window is shown for <paramref name="session" /> (heartbeat) or was lost (counts as ready).</summary>
	public static bool ReportWindow(bool shown, int session)
	{
		return Send(shown ? FreeBuyOps.Shown : FreeBuyOps.Lost, LocalMachine, session);
	}

	private static bool HostApply(string op, int id, int count)
	{
		HostHandled++;
		bool changed;
		Session?.SetClock(Time.unscaledTime);
		if (op == FreeBuyOps.Open)
		{
			changed = TryStartManual();
		}
		else if (op == FreeBuyOps.Get)
		{
			changed = true;
		}
		else
		{
			changed = Session != null && Session.Apply(op, id, count);
		}
		if (changed)
		{
			MarkDirty();
		}
		return changed;
	}

	private static void MarkDirty()
	{
		_dirty = true;
		_hostSnapshotKey = null;
		RaiseChanged();
	}

	private static string RestaurantDayKey(int day)
	{
		return HostRestaurant + ":" + day;
	}

	/// <summary>
	/// Host: no session tonight, but one may be opened from the sidebar (the host switched to free purchase during
	/// the night; a loaded night opens its session by itself).
	/// </summary>
	private static bool CanStartHost()
	{
		return Session == null && HostNight && HostFresh && FreeBuyShop.ShopOpens(HostDay) && !Completed.Contains(RestaurantDayKey(HostDay));
	}

	private static bool TryStartManual()
	{
		if (!CanStartHost())
		{
			return false;
		}
		Start(HostDay, "opened from the sidebar");
		return true;
	}

	private static void Start(int day, string why)
	{
		FreeBuyKind kind = (TestKind ?? FreeBuyRules.KindOf(day, FreeBuyShop.RenovationShop));
		Session = new FreeBuySession(++_sessionCounter, day, kind);
		Session.SetClock(Time.unscaledTime);
		if (HostMoney >= 0)
		{
			Session.SetMoney(HostMoney);
		}
		_catalogFrame = -1000;
		LastStartReason = why;
		Debug.Log("[Dory's Appliance Picker] Night shop session " + Session.Id + " for night " + day + " (" + why + (kind == FreeBuyKind.Renovation ? ", renovation shop" : "") + ")");
	}

	private static FreeBuyState HostState()
	{
		if (Session == null && !(HostNight && HostFresh && FreeBuyShop.ShopOpens(HostDay)))
		{
			return null;
		}
		int mode = (int)FreeBuyShop.Mode;
		bool canStart = CanStartHost();
		string key = (Session?.Id ?? 0) + ":" + (Session?.Version ?? 0) + ":" + mode + ":" + canStart + ":" + HostDay;
		if (_hostSnapshot == null || key != _hostSnapshotKey)
		{
			_hostSnapshot = (Session != null) ? Session.Snapshot(mode) : new FreeBuyState
			{
				Mode = mode,
				Day = HostDay
			};
			_hostSnapshot.CanStart = canStart;
			_hostSnapshotKey = key;
		}
		return _hostSnapshot;
	}

	/// <summary>Host: the state to broadcast now (after a change, or periodically), null when nothing is due.</summary>
	internal static PickerResult TakeBroadcast()
	{
		bool due = _dirty || Time.unscaledTime >= _nextBroadcast;
		if (!due)
		{
			return null;
		}
		FreeBuyState state = HostState();
		_dirty = false;
		_nextBroadcast = Time.unscaledTime + BroadcastInterval;
		if (state == null)
		{
			return null;
		}
		return new PickerResult
		{
			RequestId = "",
			Ok = true,
			Message = state.Encode()
		};
	}

	private static int _catalogFrame = -1000;

	/// <summary>Host, every frame (FreeBuyHostSystem).</summary>
	internal static void HostUpdate(World world, bool kitchen, bool night, bool day, bool blocked, bool dayKnown, int dayNumber, string restaurant, IEnumerable<int> machines, bool nightSaved, bool practice, int money = -1)
	{
		HostMoney = money;
		if (kitchen && _wasKitchen && _kitchenWorld == world && _savesSeen != WorldSaves)
		{
			// A full save in the restaurant (the practice popup, a day start, quit to the HQ, ...): the letters of every
			// night finished so far are in it. Only leaving practice mode keeps such nights done (CompletedNights).
			int saved = Completed.MarkSaved();
			if (saved > 0)
			{
				Debug.Log("[Dory's Appliance Picker] Night shop: full save, " + saved + " finished night(s) now have their letters in the save");
			}
		}
		_savesSeen = WorldSaves;
		if (kitchen && (!_wasKitchen || _kitchenWorld != world || _loadsSeen != WorldLoads))
		{
			bool inPlace = _wasKitchen && _kitchenWorld == world;
			// Leaving practice mode is a LoadFullAutosave in place after frames with SPracticeMode (the loaded save has none).
			bool leftPractice = inPlace && _practiceSinceEntry;
			RestaurantEntered(leftPractice ? "reloaded in place (left practice mode)" : (inPlace ? "reloaded in place" : "entered"), leftPractice);
		}
		_loadsSeen = WorldLoads;
		if (kitchen && practice)
		{
			_practiceSinceEntry = true;
		}
		_wasKitchen = kitchen;
		if (kitchen)
		{
			_kitchenWorld = world;
		}
		HostNight = kitchen && night;
		HostBlocked = blocked;
		HostDay = dayNumber;
		HostRestaurant = restaurant ?? "";
		HostFrame = Time.frameCount;
		if (!kitchen)
		{
			FreeBuyShop.PendingDay = -1;
			Opener.Cancel();
			if (Session != null)
			{
				EndSession("left the restaurant");
			}
			return;
		}
		if (FreeBuyShop.PendingDay >= 0)
		{
			int pending = FreeBuyShop.PendingDay;
			FreeBuyShop.PendingDay = -1;
			if (Session != null && Session.Open)
			{
				Session.Discard();
			}
			Start(pending, "the night's roll was skipped");
			MarkDirty();
		}
		// A loaded night (no vanilla roll): the shop opens by itself, as on any other night.
		if (Opener.Pending && Opener.Step(night, day, dayKnown, dayNumber, FreeBuyShop.ShopOpens(dayNumber), Session != null, Completed.Contains(RestaurantDayKey(dayNumber))))
		{
			Start(dayNumber, "loaded at night");
			LoadedNightOpens++;
			MarkDirty();
		}
		if (Session == null)
		{
			return;
		}
		if (day || !night)
		{
			EndSession("the day started");
			return;
		}
		if (!Session.Open)
		{
			return;
		}
		bool changed = Session.SetPresent((TestExtraMachines.Count > 0) ? machines.Concat(TestExtraMachines) : machines);
		changed |= Session.SetBlocked(blocked);
		// The right column shows the restaurant's coins to every player (clients have no SMoney).
		changed |= money >= 0 && Session.SetMoney(money);
		// Fallbacks: a window that never showed / stopped reporting counts as ready.
		if (Session.Tick(Time.unscaledTime))
		{
			changed = true;
			Debug.Log("[Dory's Appliance Picker] Night shop session " + Session.Id + ": window lost, counts as ready (" + Session.LastLostReason + ")");
		}
		if (!blocked && (Time.frameCount - _catalogFrame >= 60 || Session.Catalog.Count == 0 && Time.frameCount - _catalogFrame >= 10))
		{
			_catalogFrame = Time.frameCount;
			try
			{
				List<FreeBuyItem> items = FreeBuyShop.BuildCatalog(world.EntityManager, Session.Kind);
				FreeBuyShop.PriceMultiplier(world.EntityManager, out var randomPrices, out _);
				changed |= Session.SetCatalog(items.Select((FreeBuyItem i) => i.Id).ToList(), items.Select((FreeBuyItem i) => i.Price).ToList(), randomPrices);
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[Dory's Appliance Picker] Night shop catalog failed: " + ex.Message);
			}
		}
		if (Session.ShouldFinish)
		{
			int spawned = 0;
			List<int> letters = Session.Cart.Expand();
			try
			{
				spawned = FreeBuyShop.SpawnLetters(world, letters);
			}
			catch (Exception ex)
			{
				Debug.LogError("[Dory's Appliance Picker] Night shop letters failed: " + ex);
			}
			Session.Finish(spawned);
			// After the night's save these letters are in no save file until the next full save (MarkSaved).
			LastFinishAfterNightSave = nightSaved;
			Completed.Add(RestaurantDayKey(Session.Day), !nightSaved);
			Finished++;
			if (Session.EndedByHost)
			{
				FinishedByHost++;
			}
			Debug.Log("[Dory's Appliance Picker] Night shop session " + Session.Id + " done: " + (Session.EndedByHost ? "ended by the host" : "everyone ready") + " (" + string.Join(",", Session.Present.Select((int m) => m.ToString()).ToArray()) + (Session.Lost.Count > 0 ? "; lost windows " + string.Join(",", Session.Lost.Select((int m) => m.ToString()).ToArray()) : "") + "), " + spawned + " / " + letters.Count + " letters");
			changed = true;
		}
		if (changed)
		{
			MarkDirty();
		}
	}

	/// <summary>
	/// Host: a restaurant was entered (new run, a save loaded, the day restarted, practice mode left). Every finished
	/// night counts as not shopped again, except after leaving practice mode (<see cref="CompletedNights.ForgetOnLoad" />);
	/// a loaded night opens its shop by itself (<see cref="LoadedNightOpener" />, decided in the next frames).
	/// </summary>
	private static void RestaurantEntered(string why, bool leftPractice)
	{
		_practiceSinceEntry = false;
		LastEntryLeftPractice = leftPractice;
		LastEntryReason = why;
		RestaurantEntries++;
		Debug.Log("[Dory's Appliance Picker] Night shop: restaurant " + why);
		if (Session != null)
		{
			// A session of the restaurant as it was before: its letters (if any) are not in this world.
			if (Session.Open)
			{
				Session.Discard();
			}
			Session = null;
			_hostSnapshotKey = null;
		}
		Opener.Entered();
		int forgotten = Completed.ForgetOnLoad(leftPractice);
		ForgottenNights += forgotten;
		if (forgotten > 0)
		{
			Debug.Log("[Dory's Appliance Picker] Night shop: restaurant " + why + ", " + forgotten + " finished night(s) count as not shopped");
		}
	}

	/// <summary>Host: the session ends without everyone ready (nothing is spawned); the closed state is broadcast once.</summary>
	private static void EndSession(string why)
	{
		if (Session.Open)
		{
			Session.Discard();
			Debug.Log("[Dory's Appliance Picker] Night shop session " + Session.Id + " closed (" + why + "), nothing spawned");
			MarkDirty();
			return;
		}
		if (!_dirty)
		{
			Session = null;
			_hostSnapshotKey = null;
		}
	}

	/// <summary>Self-test: forget tonight's session and the finished nights (host only).</summary>
	internal static void TestReset()
	{
		Session = null;
		Completed.Clear();
		FreeBuyShop.PendingDay = -1;
		Opener.Cancel();
		MarkDirty();
	}

	/// <summary>Self-test: starts a session for tonight as if the roll had been skipped.</summary>
	internal static void TestStart(int day)
	{
		Start(day, "self-test");
		MarkDirty();
	}
}

/// <summary>Host: feeds the world state into <see cref="FreeBuyNet" /> (night, popups / card choice, players) every frame.</summary>
[AlwaysUpdateSystem]
public class FreeBuyHostSystem : GenericSystemBase, IModSystem
{
	private EntityQuery _kitchen;

	private EntityQuery _night;

	private EntityQuery _day;

	private EntityQuery _blockers;

	private EntityQuery _players;

	private readonly List<int> _machines = new List<int>();

	private EntityQuery _options;

	private bool _wasBlocked;

	private EntityQuery _requests;

	private EntityQuery _popups;

	private EntityQuery _showing;

	private EntityQuery _nightSaved;

	private EntityQuery _practice;

	/// <summary>FullSaveAtNight's private SHasSaved marker was found (self-test).</summary>
	internal static bool NightSaveMarkerKnown { get; private set; }

	/// <summary>The night's autosave was requested (FullSaveAtNight.SHasSaved exists), last host frame (self-test).</summary>
	internal static bool NightSaved { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		// FullSaveAtNight adds its private SHasSaved singleton when it requests the night's full save (first unpaused
		// night frame) and removes it on the next night's first frame.
		Type marker = typeof(FullSaveAtNight).GetNestedType("SHasSaved", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
		NightSaveMarkerKnown = marker != null;
		if (marker != null)
		{
			_nightSaved = GetEntityQuery(ComponentType.ReadOnly(marker));
		}
		else
		{
			Debug.LogWarning("[Dory's Appliance Picker] FullSaveAtNight.SHasSaved not found: finished nights stay finished after a reload");
		}
		_kitchen = GetEntityQuery(typeof(SKitchenMarker));
		_night = GetEntityQuery(typeof(SIsNightTime));
		_day = GetEntityQuery(typeof(SIsDayTime));
		_practice = GetEntityQuery(typeof(SPracticeMode));
		_players = GetEntityQuery(typeof(CPlayer));
		// The same blockers HandleNewShop waits for before it delivers the night's letters.
		_blockers = GetEntityQuery(new QueryHelper().Any(typeof(CProgressionOption), typeof(CProgressionRequest), typeof(CPopup), typeof(FindBonusUnlocks.SIsShowing)));
		_options = GetEntityQuery(typeof(CProgressionOption));
		_requests = GetEntityQuery(typeof(CProgressionRequest));
		_popups = GetEntityQuery(typeof(CPopup));
		_showing = GetEntityQuery(typeof(FindBonusUnlocks.SIsShowing));
	}

	/// <summary>Which of HandleNewShop's blockers exist (diagnostics).</summary>
	internal string BlockReason()
	{
		return "options=" + _options.CalculateEntityCount() + " requests=" + _requests.CalculateEntityCount() + " popups=" + _popups.CalculateEntityCount() + " bonusShowing=" + _showing.CalculateEntityCount();
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Picker) return;
		if (!PickerNet.Simulates(base.World) || PickerNet.IsClient)
		{
			return;
		}
		try
		{
			_machines.Clear();
			using (NativeArray<CPlayer> players = _players.ToComponentDataArray<CPlayer>(Allocator.Temp))
			{
				foreach (CPlayer player in players)
				{
					if (!_machines.Contains(player.InputSource))
					{
						_machines.Add(player.InputSource);
					}
				}
			}
			string restaurant = TryGetSingleton<SFixedSeed>(out var seed) ? seed.Seed.StrValue : "";
			bool dayKnown = TryGetSingleton<SDay>(out var sday);
			int day = dayKnown ? sday.Day : 0;
			bool blocked = !_blockers.IsEmpty;
			if (blocked != _wasBlocked)
			{
				_wasBlocked = blocked;
				FreeBuyNet.BlockReason = blocked ? BlockReason() : "";
				if (blocked && FreeBuyNet.Session != null && FreeBuyNet.Session.Open)
				{
					Debug.Log("[Dory's Appliance Picker] Night shop waits for the game: " + FreeBuyNet.BlockReason);
				}
			}
			// Unknown marker: assume the night was not saved yet (the night stays done after a reload, the old behaviour).
			NightSaved = NightSaveMarkerKnown && !_nightSaved.IsEmptyIgnoreFilter;
			int money = TryGetSingleton<SMoney>(out var coins) ? coins.Amount : (-1);
			FreeBuyNet.HostUpdate(base.World, !_kitchen.IsEmptyIgnoreFilter, !_night.IsEmptyIgnoreFilter, !_day.IsEmptyIgnoreFilter, blocked, dayKnown, day, restaurant, _machines, NightSaved, !_practice.IsEmptyIgnoreFilter, money);
		}
		catch (Exception ex)
		{
			Debug.LogError("[Dory's Appliance Picker] Night shop: " + ex);
		}
	}
}

/// <summary>Counts full world loads / saves for <see cref="FreeBuyNet" /> (reloads in place, saves that hold a night's letters).</summary>
[HarmonyPatch]
internal static class FullWorldPersistencePatch
{
	[HarmonyPostfix]
	[HarmonyPatch(typeof(FullWorldSaveSystem), nameof(FullWorldSaveSystem.Load))]
	[global::PlateUpQoL.Core.QolGateExempt("Bookkeeping only: counts full world loads (free-buy reload detection stays right if the module is switched on later).")]
	private static void AfterLoad(bool __result)
	{
		if (__result)
		{
			FreeBuyNet.WorldLoads++;
		}
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(FullWorldSaveSystem), nameof(FullWorldSaveSystem.Save))]
	[global::PlateUpQoL.Core.QolGateExempt("Bookkeeping only: counts full world saves (free-buy reload detection stays right if the module is switched on later).")]
	private static void AfterSave(bool __result)
	{
		if (__result)
		{
			FreeBuyNet.WorldSaves++;
		}
	}
}
