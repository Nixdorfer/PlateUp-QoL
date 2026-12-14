using System.Collections.Generic;
using Kitchen;
using KitchenData;
using PlateUpQoL.Core;
using PlateUpQoL.Tables.Logic;
using Unity.Entities;
using Unity.Mathematics;

namespace PlateUpQoL.Tables.Ecs;

/// <summary>Game-side helpers of the dining tables module: facing / axis of a rotation, joinable table kinds.</summary>
public static class TablesGame
{
	private static readonly Dictionary<int, (bool Joinable, bool KeepsAxis)> KindById = new Dictionary<int, (bool, bool)>();

	public static void ResetCache()
	{
		KindById.Clear();
	}

	public static TableFacing FacingOf(quaternion rotation)
	{
		float3 f = math.mul(rotation, new float3(0f, 0f, 1f));
		return TablesAxisRules.FacingOfForward(f.x, f.z);
	}

	public static TableAxis AxisOf(quaternion rotation) => TablesAxisRules.AxisOf(FacingOf(rotation));

	public static Orientation ToOrientation(TableFacing facing)
	{
		switch (facing)
		{
		case TableFacing.Right:
			return Orientation.Right;
		case TableFacing.Down:
			return Orientation.Down;
		case TableFacing.Left:
			return Orientation.Left;
		default:
			return Orientation.Up;
		}
	}

	public static TableFacing FromOrientation(Orientation o)
	{
		switch (o)
		{
		case Orientation.Right:
			return TableFacing.Right;
		case Orientation.Down:
			return TableFacing.Down;
		case Orientation.Left:
			return TableFacing.Left;
		default:
			return TableFacing.Up;
		}
	}

	/// <summary>The game's own rotation of a facing (OrientationHelpers.ToRotation; Up = identity).</summary>
	public static quaternion RotationOf(TableFacing facing) => ToOrientation(facing).ToRotation();

	/// <summary>Axis of a table entity's placed rotation, or null (no position / hidden while held).</summary>
	public static TableAxis? AxisOf(EntityManager em, Entity table)
	{
		if (!em.Exists(table) || !em.HasComponent<CPosition>(table))
		{
			return null;
		}
		CPosition position = em.GetComponentData<CPosition>(table);
		if (IsHidden(position))
		{
			return null;
		}
		return AxisOf(position.Rotation);
	}

	/// <summary>An appliance held by a player: the game parks it at CPosition.Hidden (-1000, identity rotation).</summary>
	public static bool IsHidden(CPosition position) => position.Position.y < -100f;

	/// <summary>A table kind whose tables join others (CApplianceTable, not individual). Cached per appliance id.</summary>
	public static bool IsJoinableKind(int applianceId) => Kind(applianceId).Joinable;

	/// <summary>A table kind the drop / spawn override applies to (joinable, no PreventSitting side).</summary>
	public static bool KeepsAxisKind(int applianceId) => Kind(applianceId).KeepsAxis;

	private static (bool Joinable, bool KeepsAxis) Kind(int applianceId)
	{
		if (KindById.TryGetValue(applianceId, out (bool, bool) known))
		{
			return known;
		}
		(bool Joinable, bool KeepsAxis) kind = (false, false);
		if (GameData.Main != null && GameData.Main.TryGet<Appliance>(applianceId, out Appliance appliance, warn_if_fail: false) && appliance?.Properties != null)
		{
			foreach (IApplianceProperty p in appliance.Properties)
			{
				if (p is CApplianceTable t)
				{
					kind = (!t.IsIndividualTable, TablesAxisRules.KeepsAxisOnDrop(isTable: true, t.IsIndividualTable, t.PreventSittingUp || t.PreventSittingDown || t.PreventSittingLeft || t.PreventSittingRight));
					break;
				}
			}
		}
		if (GameData.Main != null)
		{
			KindById[applianceId] = kind;
		}
		return kind;
	}

	/// <summary>A placed joinable table entity (host world).</summary>
	public static bool IsJoinableTable(EntityManager em, Entity e)
	{
		return em.Exists(e) && em.HasComponent<CApplianceTable>(e) && !em.GetComponentData<CApplianceTable>(e).IsIndividualTable;
	}

	/// <summary>The drop override applies to this table (joinable, no PreventSitting side: their seats depend on the facing).</summary>
	public static bool KeepsAxisOnDrop(EntityManager em, Entity e)
	{
		if (!em.Exists(e) || !em.HasComponent<CApplianceTable>(e))
		{
			return false;
		}
		CApplianceTable t = em.GetComponentData<CApplianceTable>(e);
		return TablesAxisRules.KeepsAxisOnDrop(isTable: true, t.IsIndividualTable, t.PreventSittingUp || t.PreventSittingDown || t.PreventSittingLeft || t.PreventSittingRight);
	}

	/// <summary>
	/// F6 loadout placement (Picker SpawnPlacer): a joinable table gets identity instead of the "back to the wall" rotation while
	/// the rule runs, so starting tables at a side wall join the others.
	/// </summary>
	public static bool SpawnWithIdentity(int applianceId)
	{
		return QolGate.Tables && Core.Settings.Registry.TablesSettings.SameAxisOn && KeepsAxisKind(applianceId);
	}
}
