using System;
using System.Collections.Generic;

namespace PlateUpQoL.Core;

/// <summary>
/// Runtime on/off switch per module. Every ECS system of a module (OnUpdate, HandleStateUpdate) returns at once while
/// its gate is closed, so a module can be switched off without unloading anything (decision 7: OFF = exact vanilla).
/// Default: all open. Pure C# (no game types): linked into the offline tests.
/// <para>
/// Lookup goes through a dictionary built from <see cref="ModuleIds.All"/> (batch 3 contract, WP01): <see cref="IsOpen"/> /
/// <see cref="Set"/> work for every module id, also ids a later module adds at runtime (<see cref="Set"/> of an unknown id
/// creates it). The public fields stay as the fast path of the table modules: a hot path reads <c>QolGate.Sushi</c>, a
/// rarely run one may call <c>QolGate.IsOpen(ModuleIds.Sushi)</c>; tests/Core/GateTests accepts both (field read, or
/// IsOpen right after <c>ldstr "&lt;id&gt;"</c>).
/// </para>
/// </summary>
public static class QolGate
{
	public static bool Builder = true;

	public static bool Picker = true;

	public static bool Cards = true;

	public static bool Desks = true;

	/// <summary>Conveniences: yard sale, put it back, counters (WP05).</summary>
	public static bool Extras = true;

	/// <summary>Dining tables merge only with the same facing (WP06).</summary>
	public static bool Tables = true;

	/// <summary>Conveyor filter grid / corner bubbles / smart corner (WP12).</summary>
	public static bool Conveyors = true;

	/// <summary>Edge Riders takeout shelf (WP15).</summary>
	public static bool Takeout = true;

	/// <summary>Conveyor sushi (WP11 / WP14 / WP16).</summary>
	public static bool Sushi = true;

	/// <summary>Buffet override: plates from a nearby stack, no plates on the buffet counters (WP18).</summary>
	public static bool Buffet = true;

	/// <summary>Dish Cabinet, the upright dishwasher (WP19).</summary>
	public static bool Dishes = true;

	private sealed class Gate
	{
		public Func<bool> Get;

		public Action<bool> Put;
	}

	private static readonly Dictionary<string, Gate> Gates = Build();

	/// <summary>Gates of ids outside the table (a module added later without a field).</summary>
	private static readonly Dictionary<string, bool> Dynamic = new Dictionary<string, bool>(StringComparer.Ordinal);

	private static Dictionary<string, Gate> Build()
	{
		Dictionary<string, Gate> d = new Dictionary<string, Gate>(StringComparer.Ordinal)
		{
			[ModuleIds.Builder] = new Gate { Get = () => Builder, Put = v => Builder = v },
			[ModuleIds.Picker] = new Gate { Get = () => Picker, Put = v => Picker = v },
			[ModuleIds.Cards] = new Gate { Get = () => Cards, Put = v => Cards = v },
			[ModuleIds.Desks] = new Gate { Get = () => Desks, Put = v => Desks = v },
			[ModuleIds.Extras] = new Gate { Get = () => Extras, Put = v => Extras = v },
			[ModuleIds.Tables] = new Gate { Get = () => Tables, Put = v => Tables = v },
			[ModuleIds.Conveyors] = new Gate { Get = () => Conveyors, Put = v => Conveyors = v },
			[ModuleIds.Takeout] = new Gate { Get = () => Takeout, Put = v => Takeout = v },
			[ModuleIds.Sushi] = new Gate { Get = () => Sushi, Put = v => Sushi = v },
			[ModuleIds.Buffet] = new Gate { Get = () => Buffet, Put = v => Buffet = v },
			[ModuleIds.Dishes] = new Gate { Get = () => Dishes, Put = v => Dishes = v }
		};
		return d;
	}

	/// <summary>True while the module runs. Null / unknown ids (core, general) are always open.</summary>
	public static bool IsOpen(string moduleId)
	{
		if (moduleId == null)
		{
			return true;
		}
		if (Gates.TryGetValue(moduleId, out Gate g))
		{
			return g.Get();
		}
		return !Dynamic.TryGetValue(moduleId, out bool open) || open;
	}

