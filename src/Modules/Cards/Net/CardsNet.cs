using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using PlateUpQoL.Cards.Helpers;
using KitchenData;
using KitchenMods;
using Platforms;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Cards.Net;

/// <summary>
/// Client → host request channel, so every player can edit the cards (the same "carrier channel" as
/// AppliancePicker / RestaurantFreeBuild). A singleton entity on the host gets a view on every player's
/// machine. Requests travel as a vanilla <c>NameplateView.ResponseData</c> routed by the
/// <see cref="CardsRequestChannel" /> HandleType to <see cref="CardsRequestHandler" />; the host answers and
/// pushes its state as a vanilla <c>AchievementDistributionView.ViewData</c>. Both carry
/// <see cref="CardsChannelCodec" /> text, so no network serializer has to be patched.
/// Every player needs the same version of this mod.
/// </summary>
public sealed class CardsRequestChannel
{
}

public struct SCardsManagerChannel : IComponentData, IModComponent
{
}

internal static class CardsNet
{
	internal const string Key = global::PlateUpQoL.Core.Net.QolChannels.CardsKey;

	internal const float ReplyTimeout = 15f;

	internal static readonly ViewType ChannelViewType = (ViewType)global::PlateUpQoL.Core.Net.QolChannels.Cards;

	/// <summary>Random per game instance; identifies this player as the sender of requests.</summary>
	internal static readonly string LocalSender = Guid.NewGuid().ToString("N").Substring(0, 12);

	/// <summary>The host's state as last received (clients only).</summary>
	internal static readonly CardsMirror Mirror = new CardsMirror();

	private static readonly Dictionary<string, (Action<CardsResult> callback, float sent, CardsRequest request)> Pending = new Dictionary<string, (Action<CardsResult>, float, CardsRequest)>();

	private static readonly HashSet<string> SeenDone = new HashSet<string>();

	private static readonly Queue<string> SeenDoneOrder = new Queue<string>();

	private static int _counter;

	private static bool _wasClient;

	private static float _clientSince;

	private static int _lastRole = -1;

	/// <summary>Requests waiting for an answer (self-test).</summary>
	internal static int PendingCount => Pending.Count;

	/// <summary>Host messages decoded since start (self-test).</summary>
	internal static int Received;

	/// <summary>This machine joined someone else's game.</summary>
	internal static bool IsClient => Session.NetworkedPlayState == NetworkedPlayState.Client;

	/// <summary>The host runs this mod version and its channel view exists here.</summary>
	internal static bool Available => CardsChannelView.Current != null;

	/// <summary>How this player edits the cards (<see cref="CardsChannelCodec.ClientRole" />).</summary>
	internal static int Role => CardsChannelCodec.ClientRole(IsClient, Available, Mirror.Valid, _wasClient ? (Time.realtimeSinceStartup - _clientSince) : 0f);

	/// <summary>
	/// Edits go to the host: this machine is a client and the host's Cards Manager answered (or answers now).
	/// A client whose host lacks the mod keeps the old behaviour (local settings only).
	/// </summary>
	internal static bool ClientMode => Role == CardsChannelCodec.RoleShared;

	/// <summary>Just joined: the host's state has not arrived yet, so edits are refused instead of going to the local settings.</summary>
	internal static bool Connecting => Role == CardsChannelCodec.RoleConnecting;

	/// <summary>True when this player may add / remove cards in the current restaurant.</summary>
	internal static bool CanChangeRun => !IsClient || ClientMode;

	/// <summary>In a restaurant: the host's view of it for clients, the local scene otherwise.</summary>
	internal static bool InKitchen
	{
		get
		{
			if (IsClient && Mirror.Valid)
			{
				return Mirror.InKitchen;
			}
			return GameInfo.CurrentScene == SceneType.Kitchen;
		}
	}

	internal static bool IsPending(int id)
	{
		return OperationLog.PendingIds.Contains(id) || (IsClient && Mirror.Valid && Mirror.Pending.Contains(id));
	}

	/// <summary>Reads a preference the host shares (only on clients with a mirrored state).</summary>
	internal static bool TryReadMirror<T>(string key, out T value)
	{
		value = default(T);
		return IsClient && Mirror.TryGet(key, out value);
	}

