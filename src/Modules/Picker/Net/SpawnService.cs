using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Picker.Logic;
using Kitchen;
using KitchenData;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker.Net;

/// <summary>
/// One entry point for spawning, used by the F6 window, the pause menu and the self-test.
/// Host and single player spawn directly, one item per free tile at the front door (then inside, see SpawnPlacer),
/// with a toast for every player; a client sends a request to the host.
/// </summary>
public static class SpawnService
{
	public enum Outcome
	{
		Spawned,
		Requested,
		NoChannel,
		Failed
	}

	private sealed class Pending
	{
		public string Name;

		public bool Paid;

		public int Price;

		public float Time;
	}

	private static readonly Dictionary<string, Pending> _pending = new Dictionary<string, Pending>();

	private static bool _subscribed;

	/// <summary>A host answer to one of this player's requests: (ok, message for the status line).</summary>
	public static event Action<bool, string> RequestFinished;

	/// <summary>Where the last host-side spawn put its items (self-test).</summary>
	internal static List<SpawnPlacer.Spot> LastSpots { get; private set; } = new List<SpawnPlacer.Spot>();

	/// <summary>Entities the last host-side spawn created (self-test cleanup).</summary>
	internal static List<Entity> LastEntities { get; private set; } = new List<Entity>();

	/// <summary>Spawn notices for the other players, each with the (unscaled) time it is due to be shown.</summary>
	private static readonly Queue<(float due, PickerResult notice)> _notices = new Queue<(float due, PickerResult notice)>();

	/// <summary>A notice that could not be sent this long after it was due (no channel) is dropped, not replayed later.</summary>
	private const float NoticeExpiry = 10f;

	private static int _noticeSeq;

	/// <summary>
	/// Spawns a blueprint (appliance) or a wallpaper / floor roll (decor). The host places it at the front door
	/// (see <see cref="SpawnPlacer" />); a client sends a request to the host.
	/// </summary>
	public static Outcome Spawn(PickerEntry entry, bool originalPrice, out string error)
	{
		return Spawn(entry, originalPrice, 1, out error);
	}

	/// <summary><paramref name="count" /> copies at once, each on its own tile (one toast per kind of place).</summary>
	public static Outcome Spawn(PickerEntry entry, bool originalPrice, int count, out string error)
	{
		error = "";
		count = Mathf.Clamp(count, 1, 100);
		if (PickerNet.IsClient)
		{
			EnsureSubscribed();
			PickerRequest request = new PickerRequest
			{
				Op = entry.IsDecor ? PickerRequest.OpDecor : PickerRequest.OpSpawn,
				RequestId = PickerNet.NewRequestId(),
				PlayerId = PlayerUpdatePatch.LocalPlayerId,
				Id = entry.Id,
				Paid = originalPrice,
				X = PlayerUpdatePatch.LocalPlayerPosition.x,
				Y = PlayerUpdatePatch.LocalPlayerPosition.y,
				Z = PlayerUpdatePatch.LocalPlayerPosition.z,
				Count = count
			};
			if (!PickerChannelView.Send(request))
			{
				return Outcome.NoChannel;
			}
			Forget();
			_pending[request.RequestId] = new Pending
			{
				Name = ApplianceRegistry.GetDisplayName(entry),
				Paid = originalPrice && !entry.IsDecor,
				Price = (entry.Appliance != null) ? entry.Appliance.PurchaseCost : 0,
				Time = UnityEngine.Time.unscaledTime
			};
			return Outcome.Requested;
		}
		try
		{
			World world = World.DefaultGameObjectInjectionWorld;
			if (world == null || !world.IsCreated)
			{
				throw new InvalidOperationException("no game world");
			}
			ExecuteSpawn(world, entry.Id, PlayerUpdatePatch.LocalPlayerPosition, originalPrice, count, PlayerUpdatePatch.LocalPlayerId);
			return Outcome.Spawned;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			Debug.LogError("[Dory's Appliance Picker] Failed to spawn " + ApplianceRegistry.GetDisplayName(entry) + ": " + ex);
			return Outcome.Failed;
		}
	}

	/// <summary>Sends a trash-zone deletion to the host (clients only; the host deletes locally).</summary>
	public static Outcome RequestTrash(Vector3 corner, float size, bool refund)
	{
		EnsureSubscribed();
		PickerRequest request = new PickerRequest
		{
			Op = PickerRequest.OpTrash,
			RequestId = PickerNet.NewRequestId(),
			PlayerId = PlayerUpdatePatch.LocalPlayerId,
			X = corner.x,
			Y = corner.y,
			Z = corner.z,
			Size = size,
			Refund = refund
		};
		if (!PickerChannelView.Send(request))
		{
			return Outcome.NoChannel;
		}
		_pending[request.RequestId] = new Pending
		{
			Name = "",
			Time = UnityEngine.Time.unscaledTime
		};
		return Outcome.Requested;
	}

