using System;
using System.Collections.Generic;
using System.Reflection;
using PlateUpQoL.Picker.FreeBuy;
using PlateUpQoL.Picker.Logic;
using Controllers;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using Platforms;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker.Net;

/// <summary>
/// Client -> host request channel (see the README). A singleton entity on the host gets a view on every player's
/// machine. A player's view sends requests as a vanilla NameplateView.ResponseData (so the game's network
/// serializer knows the type), routed by HandleType to <see cref="PickerRequestHandler" />; the host answers with
/// a vanilla AchievementDistributionView.ViewData. The payload is a <see cref="ChannelCodec" /> string.
/// Every player needs the same version of this mod.
/// </summary>
public sealed class PickerRequestChannel
{
}

public struct SPickerChannel : IComponentData, IModComponent
{
}

public static class PickerNet
{
	public const string Key = global::PlateUpQoL.Core.Net.QolChannels.PickerKey;

	public static readonly ViewType ChannelViewType = (ViewType)global::PlateUpQoL.Core.Net.QolChannels.Picker;

	/// <summary>See <see cref="global::PlateUpQoL.Core.Net.QolChannels.StableId" />.</summary>
	public static int StableId(string s)
	{
		return global::PlateUpQoL.Core.Net.QolChannels.StableId(s);
	}

	/// <summary>Only server-mode worlds (host or single player) run the simulation and have a PlayerManager.</summary>
	public static bool Simulates(World world)
	{
		return world != null && world.IsCreated && world.GetExistingSystem<PlayerManager>() != null;
	}

	/// <summary>This machine joined someone else's game: spawning has to be requested from the host.</summary>
	public static bool IsClient => Session.NetworkedPlayState == NetworkedPlayState.Client;

	/// <summary>Lets Type.GetType resolve this mod's types by assembly-qualified name (the mod assembly is loaded from bytes).</summary>
	public static void InstallAssemblyResolve()
	{
		global::PlateUpQoL.Core.Net.AssemblyResolve.Install();
	}

	private static int _counter;

	public static string NewRequestId()
	{
		return InputSourceIdentifier.Identifier.Value + ":" + (++_counter) + ":" + UnityEngine.Random.Range(0, int.MaxValue);
	}
}

/// <summary>Host: keeps the channel entity alive (it survives scene changes and is never saved).</summary>
public class EnsurePickerChannel : GenericSystemBase, IModSystem
{
	private EntityQuery _channel;

	protected override void Initialise()
	{
		base.Initialise();
		_channel = GetEntityQuery(typeof(SPickerChannel));
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Picker) return;
		if (!PickerNet.Simulates(base.World) || !_channel.IsEmptyIgnoreFilter)
		{
			return;
		}
		Entity entity = base.EntityManager.CreateEntity(typeof(SPickerChannel), typeof(CDoNotPersist), typeof(CPersistThroughSceneChanges));
		base.EntityManager.AddComponentData(entity, new CRequiresView
		{
			Type = PickerNet.ChannelViewType,
			ViewMode = ViewMode.World
		});
		base.EntityManager.AddComponentData(entity, new CPosition(Vector3.zero));
	}
}

/// <summary>Everyone: the prefab for the channel's custom ViewType.</summary>
[HarmonyPatch(typeof(LocalViewRouter), "GetPrefab")]
internal static class PickerChannelPrefabPatch
{
	private static GameObject _prefab;

	[HarmonyPrefix]
	[global::PlateUpQoL.Core.QolGateExempt("Network compat: only supplies the prefab for this mod's own channel ViewType (vanilla has none for it); no-op for every vanilla ViewType.")]
	private static bool Prefix(ViewType view_type, ref GameObject __result)
	{
		if (view_type != PickerNet.ChannelViewType)
		{
			return true;
		}
		if (_prefab == null)
		{
			_prefab = new GameObject("DorysAppliancePickerChannel (template)");
			_prefab.AddComponent<PickerChannelView>();
			UnityEngine.Object.DontDestroyOnLoad(_prefab);
		}
		__result = _prefab;
		return false;
	}
}

