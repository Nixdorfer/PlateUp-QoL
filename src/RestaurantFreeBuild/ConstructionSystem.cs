using System;
using System.IO;
using Kitchen;
using Kitchen.Layouts;
using KitchenMods;
using Unity.Entities;
using UnityEngine;

namespace RestaurantFreeBuild;

public class ConstructionSystem : RestaurantSystem, IModSystem
{
	public static ConstructionSystem Current;

	public LayoutBlueprint Snapshot;

	public LayoutBlueprint Pending;

	public bool PendingPaid;

	public bool Ready;

	public int Revision;

	public string Status = "Зайди в ресторан между рабочими днями.";

	private Entity LayoutEntity;

	private EntityQuery PlayersQuery;

	private float LastRead;

	private bool? LastReady;

	private LayoutBlueprint Undo;

	private Entity AutoChecked;

	private GameObject Geometry;

	public int? Balance => ConstructionCosts.Balance(base.EntityManager);

	public bool CanUndo => Undo != null;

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
		Pending = null;
		base.OnStopRunning();
	}

	protected override void OnDestroy()
	{
		Ready = false;
		Pending = null;
		if (Current == this)
		{
			Current = null;
		}
		base.OnDestroy();
	}

	protected override void OnUpdate()
	{
		Current = this;
		Ready = NetworkRole.IsHost && HasSingleton<SIsNightTime>() && RequireEntity<SLayout>(out LayoutEntity) && PlayersQuery.CalculateEntityCount() > 0;
		if (LastReady != Ready)
		{
			Debug.Log("[FreeBuild] Construction available=" + Ready + "; night=" + HasSingleton<SIsNightTime>() + "; players=" + PlayersQuery.CalculateEntityCount());
			LastReady = Ready;
		}
		if (!Ready)
		{
			Pending = null;
			return;
		}
		if (Pending == null && AutoChecked != LayoutEntity)
		{
			AutoChecked = LayoutEntity;
			LayoutBlueprint current = Read();
			if (RoomPartition.Normalize(current))
			{
				Pending = current;
				PendingPaid = false;
				Debug.Log("[FreeBuild] Existing layout has stale rooms; re-deriving rooms from enclosed areas");
			}
		}
		if (Pending != null)
		{
			LayoutBlueprint next = Pending;
			bool pendingPaid = PendingPaid;
			Pending = null;
			PendingPaid = false;
			LayoutBlueprint layoutBlueprint = Read();
			bool changed = false;
			try
			{
				Editing.Validate(next);
				LayoutView view = LayoutViews.Find(layoutBlueprint, UnityEngine.Object.FindObjectsOfType<LayoutView>());
				if (view == null)
				{
					throw new InvalidOperationException("Ресторан загружается. Закрой панель и открой её снова через несколько секунд.");
				}
				string text = Path.Combine(Application.persistentDataPath, "FreeBuildBackups");
				Directory.CreateDirectory(text);
				File.WriteAllBytes(Path.Combine(text, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".layout"), new SerialisedLayoutBlueprint(layoutBlueprint).Data);
				int cost = (pendingPaid ? ConstructionCosts.Quote(layoutBlueprint, next) : 0);
				RoomPartition.Normalize(next);
				Editing.Validate(next);
				ConstructionCosts.Commit(base.EntityManager, cost, delegate
				{
					changed = true;
					Apply(next, view);
					Snapshot = Read();
				});
				Undo = layoutBlueprint;
				Revision++;
				Status = "Готово! Планировка применена, комнаты пересчитаны по стенам.";
				Debug.Log("[FreeBuild] Applied layout; tile and navigation data rebuilt");
			}
			catch (Exception ex)
			{
				if (changed)
				{
					try
					{
						LayoutView layoutView = LayoutViews.Find(layoutBlueprint, UnityEngine.Object.FindObjectsOfType<LayoutView>());
						if (layoutView != null)
						{
							Apply(layoutBlueprint, layoutView);
						}
					}
					catch (Exception exception)
					{
						Debug.LogException(exception);
					}
				}
				Status = "Изменения не применены: " + ex.Message;
				Debug.LogException(ex);
			}
		}
		if (UnityEngine.Time.unscaledTime - LastRead > 0.5f)
		{
			Snapshot = Read();
			LastRead = UnityEngine.Time.unscaledTime;
		}
	}

	private LayoutBlueprint Read()
	{
		LayoutBlueprint layoutBlueprint = new LayoutBlueprint();
		layoutBlueprint.FromEntity(base.EntityManager, LayoutEntity);
		return layoutBlueprint;
	}

	public void UndoLast()
	{
		if (Ready && Pending == null && Undo != null)
		{
			Pending = new LayoutBlueprint(Undo);
			PendingPaid = ConstructionCosts.Enabled;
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
		base.TileManager.InvalidateTileCache();
		view.UpdateNavmesh();
		LayoutNetwork.Broadcast(base.EntityManager, LayoutEntity, Read(), base.Router);
	}
}
