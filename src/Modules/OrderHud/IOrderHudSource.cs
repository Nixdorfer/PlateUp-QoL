using System;
using System.Collections.Generic;
using Kitchen;
using PlateUpQoL.Core;
using UnityEngine;

namespace PlateUpQoL.OrderHud;

/// <summary>
/// A host-side provider of order bar cells besides the vanilla dine-in orders (batch 3 contract, design §1 "HUD 数据源"; the takeout
/// shelf of WP15 registers one). <see cref="Collect"/> runs on the host inside the collector's ECS update (about 10 times a second
/// while in a restaurant): return the open orders with <see cref="OrderHudEntry.Kind"/> = Takeout, ids unique within the source (use
/// a prefix, e.g. "t&lt;entity&gt;"), remain / total seconds and the current loss rate (seconds per second, 0 while paused).
/// </summary>
public interface IOrderHudSource
{
	IEnumerable<OrderHudEntry> Collect(EntityContext ctx);
}

/// <summary>
/// The registered <see cref="IOrderHudSource"/>s. Each belongs to a module: while that module's <see cref="QolGate"/> is closed its
/// cells are left out (a switched-off module adds nothing to the bar). A source that throws is skipped for that round (logged once).
/// </summary>
public static class OrderHudSources
{
	private sealed class Reg
	{
		public string Module;

		public IOrderHudSource Source;

		public bool Logged;
	}

	private static readonly List<Reg> All = new List<Reg>();

	/// <summary>Adds <paramref name="source"/> for <paramref name="module"/> (a module id, null = always on). The same source is added once.</summary>
	public static void Register(string module, IOrderHudSource source)
	{
		if (source == null)
		{
			throw new ArgumentNullException(nameof(source));
		}
		foreach (Reg r in All)
		{
			if (r.Source == source)
			{
				r.Module = module;
				return;
			}
		}
		All.Add(new Reg { Module = module, Source = source });
	}

	public static bool Unregister(IOrderHudSource source) => All.RemoveAll(r => r.Source == source) > 0;

	public static int Count => All.Count;

	/// <summary>Appends the cells of every source whose module is open.</summary>
	internal static void CollectInto(EntityContext ctx, List<OrderHudEntry> into)
	{
		for (int i = 0; i < All.Count; i++)
		{
			Reg r = All[i];
			if (!QolGate.IsOpen(r.Module))
			{
				continue;
			}
			try
			{
				IEnumerable<OrderHudEntry> cells = r.Source.Collect(ctx);
				if (cells == null)
				{
					continue;
				}
				foreach (OrderHudEntry e in cells)
				{
					if (e != null)
					{
						into.Add(e);
					}
				}
			}
			catch (Exception ex)
			{
				if (!r.Logged)
				{
					r.Logged = true;
					Debug.LogWarning(OrderHudModule.LogPrefix + "source " + r.Source.GetType().FullName + " failed: " + ex);
				}
			}
		}
	}
}