	/// <summary>
	/// Host side of every spawn (own F6 / pause menu, other players' requests): <paramref name="count" /> blueprint
	/// letters or decor rolls, one per free tile at the front door (then inside, see <see cref="SpawnPlacer" />), a
	/// toast here and a notice for every other player. <paramref name="near" /> is the requesting player's position,
	/// used only where there is no restaurant door (HQ); <paramref name="requester" /> is that player's ID (the toast
	/// says "next to you" only on their screen).
	/// </summary>
	public static string ExecuteSpawn(World world, int id, Vector3 near, bool paid, int count = 1, int requester = 0)
	{
		if (!ApplianceRegistry.IsReady)
		{
			ApplianceRegistry.Build();
		}
		PickerEntry entry = ApplianceRegistry.GetEntry(id);
		if (entry == null)
		{
			throw new InvalidOperationException("not spawnable: " + id);
		}
		count = Mathf.Clamp(count, 1, 100);
		EntityManager em = world.EntityManager;
		List<SpawnPlacer.Spot> spots = Place(world, count, near);
		List<Entity> created = new List<Entity>(spots.Count);
		foreach (SpawnPlacer.Spot spot in spots)
		{
			if (entry.Appliance != null)
			{
				created.Add(PostHelpers.CreateBlueprintLetter(em, spot.Position, entry.Appliance.ID, paid ? 1f : 0f, paid ? entry.Appliance.PurchaseCost : 0));
			}
			else
			{
				created.Add(SpawnDecor(em, entry.Decor, spot.Position));
			}
		}
		LastSpots = spots;
		LastEntities = created;
		Announce(id, spots.Select((SpawnPlacer.Spot s) => s.Kind), requester);
		return id + ":" + string.Join(",", PlacementPlanner.Summarise(spots.Select((SpawnPlacer.Spot s) => s.Kind)).Select(((Placement kind, int count) p) => p.kind.ToString().ToLowerInvariant() + "x" + p.count).ToArray());
	}

