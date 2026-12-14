using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// Registers every descriptor table in F1 order (general first). Each table keeps typed handles in
/// static fields, e.g. <c>BuilderSettings.Facing.On</c>; WP-4 replaces the old PreferenceSystem /
/// PlayerPrefs reads with these handles (see the Legacy string on each descriptor for the old source).
/// <para>
/// Batch 3 (WP01): a feature WP adds its own table without touching this file: a static class in
/// <c>PlateUpQoL.Core.Settings.Registry</c> with <c>[QolSettingsTable(order)]</c> and a static parameterless <c>Register()</c>
/// (e.g. <c>Registry/SushiSettings.cs</c>, pages "sushi/…"). Tables run after the built-in ones, by order then name.
/// </para>
/// </summary>
public static class QolSettingsRegistry
{
	private static bool _done;

	/// <summary>Registry module ids (page prefixes) in F1 tree order: general, then every module of <see cref="ModuleIds.All"/>.</summary>
	public static readonly string[] ModuleOrder = new[] { "general" }.Concat(ModuleIds.All.Select(m => m.Id)).ToArray();

	public static void RegisterAll()
	{
		if (_done)
		{
			return;
		}
		_done = true;
		GeneralSettings.Register();
		BuilderSettings.Register();
		PickerSettings.Register();
		CardsSettings.Register();
		DesksOptions.Register();
		foreach (MethodInfo register in DiscoveredTables())
		{
			register.Invoke(null, null);
		}
	}

	/// <summary>The <c>Register()</c> methods of the <see cref="QolSettingsTableAttribute"/> tables, in run order.</summary>
	public static List<MethodInfo> DiscoveredTables()
	{
		List<(int order, string name, MethodInfo m)> found = new List<(int, string, MethodInfo)>();
		Type[] types;
		try
		{
			types = typeof(QolSettingsRegistry).Assembly.GetTypes();
		}
		catch (ReflectionTypeLoadException ex)
		{
			types = ex.Types.Where(t => t != null).ToArray();
		}
		foreach (Type t in types)
		{
			QolSettingsTableAttribute a = t.GetCustomAttribute<QolSettingsTableAttribute>();
			if (a == null)
			{
				continue;
			}
			MethodInfo m = t.GetMethod("Register", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
			if (m == null)
			{
				throw new InvalidOperationException("settings table " + t.FullName + " has no static Register()");
			}
			found.Add((a.Order, t.FullName, m));
		}
		return found.OrderBy(f => f.order).ThenBy(f => f.name, StringComparer.Ordinal).Select(f => f.m).ToList();
	}

	/// <summary>Tests only: allow registering again after QolSettings.ResetForTests().</summary>
	public static void ResetForTests() => _done = false;
}

/// <summary>Marks a feature WP's settings table (static class with a static <c>Register()</c>); see <see cref="QolSettingsRegistry"/>.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class QolSettingsTableAttribute : Attribute
{
	/// <summary>Run order among discovered tables (= F1 row order across tables sharing a section). Suggested: the WP number × 10.</summary>
	public int Order { get; }

	public QolSettingsTableAttribute(int order = 0)
	{
		Order = order;
	}
}
