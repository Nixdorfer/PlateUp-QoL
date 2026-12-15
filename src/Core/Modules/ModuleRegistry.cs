using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KitchenData;
using KitchenMods;
using UnityEngine;

namespace PlateUpQoL.Core.Modules;

/// <summary>
/// The merged modules. Each one gets its own Harmony instance (id <c>nixdorfer.plateup.qol.&lt;module&gt;</c>) that patches
/// only the [HarmonyPatch] classes in the module's namespace, then its old PostActivate runs. Patches and systems are always
/// installed; <see cref="QolGate" /> switches a module on and off at runtime.
/// <para>
/// Batch 3 (WP01): every row of <see cref="ModuleIds.All"/> is a module. A feature WP that needs start-up code adds a class implementing
/// <see cref="IQolModule"/> (public parameterless constructor, <c>Id</c> = its ModuleIds constant) anywhere in its own namespace; it is
/// found by reflection. A module without such a class still gets its namespace's [HarmonyPatch] classes patched.
/// </para>
/// </summary>
public static class ModuleRegistry
{
	public static readonly IReadOnlyList<IQolModule> All = BuildAll();

	private static IReadOnlyList<IQolModule> BuildAll()
	{
		Dictionary<string, IQolModule> byId = new Dictionary<string, IQolModule>(StringComparer.Ordinal);
		foreach (IQolModule m in new IQolModule[] { new BuilderQolModule(), new PickerQolModule(), new CardsQolModule(), new DesksQolModule() })
		{
			byId[m.Id] = m;
		}
		foreach (Type t in AccessTools.GetTypesFromAssembly(typeof(ModuleRegistry).Assembly))
		{
			if (t.IsAbstract || t.IsInterface || !typeof(IQolModule).IsAssignableFrom(t) || t.DeclaringType == typeof(ModuleRegistry) || t.GetConstructor(Type.EmptyTypes) == null)
			{
				continue;
			}
			try
			{
				IQolModule m = (IQolModule)Activator.CreateInstance(t);
				if (byId.ContainsKey(m.Id))
				{
					Debug.LogError("[QoL] module " + m.Id + " has two entry classes; ignoring " + t.FullName);
					continue;
				}
				byId[m.Id] = m;
			}
			catch (Exception ex)
			{
				Debug.LogError("[QoL] module entry " + t.FullName + " failed: " + ex.Message);
			}
		}
		List<IQolModule> list = new List<IQolModule>();
		foreach (ModuleIds.Entry e in ModuleIds.All)
		{
			list.Add(byId.TryGetValue(e.Id, out IQolModule m) ? m : new NamespaceOnlyModule(e.Id, e.Namespace));
			byId.Remove(e.Id);
		}
		// Entry classes of ids outside the table (a later module): after the table, by id.
		foreach (KeyValuePair<string, IQolModule> kv in byId)
		{
			list.Add(kv.Value);
		}
		return list;
	}

	private static readonly Dictionary<string, Harmony> HarmonyById = new Dictionary<string, Harmony>();

	private static bool _activated;

	public static Harmony HarmonyFor(string moduleId)
	{
		if (!HarmonyById.TryGetValue(moduleId, out var harmony))
		{
			harmony = new Harmony(QolInfo.HarmonyPrefix + moduleId);
			HarmonyById[moduleId] = harmony;
		}
		return harmony;
	}

	public static void PostActivate(Main main, Mod mod)
	{
		if (_activated)
		{
			return;
		}
		_activated = true;
		foreach (IQolModule module in All)
		{
			try
			{
				PatchModule(module);
			}
			catch (Exception ex)
			{
				Debug.LogError("[QoL] " + module.Id + ": patching failed: " + ex);
			}
			try
			{
				module.PostActivate(main, mod);
			}
			catch (Exception ex)
			{
				Debug.LogError("[QoL] " + module.Id + ": start-up failed: " + ex);
			}
		}
		Debug.Log("[QoL] Loaded " + QolInfo.ModName + " " + QolInfo.Version);
	}

	/// <summary>The game data the module hooks last ran on, and one of its vanilla objects (Countertop).</summary>
	private static GameData _built;

	private static object _builtSample;

	private const int SampleApplianceId = -1248669347;

	private static object Sample(GameData data)
	{
		try
		{
			return data != null && data.TryGet<KitchenData.Appliance>(SampleApplianceId, out KitchenData.Appliance a, warn_if_fail: false) ? a : null;
		}
		catch
		{
			return null;
		}
	}