/// <summary>Everyone (host included): the local end of the channel.</summary>
public class PickerChannelView : ResponsiveObjectView<AchievementDistributionView.ViewData, NameplateView.ResponseData>
{
	public static PickerChannelView Current;

	/// <summary>Raised for every decoded host reply (also replays); the receiver filters by RequestId.</summary>
	public static event Action<PickerResult> ResultReceived;

	private static readonly Queue<string> Outbox = new Queue<string>();

	private bool _initialised;

	private int _lastNotice;

	/// <summary>Routes our requests to PickerRequestHandler instead of the vanilla nameplate handler.</summary>
	public override Type ResponseType => typeof(PickerRequestChannel);

	public static bool IsAvailable => Current != null;

	public static bool Send(PickerRequest request)
	{
		if (Current == null || Outbox.Count > 64)
		{
			return false;
		}
		Outbox.Enqueue(ChannelCodec.Encode(request));
		return true;
	}

	public override void Initialise()
	{
		base.Initialise();
		_initialised = true;
		SetCurrent(this);
		// A player who joins someone else's game fetches the host's starting loadout.
		StartingLoadout.RequestSync();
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

	/// <summary>
	/// Requests queued for one channel never leak into the next (a new game, a reconnect): the outbox is
	/// emptied whenever the current channel changes.
	/// </summary>
	private static void SetCurrent(PickerChannelView view)
	{
		if (Current != view)
		{
			Outbox.Clear();
		}
		Current = view;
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
		if (!string.IsNullOrEmpty(data.Achievement) && ChannelCodec.TryDecodeResult(data.Achievement, out var result))
		{
			if (result.HasNotice)
			{
				OnNotice(result);
			}
			ResultReceived?.Invoke(result);
		}
	}

	/// <summary>
	/// Another player's machine: the host spawned something, show the toast. The host shows its own toasts directly.
	/// A notice seen before (repeated broadcast) is ignored. The host always follows its notices with a plain result,
	/// so the update the view replays to a joining player is never a notice.
	/// </summary>
	private void OnNotice(PickerResult notice)
	{
		if (!PickerNet.IsClient)
		{
			return;
		}
		bool seen = notice.NoticeSeq != 0 && notice.NoticeSeq <= _lastNotice;
		_lastNotice = Math.Max(_lastNotice, notice.NoticeSeq);
		if (seen)
		{
			return;
		}
		try
		{
			SpawnService.ShowToast(notice.NoticeId, Math.Max(1, notice.NoticeCount), (Placement)notice.NoticePlace, notice.PlayerId);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[Dory's Appliance Picker] Spawn notice failed: " + ex.Message);
		}
	}
}

/// <summary>Host: receives requests, executes them (spawns go to the front door, see SpawnPlacer), answers and broadcasts spawn notices.</summary>
public class PickerRequestHandler : ViewSystemBase, IModSystem, IHandleStateUpdates
{
	private const int MaxPerFrame = 16;

	private readonly Queue<string> _inbox = new Queue<string>();

	private EntityQuery _channel;

	private EntityQuery _players;

	private EntityQuery _appliances;

	private EntityQuery _money;

	/// <summary>Requests handled since start (self-test).</summary>
	public static int Handled;

	public Type HandleType => typeof(PickerRequestChannel);

	public void HandleStateUpdate(ViewIdentifier view_source, IResponseData status)
	{
		if (!global::PlateUpQoL.Core.QolGate.Picker) return;
		if (status is NameplateView.ResponseData data && !string.IsNullOrEmpty(data.NewName) && _inbox.Count < 256)
		{
			_inbox.Enqueue(data.NewName);
		}
	}

	protected override void Initialise()
	{
		base.Initialise();
		_channel = GetEntityQuery(typeof(SPickerChannel), typeof(CLinkedView));
		_players = GetEntityQuery(typeof(CPlayer), typeof(CPosition));
		_appliances = GetEntityQuery(typeof(CAppliance), typeof(CPosition));
		_money = GetEntityQuery(typeof(SMoney));
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Picker) return;
		if (StartingLoadout.TakeBroadcast())
		{
			Reply(new PickerResult
			{
				RequestId = "",
				Ok = true,
				HasLoadout = true,
				Loadout = StartingLoadout.Local.Encode()
			});
		}
		PickerResult nightShop = FreeBuyNet.TakeBroadcast();
		if (nightShop != null)
		{
			Reply(nightShop);
		}
		int handled = 0;
		while (_inbox.Count > 0 && handled++ < MaxPerFrame)
		{
			string text = _inbox.Dequeue();
			if (!ChannelCodec.TryDecodeRequest(text, out var request))
			{
				continue;
			}
			PickerResult result = new PickerResult
			{
				RequestId = request.RequestId,
				PlayerId = request.PlayerId
			};
			try
			{
				if (PickerRequest.IsLoadoutOp(request.Op))
				{
					result.Loadout = StartingLoadout.HostExecute(request);
					result.HasLoadout = true;
				}
				else if (FreeBuyOps.IsOp(request.Op))
				{
					// The night shop: the reply carries the shared state (see FreeBuyNet).
					result.Message = FreeBuyNet.HostExecute(request);
				}
				else
				{
					result.Message = Execute(request);
				}
				result.Ok = true;
			}
			catch (Exception ex)
			{
				result.Ok = false;
				result.Message = ex.Message;
				Debug.LogWarning("[Dory's Appliance Picker] Request " + request.Op + " from player " + request.PlayerId + " failed: " + ex.Message);
			}
			Handled++;
			Reply(result);
		}
		// Spawn notices (this frame's spawns, the host's own included): every other player shows the toast too. They
		// stay queued while there is no channel view (scene change), so none is lost.
		if (HasView())
		{
			int notices = 0;
			while (notices < MaxPerFrame && SpawnService.TakeNotice(out var notice))
			{
				Reply(notice);
				notices++;
			}
			if (notices > 0)
			{
				// The view keeps the last update and replays it to a player who joins later: make that last update
				// a plain result, so a joining player never gets an old notice (and needs no "replay" guess).
				Reply(new PickerResult
				{
					RequestId = "",
					Ok = true
				});
			}
		}
	}

	private bool HasView()
	{
		using NativeArray<CLinkedView> views = _channel.ToComponentDataArray<CLinkedView>(Allocator.Temp);
		return views.Length > 0;
	}

	private string Execute(PickerRequest request)
	{
		Vector3 position = PlayerPosition(request.PlayerId, new Vector3(request.X, request.Y, request.Z));
		switch (request.Op)
		{
		case PickerRequest.OpSpawn:
		case PickerRequest.OpDecor:
			return SpawnService.ExecuteSpawn(base.World, request.Id, position, request.Paid, request.Count, request.PlayerId);
		case PickerRequest.OpTrash:
		{
			int removed = TrashZoneSystem.DeleteInZone(base.EntityManager, _appliances, _money, new Vector3(request.X, request.Y, request.Z), request.Size, request.Refund, out var refund);
			return removed + ":" + refund;
		}
		default:
			throw new InvalidOperationException("unknown request " + request.Op);
		}
	}

	private Vector3 PlayerPosition(int playerId, Vector3 fallback)
	{
		using (NativeArray<Entity> players = _players.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity player in players)
			{
				if (base.EntityManager.GetComponentData<CPlayer>(player).ID == playerId)
				{
					return base.EntityManager.GetComponentData<CPosition>(player).Position;
				}
			}
		}
		return fallback;
	}

	private void Reply(PickerResult result)
	{
		using (NativeArray<CLinkedView> views = _channel.ToComponentDataArray<CLinkedView>(Allocator.Temp))
		{
			if (views.Length > 0)
			{
				SendUpdate(views[0].Identifier, new AchievementDistributionView.ViewData
				{
					Achievement = ChannelCodec.Encode(result)
				});
			}
		}
	}
}
