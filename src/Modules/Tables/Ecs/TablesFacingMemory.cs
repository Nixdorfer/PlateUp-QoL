using System.Collections.Generic;
using Kitchen;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Tables.Logic;
using Unity.Collections;
using Unity.Entities;

namespace PlateUpQoL.Tables.Ecs;

/// <summary>
/// Remembers the facing of every placed joinable table (host world, at night), so a table that is picked up and put down
/// elsewhere without a joinable neighbour keeps its facing (<see cref="TablesDropPatch"/>). Picking up hides the position
/// (CPosition.Hidden), so the facing is read while it still stands: every pick-up path (PickUpAndDropAppliance,
/// PickUpAppliance, other mods) is covered without patching it. In memory only (cleared when the world changes); nothing is saved.
/// </summary>
public class TablesFacingMemory : GameSystemBase, IModSystem
{
	private static readonly Dictionary<Entity, TableFacing> Facings = new Dictionary<Entity, TableFacing>();

	private static World _world;

	private EntityQuery _tables;

	protected override void Initialise()
	{
		base.Initialise();
		_tables = GetEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[] { typeof(CApplianceTable), typeof(CPosition), typeof(CAppliance) },
			None = new ComponentType[] { typeof(CHeldBy) }
		});
		RequireSingletonForUpdate<SIsNightTime>();
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Tables)
		{
			return;
		}
		if (_world != World)
		{
			_world = World;
			Facings.Clear();
		}
		using NativeArray<Entity> tables = _tables.ToEntityArray(Allocator.Temp);
		using NativeArray<CPosition> positions = _tables.ToComponentDataArray<CPosition>(Allocator.Temp);
		for (int i = 0; i < tables.Length; i++)
		{
			if (positions[i].Position.y < -100f)
			{
				continue; // hidden
			}
			Facings[tables[i]] = TablesGame.FacingOf(positions[i].Rotation);
		}
		if (Facings.Count > tables.Length + 64)
		{
			Prune();
		}
	}

	private void Prune()
	{
		List<Entity> gone = new List<Entity>();
		foreach (Entity e in Facings.Keys)
		{
			if (!EntityManager.Exists(e))
			{
				gone.Add(e);
			}
		}
		foreach (Entity e in gone)
		{
			Facings.Remove(e);
		}
	}

	/// <summary>The facing a table had when it last stood (this world), or null.</summary>
	public static TableFacing? Remembered(Entity table)
	{
		return Facings.TryGetValue(table, out TableFacing f) ? f : (TableFacing?)null;
	}

	public static void Remember(Entity table, TableFacing facing)
	{
		Facings[table] = facing;
	}

	/// <summary>Self-test: forget one table.</summary>
	internal static void Forget(Entity table)
	{
		Facings.Remove(table);
	}
}