	/// <summary>Lets Type.GetType resolve this mod's types by assembly-qualified name (the mod assembly is loaded from bytes).</summary>
	internal static void InstallAssemblyResolve()
	{
		global::PlateUpQoL.Core.Net.AssemblyResolve.Install();
	}

	/// <summary>
	/// Sends a request to the host through the channel view (the host's own requests loop back locally).
	/// Fills in RequestId and Sender; shows the effect at once on a client. False when the channel is down.
	/// </summary>
	internal static bool Send(CardsRequest request, Action<CardsResult> onResult)
	{
		if (request == null || !Available)
		{
			return false;
		}
		request.RequestId = LocalSender + ":" + (++_counter);
		request.Sender = LocalSender;
		if (!CardsChannelView.Enqueue(CardsChannelCodec.Encode(request)))
		{
			return false;
		}
		if (CardsChannelCodec.ExpectsReply(request.Op))
		{
			// A successful sync is answered by the state push only: nothing to wait for.
			Pending[request.RequestId] = (onResult, Time.realtimeSinceStartup, request);
		}
		if (IsClient && Mirror.Valid && request.Op != CardsRequest.OpSync)
		{
			Mirror.ApplyOptimistic(request);
			CardsModule.BumpSettingsRevision();
		}
		return true;
	}

	/// <summary>Text for a failed result, in this player's language.</summary>
	internal static string Describe(CardsResult result)
	{
		if (result == null)
		{
			return CMText.Get("net.failed");
		}
		if (!string.IsNullOrEmpty(result.ErrorKey))
		{
			return CMText.Get(result.ErrorKey);
		}
		string text = CMText.Resolve(result.Message);
		return string.IsNullOrEmpty(text) ? CMText.Get(result.Ok ? "net.ok" : "net.failed") : text;
	}

	/// <summary>Every frame (from the cards window object): reply timeouts, leaving a game.</summary>
	internal static void Tick()
	{
		bool client = IsClient;
		if (client && !_wasClient)
		{
			_clientSince = Time.realtimeSinceStartup;
		}
		if (_wasClient && !client)
		{
			// Left someone else's game: forget their state and the operations still waiting there.
			Mirror.Clear();
			OperationLog.PendingIds.Clear();
			CardsModule.BumpSettingsRevision();
		}
		_wasClient = client;
		int role = Role;
		if (role != _lastRole)
		{
			// e.g. the grace period for a new client ended: buttons and status follow.
			_lastRole = role;
			CardsModule.BumpSettingsRevision();
		}
		if (Pending.Count == 0)
		{
			return;
		}
		float now = Time.realtimeSinceStartup;
		List<string> expired = null;
		foreach (KeyValuePair<string, (Action<CardsResult> callback, float sent, CardsRequest request)> pair in Pending)
		{
			if (now - pair.Value.sent > ReplyTimeout || !Available && now - pair.Value.sent > 3f)
			{
				(expired ?? (expired = new List<string>())).Add(pair.Key);
			}
		}
		if (expired == null)
		{
			return;
		}
		foreach (string id in expired)
		{
			var entry = Pending[id];
			Pending.Remove(id);
			Finish(entry.callback, entry.request, new CardsResult
			{
				RequestId = id,
				Sender = LocalSender,
				Op = entry.request.Op,
				Ok = false,
				ErrorKey = "net.timeout"
			});
		}
	}

	/// <summary>A new channel view came up (joined a game, scene change): drop stale requests, ask for the host's state.</summary>
	internal static void OnChannelChanged(CardsChannelView view)
	{
		if (view != null && IsClient)
		{
			Send(new CardsRequest
			{
				Op = CardsRequest.OpSync
			}, null);
		}
	}

