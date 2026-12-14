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
/// </summary>
public static class ModuleRegistry
{
	public static readonly IReadOnlyList<IQolModule> All = new IQolModule[4]
	{
		new BuilderQolModule(),
		new PickerQolModule(),
		new CardsQolModule(),
		new DesksQolModule()
	};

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

	public static void OnGameDataBuilt(GameData data)
	{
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
