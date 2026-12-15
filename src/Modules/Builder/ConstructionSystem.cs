using System;
using System.Collections.Generic;
using System.IO;
using Kitchen;
using Kitchen.Layouts;
using System.Linq;
using KitchenMods;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Builder;

/// <summary>A layout change waiting to be applied by the host.</summary>
public sealed class ConstructionJob
{
	public LayoutBlueprint Layout;

	/// <summary>Charge construction costs (host setting at request time).</summary>
	public bool Paid;

	/// <summary>"Undo all": restore the night's original layout and refund tonight's spending.</summary>
	public bool UndoAll;

	/// <summary>Automatic room repair of old saves; not a player change.</summary>
	public bool Silent;

	/// <summary>WP09: no FreeBuildBackups file (a new restaurant's extra ground: nothing the player made is replaced).</summary>
	public bool NoBackup;

	/// <summary>Channel request to answer when the job finishes (null for local jobs).</summary>
	public NetRequest Request;

	/// <summary>WP16: called when the job finished (true) or failed (false + the error key); for host-side callers such as the sushi belt.</summary>
	public Action<bool, string> OnDone;

	/// <summary>
	/// WP16: a side change that is not an F8 step (e.g. the doors a sushi belt crosses becoming hatches): when set, the job keeps
	/// the player's undo targets and applies this same change to them ("undo" / "undo all" then restore the player's own edits
	/// and keep the side change) instead of making the pre-job layout the new undo target.
	/// </summary>
	public Action<LayoutBlueprint> CarryOver;
}

/// <summary>
/// Host-only authority for layout changes. Runs in the restaurant world only (RestaurantSystem),
/// applies queued jobs, keeps the night's original layout for "Undo all" and pushes its state
/// (ready, costs, balance, …) to every player through <see cref="NetChannel"/>.
/// </summary>
public class ConstructionSystem : RestaurantSystem, IModSystem
{
	public static ConstructionSystem Current;

	/// <summary>
	/// WP16: other modules may refuse a layout change (before, next) with a UiText key, e.g. a door on an edge a sushi belt crosses
	/// ("why.sushiCrossing"). Checked on the host for every job; null = allowed. Exceptions count as allowed.
	/// </summary>
	public static Func<LayoutBlueprint, LayoutBlueprint, string> LayoutGuard;

	public LayoutBlueprint Snapshot;

	public ConstructionJob Pending;

	public bool Ready;

	public int Revision;

	public string Status = "srv.enterRestaurant";

	/// <summary>Layout before the first FreeBuild change of this night (target of "Undo all").</summary>
	public LayoutBlueprint Origin;

	/// <summary>Coins charged for FreeBuild changes this night (refunded by "Undo all").</summary>
	public int SpentTonight;

	private Entity LayoutEntity;

	private Entity OriginLayout;

	private EntityQuery PlayersQuery;

	private float LastRead;

	private bool? LastReady;

	private bool WasNight;

	private LayoutBlueprint Undo;

	private Entity AutoChecked;

	private GameObject Geometry;

	private float LastPush = -100f;

	private float LastFullRead = -100f;

	private int SnapshotFingerprint;

	private LayoutBlueprint DigestOf;

	private string DigestCache = "";

	private string LastPushed;

	public int? Balance => ConstructionCosts.Balance(base.EntityManager);

	public bool Busy => Pending != null;

	public bool CanUndo => Undo != null;

	public bool CanUndoAll => Origin != null;

	public int UndoCost
	{
		get
		{
			if (!ConstructionCosts.Enabled)
			{
				return 0;
			}
			return ConstructionCosts.Quote(Snapshot, Undo);
		}
	}

	protected override void Initialise()
	{
		base.Initialise();
		PlayersQuery = GetEntityQuery(typeof(CPlayer));
		Current = this;
		Debug.Log("[FreeBuild] ConstructionSystem initialised");
	}