	/// <summary>Everyone: one message from the host.</summary>
	internal static void OnHostMessage(string text)
	{
		switch (CardsChannelCodec.KindOf(text))
		{
		case "res":
		{
			if (!CardsChannelCodec.TryDecodeResult(text, out var result) || result.Sender != LocalSender || !Pending.TryGetValue(result.RequestId, out var entry))
			{
				break;
			}
			Received++;
			Pending.Remove(result.RequestId);
			Finish(entry.callback, entry.request, result);
			break;
		}
		case "done":
		{
			if (!CardsChannelCodec.TryDecodeDone(text, out var done) || done.Sender != LocalSender || !IsClient || !RememberDone(done.Seq))
			{
				break;
			}
			Received++;
			if (Mirror.Valid)
			{
				Mirror.Pending.Remove(done.Id);
			}
			CardsManagerController.RaiseOperationCompleted(done.Id, done.Ok, CMText.Resolve(done.Message));
			break;
		}
		case "state":
		{
			if (!IsClient || !CardsChannelCodec.TryDecodeState(text, out var state))
			{
				break;
			}
			Received++;
			bool prefsChanged = !Mirror.Valid || Mirror.Prefs.Count != state.Prefs.Count || state.Prefs.Any((KeyValuePair<string, string> p) => !Mirror.Prefs.TryGetValue(p.Key, out var v) || v != p.Value);
			Mirror.Apply(state);
			// Requests still in flight keep showing their effect until the host has handled them.
			foreach (var pending in Pending.Values)
			{
				Mirror.ApplyOptimistic(pending.request);
			}
			if (prefsChanged)
			{
				// Shared settings (card groups, mode…) can change what the catalog presents.
				UnlockHelpers.InvalidateCatalog();
			}
			CardsModule.BumpSettingsRevision();
			break;
		}
		}
	}

	private static void Finish(Action<CardsResult> callback, CardsRequest request, CardsResult result)
	{
		if (!result.Ok && IsClient && Mirror.Valid)
		{
			Mirror.Revert();
			foreach (var pending in Pending.Values)
			{
				Mirror.ApplyOptimistic(pending.request);
			}
			CardsModule.BumpSettingsRevision();
		}
		if (callback == null)
		{
			return;
		}
		try
		{
			callback(result);
		}
		catch (Exception ex)
		{
			CardsModule.LogError("Cards request callback failed: " + ex);
		}
	}

	private static bool RememberDone(string seq)
	{
		if (string.IsNullOrEmpty(seq) || !SeenDone.Add(seq))
		{
			return false;
		}
		SeenDoneOrder.Enqueue(seq);
		while (SeenDoneOrder.Count > 256)
		{
			SeenDone.Remove(SeenDoneOrder.Dequeue());
		}
		return true;
	}

	/// <summary>Host: the state every player mirrors.</summary>
	internal static CardsState BuildHostState()
	{
		CardsState state = new CardsState
		{
			InKitchen = GameInfo.CurrentScene == SceneType.Kitchen
		};
		if (state.InKitchen && CardsManagerController.TryGetCurrentUnlockIds(out var run))
		{
			state.RunKnown = true;
			state.Run = run;
		}
		state.Pending = new HashSet<int>(OperationLog.PendingIds);
		state.PickReason = global::PlateUpQoL.Cards.Pick.CardPickHost.Reason ?? "";
		state.PickCost = global::PlateUpQoL.Cards.Pick.CardPickHost.Cost;
		foreach (Unlock unlock in UnlockHelpers.GetAllUnlocksEnumerable())
		{
			if (unlock == null)
			{
				continue;
			}
			if (UnlockHelpers.GetEnabledState(unlock))
			{
				state.Enabled.Add(unlock.ID);
			}
			if (UnlockHelpers.GetAutoAddState(unlock))
			{
				state.AutoAdd.Add(unlock.ID);
			}
		}
		if (CardsModule.PrefManager != null)
		{
			state.Prefs[SharedPrefs.Mode] = SharedPrefs.Format(CardsModule.PrefManager.Get<int>(SharedPrefs.Mode));
			state.Prefs[SharedPrefs.ResetMode] = SharedPrefs.Format(CardsModule.PrefManager.Get<int>(SharedPrefs.ResetMode));
			state.Prefs[SharedPrefs.CardGroups] = SharedPrefs.Format(CardsModule.PrefManager.Get<string>(SharedPrefs.CardGroups));
			state.Prefs[SharedPrefs.DayInterval] = SharedPrefs.Format(CardsModule.PrefManager.Get<int>(SharedPrefs.DayInterval));
			state.Prefs[SharedPrefs.ValidityCheck] = SharedPrefs.Format(CardsModule.PrefManager.Get<bool>(SharedPrefs.ValidityCheck));
		}
		return state;
	}