	public static void Set(string moduleId, bool open)
	{
		if (moduleId == null)
		{
			return;
		}
		if (Gates.TryGetValue(moduleId, out Gate g))
		{
			g.Put(open);
			return;
		}
		Dynamic[moduleId] = open;
	}

	/// <summary>Every switchable module id (table first, then runtime-added ones).</summary>
	public static IEnumerable<string> Ids
	{
		get
		{
			foreach (ModuleIds.Entry e in ModuleIds.All)
			{
				yield return e.Id;
			}
			foreach (string id in Dynamic.Keys)
			{
				yield return id;
			}
		}
	}
}

/// <summary>
/// The module table (batch 3 contract, WP01). One row per switchable module: id (= <c>general.module.&lt;id&gt;</c> host hot
/// switch, F1 registry page prefix, Harmony instance suffix), code namespace (its Harmony patch classes and systems) and the
/// <see cref="QolGate"/> field. Namespaces in <see cref="Ungated"/> have no switch (Core; the order HUD is gated by its own
/// setting, design §4.2 WP13 "门控 Core").
/// </summary>
public static class ModuleIds
{
	public const string Builder = "builder";

	public const string Picker = "picker";

	public const string Cards = "cards";

	public const string Desks = "desks";

	public const string Extras = "extras";

	public const string Tables = "tables";

	public const string Conveyors = "conveyors";

	public const string Takeout = "takeout";

	public const string Sushi = "sushi";

	public const string Buffet = "buffet";

	public const string Dishes = "dishes";

	public sealed class Entry
	{
		public readonly string Id;

		/// <summary>Root namespace of the module's code ("PlateUpQoL.Sushi"; sub-namespaces belong to it too).</summary>
		public readonly string Namespace;

		/// <summary>Name of the <see cref="QolGate"/> field.</summary>
		public readonly string GateField;

		public Entry(string id, string ns, string gateField)
		{
			Id = id;
			Namespace = ns;
			GateField = gateField;
		}
	}

	/// <summary>Module order (F1 module rows, Harmony patching, start-up).</summary>
	public static readonly IReadOnlyList<Entry> All = new Entry[]
	{
		new Entry(Builder, "PlateUpQoL.Builder", "Builder"),
		new Entry(Picker, "PlateUpQoL.Picker", "Picker"),
		new Entry(Cards, "PlateUpQoL.Cards", "Cards"),
		new Entry(Desks, "PlateUpQoL.Desks", "Desks"),
		new Entry(Extras, "PlateUpQoL.Extras", "Extras"),
		new Entry(Tables, "PlateUpQoL.Tables", "Tables"),
		new Entry(Conveyors, "PlateUpQoL.Conveyors", "Conveyors"),
		new Entry(Takeout, "PlateUpQoL.Takeout", "Takeout"),
		new Entry(Sushi, "PlateUpQoL.Sushi", "Sushi"),
		new Entry(Buffet, "PlateUpQoL.Buffet", "Buffet"),
		new Entry(Dishes, "PlateUpQoL.Dishes", "Dishes")
	};

	/// <summary>Namespaces that are never switched off (no gate to read).</summary>
	public static readonly IReadOnlyList<string> Ungated = new[] { "PlateUpQoL.Core", "PlateUpQoL.OrderHud" };

	public static Entry Find(string id)
	{
		foreach (Entry e in All)
		{
			if (e.Id == id)
			{
				return e;
			}
		}
		return null;
	}

	/// <summary>The module a type's full name belongs to ("PlateUpQoL.Sushi.Net.X" → sushi), or null (Core / unknown).</summary>
	public static Entry OfType(string fullName)
	{
		if (fullName == null)
		{
			return null;
		}
		foreach (Entry e in All)
		{
			if (fullName.StartsWith(e.Namespace + ".", StringComparison.Ordinal))
			{
				return e;
			}
		}
		return null;
	}

	/// <summary>True for Core-like namespaces without a module switch.</summary>
	public static bool IsUngated(string fullName)
	{
		if (fullName == null)
		{
			return false;
		}
		foreach (string ns in Ungated)
		{
			if (fullName.StartsWith(ns + ".", StringComparison.Ordinal))
			{
				return true;
			}
		}
		return false;
	}
}
