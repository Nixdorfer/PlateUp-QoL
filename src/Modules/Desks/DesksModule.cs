using System;
using HarmonyLib;
using PlateUpQoL.Desks.Logic;
using PlateUpQoL.Desks.UI;
using UnityEngine;

namespace PlateUpQoL.Desks;

/// <summary>
/// Entry of the Desks module (research / discount / copying / enchanting desks and blueprint cabinets).
/// The registry calls <see cref="Init" /> once with the module's Harmony instance and sets <see cref="IsEnabled" />
/// to the module's F1 gate. Everything is HOT (decision 7): patches stay installed and fall back to vanilla while
/// the gate or a sub-setting is off. Nothing of this module is ever written into a save.
/// </summary>
public static class DesksModule
{
	public const string Id = "desks";

	public const string HarmonyId = "nixdorfer.plateup.qol.desks";

	public const string LogPrefix = "[QoL/Desks] ";

	/// <summary>The module gate (set by the registry). Null = on.</summary>
	public static Func<bool> IsEnabled = () => true;

	private static bool _initialised;

	public static bool Active
	{
		get
		{
			try
			{
				return IsEnabled == null || IsEnabled();
			}
			catch
			{
				return false;
			}
		}
	}

	/// <summary>Installs the patches (once) and the hidden F5 window. Safe to call again.</summary>
	public static void Init(Harmony harmony)
	{
		if (_initialised)
		{
			return;
		}
		_initialised = true;
		if (harmony == null)
		{
			harmony = new Harmony(HarmonyId);
		}
		Ecs.DeskTargetingPatch.Apply(harmony);
		Ecs.UpgradeChoicePatch.Apply(harmony);
		Logic.CabinetIcons.ReserveApplies = () => DesksSettings.UpgradeChoice && Ecs.UpgradeChoicePatch.ReserveRule;
		Ecs.CabinetIconPatch.Apply(harmony);
		Net.CoreDeskTransport.Install();
		DeskWindow.Keep();
		SelfTest.DeskSelfTest.StartIfRequested();
		Log("initialised");
	}

	internal static void Log(string message)
	{
		Debug.Log(LogPrefix + message);
	}

	internal static void Warn(string message)
	{
		Debug.LogWarning(LogPrefix + message);
	}
}

/// <summary>
/// Runtime settings (all hot). Plain static fields, pushed from the F1 registry (Core DesksOptions + the
/// general.hotkeys.desks key) by QolSettingsBindings on start and on every change. Defaults follow desks.md §9.
/// </summary>
public static class DesksSettings
{
	/// <summary>Priority / scope targeting (DeskPickTarget replacement). Off = vanilla targeting.</summary>
	public static bool Targeting = true;

	public static DeskScope Scope = DeskScope.Restaurant;

	/// <summary>Off = a random eligible, enabled cabinet (vanilla-like) instead of the first by priority.</summary>
	public static bool UsePriority = true;

	/// <summary>Desks of the same kind don't target the same cabinet while another is free.</summary>
	public static bool AvoidSameCabinet = true;

	public static NewCabinetPolicy NewCabinets = NewCabinetPolicy.AppendEnabled;

	/// <summary>Chosen upgrade / enchantment results.</summary>
	public static bool UpgradeChoice = true;

	/// <summary>Per desk kind (index = DeskKind): off = that kind uses vanilla targeting.</summary>
	public static readonly bool[] KindEnabled = { true, true, true, true };

	/// <summary>Host setting: clients may edit the desk settings (decision 6).</summary>
	public static bool ClientsCanEdit = true;

	public static KeyCode Hotkey = KeyCode.F5;

	public static bool KindOn(DeskKind kind)
	{
		return KindEnabled[(int)kind];
	}
}