	/// <summary>Only server-mode worlds (host or single player) run the simulation and have a PlayerManager.</summary>
	internal static bool Simulates(World world)
	{
		return world != null && world.IsCreated && world.GetExistingSystem<PlayerManager>() != null;
	}
}

/// <summary>Everyone: the prefab for the channel's custom ViewType.</summary>
[HarmonyPatch(typeof(LocalViewRouter), "GetPrefab")]
internal static class CardsChannelPrefabPatch
{
	private static GameObject _prefab;

	[HarmonyPrefix]
	[global::PlateUpQoL.Core.QolGateExempt("Network compat: only supplies the prefab for this mod's own channel ViewType (vanilla has none for it); no-op for every vanilla ViewType.")]
	private static bool Prefix(ViewType view_type, ref GameObject __result)
	{
		if (view_type != CardsNet.ChannelViewType)
		{
			return true;
		}
		if (_prefab == null)
		{
			_prefab = new GameObject("CardsManagerChannel (template)");
			_prefab.AddComponent<CardsChannelView>();
			UnityEngine.Object.DontDestroyOnLoad(_prefab);
		}
		__result = _prefab;
		return false;
	}
}

/// <summary>Everyone (host included): the local end of the channel.</summary>
public class CardsChannelView : ResponsiveObjectView<AchievementDistributionView.ViewData, NameplateView.ResponseData>
{
	internal static CardsChannelView Current;

	private static readonly Queue<string> Outbox = new Queue<string>();

	private bool _initialised;

	/// <summary>Routes our requests to CardsRequestHandler instead of the vanilla nameplate handler.</summary>
	public override Type ResponseType => typeof(CardsRequestChannel);

	internal static bool Enqueue(string text)
	{
		if (Current == null || Outbox.Count > 64)
		{
			return false;
		}
		Outbox.Enqueue(text);
		return true;
	}

	public override void Initialise()
	{
		base.Initialise();
		_initialised = true;
		SetCurrent(this);
	}

	public override void Remove()
	{
		if (Current == this)
		{
			SetCurrent(null);
		}
		base.Remove();
	}

	protected override void OnDestroy()
	{
		if (Current == this)
		{
			SetCurrent(null);
		}
		base.OnDestroy();
	}

	/// <summary>Requests queued for one channel never leak into the next (new game, reconnect).</summary>
	private static void SetCurrent(CardsChannelView view)
	{
		if (Current == view)
		{
			return;
		}
		Outbox.Clear();
		Current = view;
		CardsNet.OnChannelChanged(view);
	}

	public override bool HasStateUpdate(out IResponseData state)
	{
		if (_initialised && Current == this && Outbox.Count > 0)
		{
			state = new NameplateView.ResponseData
			{
				NewName = Outbox.Dequeue()
			};
			return true;
		}
		state = null;
		return false;
	}

	protected override void UpdateData(AchievementDistributionView.ViewData data)
	{
		if (!string.IsNullOrEmpty(data.Achievement))
		{
			try
			{
				CardsNet.OnHostMessage(data.Achievement);
			}
			catch (Exception ex)
			{
				CardsModule.LogError("Cards channel message failed: " + ex);
			}
		}
	}
}

/// <summary>
/// Host: keeps the channel entity alive, receives requests, validates and applies them with the host's
/// settings, answers, forwards finished add / remove operations and pushes the shared state to clients.
/// Exists in every world; only acts where the world simulates.
/// </summary>
public class CardsRequestHandler : ViewSystemBase, IModSystem, IHandleStateUpdates
{
	private const int MaxPerFrame = 16;

	private const int StateNonce = 1;

	private const float StateInterval = 0.5f;

	private readonly Queue<string> _inbox = new Queue<string>();

	private readonly List<string> _outgoing = new List<string>();

	/// <summary>Who asked for each queued add / remove, so the result goes back to them.</summary>
	private static readonly Dictionary<int, string> RunRequesters = new Dictionary<int, string>();

	private static int _doneCounter;

	private EntityQuery _channel;

	private EntityQuery _linked;

	private string _lastState;

	private int _lastView = int.MinValue;

	private float _nextState;

	private bool _forceState;

	/// <summary>Requests handled since start (self-test).</summary>
	internal static int Handled;