	/// <summary>
	/// Called every frame (Application.onBeforeRender): the game builds its data a second time after every mod is injected
	/// (batch test: OnInitialise ran on the first build, so the dish cabinet and smart corner upgrade links, set on the old
	/// objects, were gone). When GameData.Main (or its objects) changed since the hooks ran, run them again on the new data.
	/// </summary>
	public static void WatchGameData()
	{
		if (_built == null)
		{
			return;
		}
		GameData main = GameData.Main;
		if (main == null)
		{
			return;
		}
		if (ReferenceEquals(main, _built) && ReferenceEquals(Sample(main), _builtSample))
		{
			return;
		}
		Debug.Log("[QoL] game data rebuilt: module game data hooks run again");
		OnGameDataBuilt(main);
	}

	/// <summary>How often the module game data hooks ran (self-tests wait for the first run before checking GDOs).</summary>
	public static int GameDataBuilds { get; private set; }

	public static void OnGameDataBuilt(GameData data)
	{
		GameDataBuilds++;
		_built = data;
		_builtSample = Sample(data);
		foreach (IQolModule module in All)
		{
			try
			{
				module.OnGameDataBuilt(data);
			}
			catch (Exception ex)
			{
				Debug.LogError("[QoL] " + module.Id + ": game data hook failed: " + ex);
			}
		}
	}

	/// <summary>Same as Harmony.PatchAll, restricted to the module's namespace.</summary>
	private static void PatchModule(IQolModule module)
	{
		Harmony harmony = HarmonyFor(module.Id);
		string ns = module.Namespace;
		foreach (Type type in AccessTools.GetTypesFromAssembly(typeof(ModuleRegistry).Assembly))
		{
			string typeNs = type.Namespace;
			if (typeNs == null || (typeNs != ns && !typeNs.StartsWith(ns + ".", StringComparison.Ordinal)))
			{
				continue;
			}
			harmony.CreateClassProcessor(type).Patch();
		}
	}

	/// <summary>A table module without its own entry class: only its namespace's Harmony patch classes.</summary>
	private sealed class NamespaceOnlyModule : IQolModule
	{
		public NamespaceOnlyModule(string id, string ns)
		{
			Id = id;
			Namespace = ns;
		}

		public string Id { get; }

		public string Namespace { get; }

		public void PostActivate(Main main, Mod mod)
		{
		}

		public void OnGameDataBuilt(GameData data)
		{
		}
	}

	private sealed class BuilderQolModule : IQolModule
	{
		public string Id => ModuleIds.Builder;

		public string Namespace => "PlateUpQoL.Builder";

		public void PostActivate(Main main, Mod mod)
		{
			global::PlateUpQoL.Builder.BuilderModule.PostActivate(mod);
		}

		public void OnGameDataBuilt(GameData data)
		{
		}
	}

	private sealed class PickerQolModule : IQolModule
	{
		public string Id => ModuleIds.Picker;

		public string Namespace => "PlateUpQoL.Picker";

		public void PostActivate(Main main, Mod mod)
		{
			global::PlateUpQoL.Picker.PickerModule.PostActivate(mod);
		}

		public void OnGameDataBuilt(GameData data)
		{
		}
	}

	private sealed class CardsQolModule : IQolModule
	{
		public string Id => ModuleIds.Cards;

		public string Namespace => "PlateUpQoL.Cards";

		public void PostActivate(Main main, Mod mod)
		{
			global::PlateUpQoL.Cards.CardsModule.PostActivate(main, mod);
		}

		public void OnGameDataBuilt(GameData data)
		{
			global::PlateUpQoL.Cards.CardsModule.OnGameDataBuilt(data);
		}
	}

	private sealed class DesksQolModule : IQolModule
	{
		public string Id => ModuleIds.Desks;

		public string Namespace => "PlateUpQoL.Desks";

		public void PostActivate(Main main, Mod mod)
		{
			// Hand-made patches (no [HarmonyPatch] classes), all hot: they check DesksModule.Active = QolGate.Desks.
			global::PlateUpQoL.Desks.DesksModule.IsEnabled = () => QolGate.Desks;
			global::PlateUpQoL.Desks.DesksModule.Init(HarmonyFor(Id));
		}

		public void OnGameDataBuilt(GameData data)
		{
		}
	}
}
