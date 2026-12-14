using System;
using System.IO;
using Controllers;
using HarmonyLib;
using Kitchen;
using PlateUpQoL.Core.Settings.Net;
using PlateUpQoL.Core.Settings.Registry;
using UnityEngine;

namespace PlateUpQoL.Core.Settings;

/// <summary>
/// Unity glue of the settings library: registers every descriptor table, points the store at
/// <c>persistentDataPath/PlateUpQoL</c>, loads, wires the role / network hooks and saves shortly after
/// changes. Call <see cref="Init"/> once from Core/Main (OnPostActivate) and <see cref="Tick"/> every
/// frame (QolUiHost does).
/// </summary>
public static class QolSettingsRuntime
{
	/// <summary>Seconds after the last change before settings.json is written.</summary>
	public const float SaveDelay = 0.5f;

	private static bool _initialised;

	private static float _dirtySince = -1f;

	private static bool _wasClient;

	public static bool Initialised => _initialised;

	public static void Init()
	{
		if (_initialised)
		{
			return;
		}
		_initialised = true;
		QolSettings.Log = msg => Debug.LogWarning("[QoL/Core] " + msg);
		QolSettingsRegistry.RegisterAll();
		SettingsStore.Folder = Path.Combine(Application.persistentDataPath, "PlateUpQoL");
		if (!SettingsStore.Load())
		{
			Debug.LogWarning("[QoL/Core] " + SettingsStore.LastError);
		}
		QolSettings.IsClient = () => CoreChannel.IsClient;
		SettingsSync.MachineId = () => InputSourceIdentifier.Identifier.Value.ToString();
		SettingsSync.Install(CoreChannelView.Send);
		QolSettings.Changed += _ =>
		{
			if (_dirtySince < 0f)
			{
				_dirtySince = Time.realtimeSinceStartup;
			}
		};
		Application.quitting += () => SettingsStore.Save();
		// Module switches drive the runtime gates (hot, decision 7).
		foreach (string module in new[] { ModuleIds.Builder, ModuleIds.Picker, ModuleIds.Cards, "desks" })
		{
			QolGate.Set(module, QolSettings.ModuleOn(module));
		}
		QolSettings.Changed += key =>
		{
			if (key.StartsWith(QolSettings.ModuleKeyPrefix, StringComparison.Ordinal))
			{
				string module = key.Substring(QolSettings.ModuleKeyPrefix.Length);
				QolGate.Set(module, QolSettings.ModuleOn(module));
			}
		};
		try
		{
			new Harmony("nixdorfer.plateup.qol.core").CreateClassProcessor(typeof(CoreChannelPrefabPatch)).Patch();
		}
		catch (Exception ex)
		{
			Debug.LogError("[QoL/Core] Core channel patch failed: " + ex);
		}
		Debug.Log("[QoL/Core] Settings: " + QolSettings.All.Count + " keys, file " + SettingsStore.SettingsPath);
	}

	public static void Tick()
	{
		if (!_initialised)
		{
			return;
		}
		bool client = CoreChannel.IsClient;
		if (client != _wasClient)
		{
			_wasClient = client;
			if (!client)
			{
				// Left someone's game (or became host): own values apply again.
				SettingsSync.ResetClient();
			}
		}
		if (QolSettings.IsDirty && _dirtySince < 0f)
		{
			_dirtySince = Time.realtimeSinceStartup;
		}
		if (_dirtySince >= 0f && Time.realtimeSinceStartup - _dirtySince >= SaveDelay)
		{
			_dirtySince = -1f;
			if (!SettingsStore.Save())
			{
				Debug.LogWarning("[QoL/Core] " + SettingsStore.LastError);
			}
		}
	}
}