	protected override void OnStopRunning()
	{
		Ready = false;
		Fail("srv.nightOnly");
		PushState(force: true);
		base.OnStopRunning();
	}

	protected override void OnDestroy()
	{
		Ready = false;
		Fail("srv.nightOnly");
		if (Current == this)
		{
			Current = null;
		}
		base.OnDestroy();
	}

	private void Fail(string reason)
	{
		ConstructionJob job = Pending;
		Pending = null;
		job?.Request?.Reply(ok: false, null, reason);
	}

	/// <summary>
	/// WP16: applies a job at once on the host (inside the caller's update), e.g. the doors a sushi belt crosses becoming hatches in
	/// the same apply as the belt. Returns null when applied, else the error (a UiText key or message).
	/// </summary>
	public string ApplyNow(ConstructionJob job)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder || !Ready)
		{
			return "srv.nightOnly";
		}
		if (Pending != null)
		{
			return "srv.applying";
		}
		string error = "srv.notApplied";
		Action<bool, string> done = job.OnDone;
		job.OnDone = delegate(bool ok, string why)
		{
			error = ok ? null : (why ?? "srv.notApplied");
			done?.Invoke(ok, why);
		};
		Process(job);
		return error;
	}

	/// <summary>Queues a job. Returns an error message (a UiText key, see UiText.Message) or null.</summary>
	public string Enqueue(ConstructionJob job)
	{
		if (!Ready)
		{
			return "srv.nightOnly";
		}
		if (Pending != null)
		{
			return "srv.applying";
		}
		Pending = job;
		return null;
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		Current = this;
		bool night = HasSingleton<SIsNightTime>();
		Ready = NetworkRole.IsHost && night && RequireEntity<SLayout>(out LayoutEntity) && PlayersQuery.CalculateEntityCount() > 0;
		if ((night && !WasNight) || (Ready && OriginLayout != LayoutEntity))
		{
			Origin = null;
			SpentTonight = 0;
			OriginLayout = LayoutEntity;
		}
		WasNight = night;
		if (LastReady != Ready)
		{
			Debug.Log("[FreeBuild] Construction available=" + Ready + "; night=" + night + "; players=" + PlayersQuery.CalculateEntityCount());
			LastReady = Ready;
		}
		if (!Ready)
		{
			Fail("srv.nightOnly");
			PushState(force: false);
			return;
		}
		// A new restaurant waiting for its extra ground waits for its layout view too (the job needs it), at most StartPadding.ViewWaitSeconds.
		// It also waits until exactly one view shows the layout: during the scene change a second one exists for a moment.
		if (Pending == null && AutoChecked != LayoutEntity && !(StartPadding.Wants(LayoutEntity) && (LayoutViews.FindRestaurant() == null || LayoutViews.CountMatching(Read()) != 1)))
		{
			AutoChecked = LayoutEntity;
			LayoutBlueprint current = Read();
			bool stale = RoomPartition.Normalize(current);
			// WP09 (design §I3): a brand-new restaurant gets the F1 extra ground once, on its first night (like pressing + in F8).
			bool padded = StartPadding.TryPad(LayoutEntity, current);
			if (stale || padded)
			{
				Pending = new ConstructionJob
				{
					Layout = current,
					Silent = true,
					NoBackup = !stale
				};
				Debug.Log("[FreeBuild] " + (stale ? "Existing layout has stale rooms; re-deriving rooms from enclosed areas" : "") + (padded ? " New restaurant: extra ground " + Shape.LotOf(current) : ""));
			}
		}
		if (Pending != null)
		{
			ConstructionJob job = Pending;
			Pending = null;
			Process(job);
		}
		if (UnityEngine.Time.unscaledTime - LastRead > 0.5f || Snapshot == null)
		{
			// Cheap fingerprint of the layout buffers first; the full read (and the digest pushed to
			// players) is only rebuilt when the layout actually changed, or every 10 s as a fallback.
			float now = UnityEngine.Time.unscaledTime;
			LastRead = now;
			int fingerprint = Fingerprint();
			if (Snapshot == null || fingerprint != SnapshotFingerprint || now - LastFullRead > 10f)
			{
				Snapshot = Read();
				SnapshotFingerprint = fingerprint;
				LastFullRead = now;
			}
		}
		PushState(force: false);
	}

	private void Process(ConstructionJob job)
	{
		LayoutBlueprint before = Read();
		LayoutBlueprint next = job.Layout;
		bool changed = false;
		int cost = 0;
		int refund = 0;
		try
		{
			Editing.Validate(next);
			string shapeProblem = ValidateShape(before, next);
			if (shapeProblem != null)
			{
				throw new InvalidOperationException(shapeProblem);
			}
			string guard = null;
			try
			{
				guard = LayoutGuard?.Invoke(before, next);
			}
			catch (Exception guardEx)
			{
				Debug.LogWarning("[FreeBuild] Layout guard failed: " + guardEx.Message);
			}
			if (guard != null)
			{
				throw new InvalidOperationException(guard);
			}
			LayoutView view = LayoutViews.Find(before, UnityEngine.Object.FindObjectsOfType<LayoutView>());
			if (view == null)
			{
				throw new InvalidOperationException("srv.loading");
			}
			if (!job.NoBackup)
			{
				WriteBackup(before);
			}
			cost = (job.Paid && !job.UndoAll) ? ConstructionCosts.Quote(before, next) : 0;
			RoomPartition.Normalize(next, out Dictionary<int, int> merges);
			Editing.Validate(next);
			ConstructionCosts.Commit(base.EntityManager, cost, delegate
			{
				changed = true;
				Apply(next, view, merges);
				Snapshot = Read();
			});
			if (job.UndoAll)
			{
				refund = SpentTonight;
				ConstructionCosts.Refund(base.EntityManager, refund);
				SpentTonight = 0;
				Origin = null;
			}
			else if (!job.Silent)
			{
				if (Origin == null)
				{
					Origin = before;
				}
				SpentTonight += cost;
			}
			if (job.CarryOver != null)
			{
				CarryOverHistory(job.CarryOver);
			}
			else
			{
				Undo = before;
			}
			Revision++;
			Status = (job.UndoAll ? "srv.undoneAll" : "srv.applied");
			Debug.Log("[FreeBuild] Applied layout; tile and navigation data rebuilt; cost=" + cost + "; refund=" + refund + (job.UndoAll ? "; undo all" : ""));
			job.Request?.Reply(ok: true, JsonUtility.ToJson(new ApplyResult
			{
				Revision = Revision,
				Cost = cost,
				Refund = refund
			}));
			job.OnDone?.Invoke(true, null);
		}
		catch (Exception ex)
		{
			// The error is a UiText key: read it before anything logs the exception (batch test: the message came back as
			// "[PlateUp!] why.sushiCrossing" after Debug.LogException), and drop a "[...] " log prefix if one is there anyway.
			string why = ErrorKey(ex.Message);
			if (changed)
			{
				try
				{
					LayoutView layoutView = LayoutViews.Find(before, UnityEngine.Object.FindObjectsOfType<LayoutView>()) ?? LayoutViews.FindRestaurant();
					if (layoutView != null)
					{
						Apply(before, layoutView);
					}
				}
				catch (Exception exception)
				{
					Debug.LogException(exception);
				}
			}
			Status = UiText.Msg("srv.notApplied", why);
			Debug.LogException(ex);
			job.Request?.Reply(ok: false, null, why);
			job.OnDone?.Invoke(false, why);
		}
		PushState(force: true);
	}

	/// <summary>The message of a refused job without a leading "[tag] " log prefix.</summary>
	internal static string ErrorKey(string message)
	{
		string m = message ?? "srv.notApplied";
		while (m.StartsWith("[", StringComparison.Ordinal))
		{
			int close = m.IndexOf(']');
			if (close < 0)
			{
				break;
			}
			m = m.Substring(close + 1).TrimStart();
		}
		return m.Length == 0 ? "srv.notApplied" : m;
	}

	/// <summary>Shape rules with the host's real appliance positions (TileManager occupancy).</summary>
	private string ValidateShape(LayoutBlueprint before, LayoutBlueprint next)
	{
		Func<LayoutPosition, bool> saved = EditContext.Occupied;
		TileManager tiles = base.TileManager;
		EditContext.Occupied = (LayoutPosition p) => tiles != null && tiles.GetPrimaryOccupant(new IntVector3(p.x, 0, p.y)) != default(Entity);
		try
		{
			return Shape.ValidateChange(before, next);
		}
		finally
		{
			EditContext.Occupied = saved;
		}
	}

	/// <summary>Self-test: the game's front door marker (CFrontDoorMarker) of the layout, or null.</summary>
	public Vector3? FrontDoorMarker()
	{
		if (LayoutEntity == default(Entity) || !base.EntityManager.HasComponent<CFrontDoorMarker>(LayoutEntity))
		{
			return null;
		}
		return base.EntityManager.GetComponentData<CFrontDoorMarker>(LayoutEntity).Location;
	}

	/// <summary>Self-test: the layout's CBounds (camera/player bounds), or null.</summary>
	public Bounds? LayoutBounds()
	{
		if (LayoutEntity == default(Entity) || !base.EntityManager.HasComponent<CBounds>(LayoutEntity))
		{
			return null;
		}
		return base.EntityManager.GetComponentData<CBounds>(LayoutEntity).Bounds;
	}

	/// <summary>Self-test: number of camera bound markers sitting on the corners derived from <paramref name="b"/>.</summary>
	public int BoundMarkersAt(Bounds b) => ShapeEffects.CountBoundMarkers(base.EntityManager, b);

	/// <summary>WP16: applies a side change to the undo targets (each on its own; a target it does not fit stays as it was).</summary>
	private void CarryOverHistory(Action<LayoutBlueprint> change)
	{
		foreach (LayoutBlueprint target in new[] { Undo, Origin })
		{
			if (target == null)
			{
				continue;
			}
			try
			{
				change(target);
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[FreeBuild] Undo target not updated: " + ex.Message);
			}
		}
	}

	public LayoutBlueprint Read()
	{
		LayoutBlueprint layoutBlueprint = new LayoutBlueprint();
		layoutBlueprint.FromEntity(base.EntityManager, LayoutEntity);
		return layoutBlueprint;
	}

	/// <summary>Kept for compatibility: queues the previous layout (one level).</summary>
	public void UndoLast()
	{
		if (Ready && Pending == null && Undo != null)
		{
			Pending = new ConstructionJob
			{
				Layout = new LayoutBlueprint(Undo),
				Paid = ConstructionCosts.Enabled
			};
		}
	}

	public HostState BuildState()
	{
		int? balance = Ready ? Balance : null;
		return new HostState
		{
			Ready = Ready,
			Revision = Revision,
			Costs = ConstructionCosts.Enabled,
			Balance = balance ?? -1,
			CanUndoAll = Ready && CanUndoAll,
			UndoAllRefund = SpentTonight,
			Busy = Busy,
			Digest = Ready ? SnapshotDigest : ""
		};
	}

	/// <summary><see cref="LayoutDigest"/> of <see cref="Snapshot"/>, recomputed only when the snapshot object changes.</summary>
	public string SnapshotDigest
	{
		get
		{
			if (Snapshot == null)
			{
				return "";
			}
			if (!ReferenceEquals(DigestOf, Snapshot))
			{
				DigestOf = Snapshot;
				DigestCache = LayoutDigest.Of(Snapshot);
			}
			return DigestCache;
		}
	}

	/// <summary>Allocation-free hash of the layout entity's tile and feature buffers.</summary>
	private int Fingerprint()
	{
		if (LayoutEntity == default(Entity))
		{
			return 0;
		}
		unchecked
		{
			int h = 17;
			if (base.EntityManager.HasComponent<CLayoutRoomTile>(LayoutEntity))
			{
				DynamicBuffer<CLayoutRoomTile> tiles = base.EntityManager.GetBuffer<CLayoutRoomTile>(LayoutEntity);
				h = h * 31 + tiles.Length;
				for (int i = 0; i < tiles.Length; i++)
				{
					CLayoutRoomTile t = tiles[i];
					h = h * 31 + t.Position.GetHashCode();
					h = h * 31 + t.RoomID;
					h = h * 31 + (int)t.Type;
				}
			}
			if (base.EntityManager.HasComponent<CLayoutFeature>(LayoutEntity))
			{
				DynamicBuffer<CLayoutFeature> features = base.EntityManager.GetBuffer<CLayoutFeature>(LayoutEntity);
				h = h * 31 + features.Length;
				for (int i = 0; i < features.Length; i++)
				{
					CLayoutFeature f = features[i];
					h = h * 31 + f.Tile1.GetHashCode();
					h = h * 31 + f.Tile2.GetHashCode();
					h = h * 31 + (int)f.Type;
				}
			}
			return h;
		}
	}

	private void PushState(bool force)
	{
		if (!NetChannel.IsAuthority)
		{
			return;
		}
		float now = UnityEngine.Time.realtimeSinceStartup;
		if (!force && now - LastPush < 0.25f)
		{
			return;
		}
		string json = JsonUtility.ToJson(BuildState());
		if (force || json != LastPushed || now - LastPush > 2f)
		{
			LastPushed = json;
			LastPush = now;
			NetChannel.Push(FreeBuildService.StateTopic, json);
		}
	}

	/// <param name="merges">WP09: new room id → dominant old room id of rooms opened into one (their decor follows the dominant room); null = none.</param>
	private void Apply(LayoutBlueprint bp, LayoutView view, IReadOnlyDictionary<int, int> merges = null)
	{
		LayoutBlueprint before = Read();
		LayoutGeometry.Rebuild(bp, view, ref Geometry);
		base.EntityManager.GetBuffer<CLayoutRoomTile>(LayoutEntity).Clear();
		base.EntityManager.GetBuffer<CLayoutFeature>(LayoutEntity).Clear();
		bp.ToEntity(base.EntityManager, LayoutEntity);
		RoomPartition.SyncDecor(base.EntityManager, before, bp, merges);
		RoomPartition.RefreshDecor(view);
		ShapeEffects.AfterApply(base.EntityManager, base.TileManager, before, bp);
		base.TileManager.InvalidateTileCache();
		view.UpdateNavmesh();
		LayoutNetwork.Broadcast(base.EntityManager, LayoutEntity, Read(), base.Router);
	}

	/// <summary>
	/// Layout backup before every applied change (FreeBuildBackups/*.layout), keeping the newest N files
	/// (F1 → Builder → Layout editor → backups kept; 0 = keep all, never delete).
	/// </summary>
	private static void WriteBackup(LayoutBlueprint before)
	{
		int keep = global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.BackupsKeep?.Value ?? 0;
		try
		{
			string dir = Path.Combine(Application.persistentDataPath, "FreeBuildBackups");
			Directory.CreateDirectory(dir);
			File.WriteAllBytes(Path.Combine(dir, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".layout"), new SerialisedLayoutBlueprint(before).Data);
			string[] files = Directory.GetFiles(dir, "*.layout");
			Array.Sort(files, StringComparer.Ordinal);
			for (int i = 0; keep > 0 && i < files.Length - keep; i++)
			{
				File.Delete(files[i]);
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/Builder] Layout backup failed: " + ex.Message);
		}
	}
}

[Serializable]
public class ApplyResult
{
	public int Revision;

	public int Cost;

	public int Refund;
}
