using System;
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

	/// <summary>Channel request to answer when the job finishes (null for local jobs).</summary>
	public NetRequest Request;
}

/// <summary>
/// Host-only authority for layout changes. Runs in the restaurant world only (RestaurantSystem),
/// applies queued jobs, keeps the night's original layout for "Undo all" and pushes its state
/// (ready, costs, balance, …) to every player through <see cref="NetChannel"/>.
/// </summary>
public class ConstructionSystem : RestaurantSystem, IModSystem
{
	public static ConstructionSystem Current;

	public LayoutBlueprint Snapshot;

	public ConstructionJob Pending;

	public bool Ready;

	public int Revision;

	public string Status = "Зайди в ресторан между рабочими днями.";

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
		Fail("Стройка доступна хосту между днями. Зайди в ресторан и дождись загрузки.");
		PushState(force: true);
		base.OnStopRunning();
	}

	protected override void OnDestroy()
	{
		Ready = false;
		Fail("Стройка доступна хосту между днями. Зайди в ресторан и дождись загрузки.");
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

	/// <summary>Queues a job. Returns an error message (Russian source text) or null.</summary>
	public string Enqueue(ConstructionJob job)
	{
		if (!Ready)
		{
			return "Стройка доступна хосту между днями. Зайди в ресторан и дождись загрузки.";
		}
		if (Pending != null)
		{
			return "Применяем планировку…";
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
			Fail("Стройка доступна хосту между днями. Зайди в ресторан и дождись загрузки.");
			PushState(force: false);
			return;
		}
		if (Pending == null && AutoChecked != LayoutEntity)
		{
			AutoChecked = LayoutEntity;
			LayoutBlueprint current = Read();
			if (RoomPartition.Normalize(current))
			{
				Pending = new ConstructionJob
				{
					Layout = current,
					Silent = true
				};
				Debug.Log("[FreeBuild] Existing layout has stale rooms; re-deriving rooms from enclosed areas");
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
			LayoutView view = LayoutViews.Find(before, UnityEngine.Object.FindObjectsOfType<LayoutView>());
			if (view == null)
			{
				throw new InvalidOperationException("Ресторан загружается. Закрой панель и открой её снова через несколько секунд.");
			}
			WriteBackup(before);
			cost = (job.Paid && !job.UndoAll) ? ConstructionCosts.Quote(before, next) : 0;
			RoomPartition.Normalize(next);
			Editing.Validate(next);
			ConstructionCosts.Commit(base.EntityManager, cost, delegate
			{
				changed = true;
				Apply(next, view);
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
			Undo = before;
			Revision++;
			Status = (job.UndoAll ? "Все изменения этой ночи отменены." : "Готово! Планировка применена, комнаты пересчитаны по стенам.");
			Debug.Log("[FreeBuild] Applied layout; tile and navigation data rebuilt; cost=" + cost + "; refund=" + refund + (job.UndoAll ? "; undo all" : ""));
			job.Request?.Reply(ok: true, JsonUtility.ToJson(new ApplyResult
			{
				Revision = Revision,
				Cost = cost,
				Refund = refund
			}));
		}
		catch (Exception ex)
		{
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
			Status = "Изменения не применены: " + ex.Message;
			Debug.LogException(ex);
			job.Request?.Reply(ok: false, null, ex.Message);
		}
		PushState(force: true);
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

	private void Apply(LayoutBlueprint bp, LayoutView view)
	{
		LayoutBlueprint before = Read();
		LayoutGeometry.Rebuild(bp, view, ref Geometry);
		base.EntityManager.GetBuffer<CLayoutRoomTile>(LayoutEntity).Clear();
		base.EntityManager.GetBuffer<CLayoutFeature>(LayoutEntity).Clear();
		bp.ToEntity(base.EntityManager, LayoutEntity);
		RoomPartition.SyncDecor(base.EntityManager, before, bp);
		RoomPartition.RefreshDecor(view);
		ShapeEffects.AfterApply(base.EntityManager, base.TileManager, before, bp);
		base.TileManager.InvalidateTileCache();
		view.UpdateNavmesh();
		LayoutNetwork.Broadcast(base.EntityManager, LayoutEntity, Read(), base.Router);
	}

	/// <summary>
	/// Layout backup before every applied change (FreeBuildBackups/*.layout), keeping the newest N files
	/// (F1 → Builder → Layout editor → backups kept; 0 = no backups).
	/// </summary>
	private static void WriteBackup(LayoutBlueprint before)
	{
		int keep = global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.BackupsKeep?.Value ?? 50;
		if (keep <= 0)
		{
			return;
		}
		try
		{
			string dir = Path.Combine(Application.persistentDataPath, "FreeBuildBackups");
			Directory.CreateDirectory(dir);
			File.WriteAllBytes(Path.Combine(dir, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".layout"), new SerialisedLayoutBlueprint(before).Data);
			string[] files = Directory.GetFiles(dir, "*.layout");
			Array.Sort(files, StringComparer.Ordinal);
			for (int i = 0; i < files.Length - keep; i++)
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