	public Type HandleType => typeof(CardsRequestChannel);

	/// <summary>Host: the queued add / remove of <paramref name="id" /> was asked for by another player.</summary>
	internal static bool IsRemoteOperation(int id)
	{
		return RunRequesters.TryGetValue(id, out var sender) && sender != CardsNet.LocalSender;
	}

	public void HandleStateUpdate(ViewIdentifier view_source, IResponseData status)
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards) return;
		// Called while the router updates: only queue here.
		if (status is NameplateView.ResponseData data && !string.IsNullOrEmpty(data.NewName) && _inbox.Count < 256)
		{
			_inbox.Enqueue(data.NewName);
		}
	}

	protected override void Initialise()
	{
		base.Initialise();
		_channel = GetEntityQuery(typeof(SCardsManagerChannel));
		_linked = GetEntityQuery(typeof(SCardsManagerChannel), typeof(CLinkedView));
		CardsManagerController.OperationCompletedRaw += OnOperationCompleted;
	}

	protected override void OnDestroy()
	{
		CardsManagerController.OperationCompletedRaw -= OnOperationCompleted;
		base.OnDestroy();
	}

	private void OnOperationCompleted(int id, bool success, string bilingualMessage)
	{
		if (!CardsNet.Simulates(base.World) || !RunRequesters.TryGetValue(id, out var sender))
		{
			return;
		}
		RunRequesters.Remove(id);
		_forceState = true;
		if (sender == CardsNet.LocalSender)
		{
			return;
		}
		_outgoing.Add(CardsChannelCodec.Encode(new CardsDone
		{
			Seq = CardsNet.LocalSender + ":" + (++_doneCounter),
			Sender = sender,
			Id = id,
			Ok = success,
			Message = bilingualMessage
		}));
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards) return;
		if (!CardsNet.Simulates(base.World))
		{
			return;
		}
		if (_channel.IsEmptyIgnoreFilter)
		{
			Entity entity = base.EntityManager.CreateEntity(typeof(SCardsManagerChannel), typeof(CDoNotPersist), typeof(CPersistThroughSceneChanges));
			base.EntityManager.AddComponentData(entity, new CRequiresView
			{
				Type = CardsNet.ChannelViewType,
				ViewMode = ViewMode.World
			});
			base.EntityManager.AddComponentData(entity, new CPosition(Vector3.zero));
		}
		int handled = 0;
		while (_inbox.Count > 0 && handled++ < MaxPerFrame)
		{
			HandleRequest(_inbox.Dequeue());
		}
		if (_outgoing.Count == 0 && !StateDue())
		{
			return;
		}
		using NativeArray<CLinkedView> views = _linked.ToComponentDataArray<CLinkedView>(Allocator.Temp);
		if (views.Length == 0)
		{
			return;
		}
		ViewIdentifier view = views[0].Identifier;
		foreach (string text in _outgoing)
		{
			SendUpdate(view, new AchievementDistributionView.ViewData
			{
				Achievement = text
			});
		}
		_outgoing.Clear();
		if (view.Identifier != _lastView)
		{
			// A new channel view (scene change, new game): players need the state again. Single player has nobody to tell.
			_lastView = view.Identifier;
			_forceState |= Session.NetworkedPlayState == NetworkedPlayState.Host;
		}
		PushState(view);
	}

	/// <summary>State is only pushed when other players can be connected (hosting a networked game) or when asked.</summary>
	private bool StateDue()
	{
		return _forceState || (Session.NetworkedPlayState == NetworkedPlayState.Host && UnityEngine.Time.realtimeSinceStartup >= _nextState);
	}

	private void PushState(ViewIdentifier view)
	{
		if (!StateDue())
		{
			return;
		}
		bool forced = _forceState;
		_forceState = false;
		_nextState = UnityEngine.Time.realtimeSinceStartup + StateInterval;
		if (!forced && Session.NetworkedPlayState != NetworkedPlayState.Host)
		{
			return;
		}
		string text;
		try
		{
			text = CardsChannelCodec.Encode(CardsNet.BuildHostState());
		}
		catch (Exception ex)
		{
			CardsModule.LogWarning("Could not build the shared cards state: " + ex.Message);
			return;
		}
		if (!forced && text == _lastState)
		{
			return;
		}
		_lastState = text;
		SendUpdate(view, new AchievementDistributionView.ViewData
		{
			Achievement = text
		}, MessageType.ViewUpdate, StateNonce);
	}

	private void HandleRequest(string text)
	{
		if (!CardsChannelCodec.TryDecodeRequest(text, out var request))
		{
			return;
		}
		Handled++;
		CardsResult result = new CardsResult
		{
			RequestId = request.RequestId,
			Sender = request.Sender,
			Op = request.Op
		};
		string invalid = CardsChannelCodec.Validate(request);
		if (invalid != null)
		{
			result.ErrorKey = invalid;
		}
		else
		{
			try
			{
				using (CMText.CaptureBoth())
				{
					Execute(request, result);
				}
			}
			catch (Exception ex)
			{
				result.Ok = false;
				result.ErrorKey = (ex is AggregateException) ? "save.failed.restore" : "";
				result.Message = ex.Message;
				CardsModule.LogWarning("Request " + request.Op + " from " + request.Sender + " failed: " + CMText.Resolve(ex.Message));
			}
		}
		if (request.Op != CardsRequest.OpSync || !result.Ok)
		{
			_outgoing.Add(CardsChannelCodec.Encode(result));
		}
		_forceState = true;
	}

	private void Execute(CardsRequest request, CardsResult result)
	{
		switch (request.Op)
		{
		case CardsRequest.OpEnable:
		case CardsRequest.OpAutoAdd:
		{
			List<Unlock> cards = new List<Unlock>();
			foreach (int id in request.Ids)
			{
				if (UnlockHelpers.TryGetUnlock(id, out var unlock))
				{
					cards.Add(unlock);
				}
			}
			if (cards.Count == 0)
			{
				result.ErrorKey = "net.nocards";
				return;
			}
			result.Changed = CardPreferenceBatch.Set(cards, request.Op == CardsRequest.OpAutoAdd, request.Value);
			CardsModule.BumpSettingsRevision();
			result.Ok = true;
			return;
		}
		case CardsRequest.OpPref:
		{
			SharedPrefs.TryNormalise(request.Key, request.Text, out var value);
			if (CardsModule.PrefManager == null)
			{
				result.ErrorKey = "net.failed";
				return;
			}
			if (request.Key == SharedPrefs.CardGroups)
			{
				SharedPrefs.TryConvert(value, out string s);
				CardsModule.PrefManager.Set(request.Key, s);
			}
			else if (request.Key == SharedPrefs.ValidityCheck)
			{
				SharedPrefs.TryConvert(value, out bool b);
				CardsModule.PrefManager.Set(request.Key, b);
			}
			else
			{
				SharedPrefs.TryConvert(value, out int i);
				CardsModule.PrefManager.Set(request.Key, i);
			}
			CardsModule.NotifyPreferencesChanged();
			result.Ok = true;
			return;
		}
		case CardsRequest.OpReset:
			CardsModule.ResetCardSettings();
			result.Ok = true;
			return;
		case CardsRequest.OpRunAdd:
		case CardsRequest.OpRunRemove:
		{
			int id = request.Ids[0];
			string message;
			bool ok = (request.Op == CardsRequest.OpRunAdd) ? CardsManagerController.AddProgressionUnlock(id, out message) : CardsManagerController.RemoveProgressionUnlock(id, out message);
			result.Ok = ok;
			result.Message = message;
			if (ok)
			{
				OperationLog.PendingIds.Add(id);
				RunRequesters[id] = request.Sender;
			}
			return;
		}
		case CardsRequest.OpSync:
			result.Ok = true;
			return;
		case CardsRequest.OpPickReroll:
		{
			// The reason travels as a QolText key in Message (CardPickOverlay localises it).
			global::PlateUpQoL.Cards.Pick.CardPickHost host = base.World.GetExistingSystem<global::PlateUpQoL.Cards.Pick.CardPickHost>();
			string error = (host == null) ? global::PlateUpQoL.Cards.Pick.CardPickRules.ReasonNone : host.Execute(request.Ids[0], request.Ids[1]);
			result.Ok = error == null;
			result.Message = error ?? "";
			return;
		}
		}
		result.ErrorKey = "net.invalid";
	}
}