	/// <summary>Free tiles from the host's placer; without one (should not happen) the old behaviour: the player's tile.</summary>
	internal static List<SpawnPlacer.Spot> Place(World world, int count, Vector3 near, bool keepBookingDeskTile = false)
	{
		SpawnPlacer placer = SpawnPlacer.For(world);
		if (placer != null)
		{
			try
			{
				return placer.Plan(count, near, keepBookingDeskTile);
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[Dory's Appliance Picker] No free tile found (" + ex.Message + "), spawning at the player");
			}
		}
		List<SpawnPlacer.Spot> spots = new List<SpawnPlacer.Spot>();
		for (int i = 0; i < count; i++)
		{
			spots.Add(new SpawnPlacer.Spot
			{
				Position = near,
				Kind = Placement.Player
			});
		}
		return spots;
	}

	/// <summary>
	/// Host: a toast for the local player and a notice for everyone else (sent by the request handler), one per kind
	/// of place (e.g. "Hob ×8 (at the door)" and "Hob ×4 (inside)"). With a <paramref name="delay" /> (a new run
	/// fading in) the notices are held back just as long, so every player sees the toast at the same time.
	/// <paramref name="requester" /> is the player the items were placed next to (HQ), 0 for nobody in particular.
	/// </summary>
	internal static void Announce(int id, IEnumerable<Placement> kinds, int requester = 0, float delay = 0f)
	{
		float due = UnityEngine.Time.unscaledTime + Mathf.Max(0f, delay);
		foreach ((Placement kind, int count) in PlacementPlanner.Summarise(kinds))
		{
			ShowToast(id, count, kind, requester, delay);
			if (_notices.Count < 64)
			{
				_notices.Enqueue((due, new PickerResult
				{
					RequestId = "",
					PlayerId = requester,
					Ok = true,
					HasNotice = true,
					NoticeId = id,
					NoticeCount = count,
					NoticePlace = (int)kind,
					NoticeSeq = ++_noticeSeq
				}));
			}
		}
	}

	/// <summary>True when a spawn notice is due to be broadcast (stale ones are dropped).</summary>
	internal static bool HasDueNotice()
	{
		float now = UnityEngine.Time.unscaledTime;
		while (_notices.Count > 0 && now - _notices.Peek().due > NoticeExpiry)
		{
			_notices.Dequeue();
		}
		return _notices.Count > 0 && _notices.Peek().due <= now;
	}

	/// <summary>Host: the next spawn notice that is due, if any. Call only when it can be sent (it leaves the queue).</summary>
	internal static bool TakeNotice(out PickerResult notice)
	{
		if (HasDueNotice())
		{
			notice = _notices.Dequeue().notice;
			return true;
		}
		notice = null;
		return false;
	}

	/// <summary>
	/// Shows the toast for a spawn in this player's language. Near a player (HQ): "next to you" for the player who
	/// asked (or when nobody did), "next to &lt;name&gt;" for everyone else.
	/// </summary>
	internal static void ShowToast(int id, int count, Placement kind, int requester = 0, float delay = 0f)
	{
		if (!(global::PlateUpQoL.Core.Settings.Registry.PickerSettings.SpawnToasts?.On ?? true))
		{
			return;
		}
		if (!ApplianceRegistry.IsReady)
		{
			ApplianceRegistry.Build();
		}
		PickerEntry entry = ApplianceRegistry.GetEntry(id);
		string name;
		bool isDecor;
		if (entry != null)
		{
			name = ApplianceRegistry.GetDisplayName(entry);
			isDecor = entry.IsDecor;
		}
		else
		{
			Appliance appliance = ApplianceRegistry.GetAnyByID(id);
			isDecor = appliance == null;
			name = (appliance != null) ? ApplianceRegistry.GetDisplayName(appliance) : ("#" + id);
		}
		string nextTo = null;
		if (kind == Placement.Player && requester != 0 && requester != PlayerUpdatePatch.LocalPlayerId)
		{
			nextTo = PlayerName(requester);
		}
		SpawnToast.Show(SpawnToast.Compose(name, isDecor, count, kind, nextTo), delay);
	}

	/// <summary>The player's name, or "" when unknown (the toast then says "next to another player").</summary>
	private static string PlayerName(int playerId)
	{
		try
		{
			if (Players.Main != null && Players.Main.Has(playerId))
			{
				return Players.Main.Get(playerId).Username ?? "";
			}
		}
		catch (Exception)
		{
		}
		return "";
	}

	/// <summary>Same components as the shop's wallpaper / floor delivery (HandleNewShop.AddDecorationItem), but kept after the day starts.</summary>
	public static Entity SpawnDecor(EntityManager em, Decor decor, Vector3 position)
	{
		Entity entity = em.CreateEntity();
		em.AddComponentData(entity, new CCreateAppliance
		{
			ID = decor.ApplicatorAppliance.ID
		});
		em.AddComponentData(entity, new CPosition(position));
		em.AddComponentData(entity, new CApplyDecor
		{
			ID = decor.ID,
			Type = decor.Type
		});
		em.AddComponentData(entity, new CDrawApplianceUsing
		{
			DrawApplianceID = decor.ID
		});
		return entity;
	}

	private static void EnsureSubscribed()
	{
		if (!_subscribed)
		{
			_subscribed = true;
			PickerChannelView.ResultReceived += OnResult;
		}
	}

	/// <summary>Drops requests the host never answered (e.g. it left), so the table can't grow forever.</summary>
	private static void Forget()
	{
		if (_pending.Count < 32)
		{
			return;
		}
		List<string> old = new List<string>();
		foreach (KeyValuePair<string, Pending> pair in _pending)
		{
			if (UnityEngine.Time.unscaledTime - pair.Value.Time > 60f)
			{
				old.Add(pair.Key);
			}
		}
		foreach (string key in old)
		{
			_pending.Remove(key);
		}
	}

	private static void OnResult(PickerResult result)
	{
		if (!_pending.TryGetValue(result.RequestId, out var pending))
		{
			return;
		}
		_pending.Remove(result.RequestId);
		string message;
		if (!result.Ok)
		{
			message = L10n.F("Host could not spawn {0}: {1}", pending.Name, result.Message);
		}
		else if (pending.Name.Length == 0)
		{
			message = L10n.T("Host cleared the trash zone");
		}
		else
		{
			message = pending.Paid ? L10n.F("Spawned: {0} (price {1})", pending.Name, pending.Price) : L10n.F("Spawned: {0} (free)", pending.Name);
		}
		RequestFinished?.Invoke(result.Ok, message);
	}
}
