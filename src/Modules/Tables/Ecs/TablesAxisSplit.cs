using System.Collections.Generic;
using Kitchen;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Tables.Logic;
using Unity.Collections;
using Unity.Entities;

namespace PlateUpQoL.Tables.Ecs;

/// <summary>
/// Regroups table sets after a table turned at night: vanilla RotateAppliances keeps its CPartOfTableSet, and AssembleTableSets
/// only groups unassigned tables, so a turned table would neither leave its set nor join the touching tables of its new axis.
/// The set of every table whose axis changed since the last table update is dissolved, and so is every set whose parts do not
/// share one axis (a save made without the rule, the rule just switched on). Same as the vanilla DestroySet: the parts lose
/// CPartOfTableSet and the set entity goes; AssembleTableSets regroups them in the same frame under the same-axis rule
/// (<see cref="TablesJoinPatch"/>).
/// <para>
/// When the rule is switched off (module gate or F1), every set is dissolved once at the next table update so the game
/// regroups all touching tables like vanilla (vanilla never re-merges sets that already exist). Table sets are saved, so this
/// also happens at the first table update of a world loaded with the rule off (a save split while the rule was on). Table
/// updates run at night (every frame) and when a day starts, never while customers sit. Tables held by a player (hidden at
/// CPosition.Hidden, identity rotation) are skipped: their axis is not recorded and they do not make a set mixed.
/// </para>
/// </summary>
[UpdateInGroup(typeof(TableUpdatesGroup))]
[UpdateBefore(typeof(AssembleTableSets))]
public class TablesAxisSplit : TableUpdateSystem, IModSystem
{
	private EntityQuery _sets;

	private EntityQuery _parts;

	/// <summary>Axis of every grouped table at the previous table update (this world; cleared while the rule is off).</summary>
	private readonly Dictionary<Entity, TableAxis> _lastAxis = new Dictionary<Entity, TableAxis>();

	/// <summary>
	/// The rule was on at the previous table update. Starts true: the sets of a loaded save may have been split by the rule,
	/// so a world that starts with the rule off dissolves every set once and the game regroups them like vanilla (decision 7).
	/// </summary>
	private bool _wasOn = true;

	/// <summary>Sets split / dissolved since start (self-test, diagnostics).</summary>
	public static int SplitCount { get; private set; }

	public static int DissolveCount { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_sets = GetEntityQuery(typeof(CTableSet), typeof(CTableSetParts));
		_parts = GetEntityQuery(typeof(CApplianceTable), typeof(CPartOfTableSet), typeof(CPosition));
	}

	protected override void OnUpdate()
	{
		bool on = QolGate.Tables && Core.Settings.Registry.TablesSettings.SameAxisOn;
		if (!on)
		{
			_lastAxis.Clear();
			if (_wasOn)
			{
				_wasOn = false;
				DissolveAll();
			}
			return;
		}
		_wasOn = true;
		DissolveTurned();
		using NativeArray<Entity> sets = _sets.ToEntityArray(Allocator.Temp);
		foreach (Entity set in sets)
		{
			if (IsMixed(set))
			{
				DestroySet(set);
				SplitCount++;
			}
		}
	}

	/// <summary>Dissolves the set of every table whose axis changed since the last table update.</summary>
	private void DissolveTurned()
	{
		using NativeArray<Entity> tables = _parts.ToEntityArray(Allocator.Temp);
		using NativeArray<CPartOfTableSet> sets = _parts.ToComponentDataArray<CPartOfTableSet>(Allocator.Temp);
		using NativeArray<CPosition> positions = _parts.ToComponentDataArray<CPosition>(Allocator.Temp);
		using NativeArray<CApplianceTable> kinds = _parts.ToComponentDataArray<CApplianceTable>(Allocator.Temp);
		List<Entity> dissolve = new List<Entity>();
		for (int i = 0; i < tables.Length; i++)
		{
			if (kinds[i].IsIndividualTable)
			{
				continue; // never joins: its set stays as vanilla made it
			}
			if (TablesGame.IsHidden(positions[i]))
			{
				continue; // held: hidden with identity rotation; keep the axis it had before it was picked up
			}
			TableAxis axis = TablesGame.AxisOf(positions[i].Rotation);
			if (_lastAxis.TryGetValue(tables[i], out TableAxis last) && last != axis && !dissolve.Contains(sets[i].TableSet))
			{
				dissolve.Add(sets[i].TableSet);
			}
			_lastAxis[tables[i]] = axis;
		}
		foreach (Entity set in dissolve)
		{
			if (EntityManager.Exists(set) && EntityManager.HasComponent<CTableSetParts>(set))
			{
				DestroySet(set);
				SplitCount++;
			}
		}
		if (_lastAxis.Count > tables.Length + 64)
		{
			List<Entity> gone = new List<Entity>();
			foreach (Entity e in _lastAxis.Keys)
			{
				if (!EntityManager.Exists(e))
				{
					gone.Add(e);
				}
			}
			foreach (Entity e in gone)
			{
				_lastAxis.Remove(e);
			}
		}
	}

	private bool IsMixed(Entity set)
	{
		DynamicBuffer<CTableSetParts> parts = EntityManager.GetBuffer<CTableSetParts>(set);
		if (parts.Length < 2)
		{
			return false;
		}
		bool any = false;
		TableAxis first = TableAxis.NorthSouth;
		for (int i = 0; i < parts.Length; i++)
		{
			TableAxis? axis = TablesGame.AxisOf(EntityManager, parts[i].Entity);
			if (!axis.HasValue)
			{
				continue; // destroyed / held part: vanilla AssembleTableSets handles that set
			}
			if (!any)
			{
				any = true;
				first = axis.Value;
			}
			else if (axis.Value != first)
			{
				return true;
			}
		}
		return false;
	}

	private void DissolveAll()
	{
		using NativeArray<Entity> sets = _sets.ToEntityArray(Allocator.Temp);
		int n = 0;
		foreach (Entity set in sets)
		{
			if (EntityManager.GetBuffer<CTableSetParts>(set).Length > 0)
			{
				DestroySet(set);
				n++;
			}
		}
		DissolveCount++;
		TablesModule.Log("rule off: dissolved " + n + " table sets, the game regroups them like vanilla");
	}

	/// <summary>The vanilla AssembleTableSets.DestroySet.</summary>
	private void DestroySet(Entity set)
	{
		using NativeArray<CTableSetParts> parts = EntityManager.GetBuffer<CTableSetParts>(set).ToNativeArray(Allocator.Temp);
		for (int i = 0; i < parts.Length; i++)
		{
			if (EntityManager.Exists(parts[i].Entity) && EntityManager.HasComponent<CPartOfTableSet>(parts[i].Entity))
			{
				EntityManager.RemoveComponent<CPartOfTableSet>(parts[i].Entity);
			}
		}
		EntityManager.DestroyEntity(set);
	}
}
