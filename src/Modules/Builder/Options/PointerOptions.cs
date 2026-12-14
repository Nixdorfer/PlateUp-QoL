using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Builder.CameraControl;
using PlateUpQoL.Builder.Collision;
using PlateUpQoL.Builder.Pointer;
using UnityEngine;

namespace PlateUpQoL.Builder.Options;

/// <summary>
/// Per-player (local) options for pointer facing, reach and camera, stored with PreferenceSystem
/// (Workshop 2949018507) and shown in the main menu and the pause menu under "Restaurant Free Build".
/// If PreferenceSystem is missing every option keeps its default.
/// Arm length, obstacles and walk-through travel to the host inside each pointer message, so each
/// player's own settings apply to their own chef. Camera options are purely local.
/// </summary>
public static class PointerOptions
{
	public const string ModGuid = "local.restaurant.freebuild";

	public const string ModName = "Restaurant Free Build";

	public const string KeyFacing = OptionLayout.KeyFacing;

	public const string KeyCentred = OptionLayout.KeyCentred;

	public const string KeyZoom = OptionLayout.KeyZoom;

	public const string KeyArm = OptionLayout.KeyArm;

	public const string KeyObstacles = OptionLayout.KeyObstacles;

	public const string KeyWalkThrough = OptionLayout.KeyWalkThrough;

	public const bool DefaultFacing = true;

	public const bool DefaultCentred = true;

	public const bool DefaultZoom = true;

	public const int DefaultArm = 1;

	public const bool DefaultObstacles = true;

	public const bool DefaultWalkThrough = false;

	/// <summary>Self-test overrides (null = use the stored preference).</summary>
	public static bool? TestFacing;

	public static bool? TestCentred;

	public static bool? TestZoom;

	public static int? TestArm;

	public static bool? TestObstacles;

	public static bool? TestWalkThrough;

	public static bool? TestPingAtPointer;

	private static bool Registered;

	private static bool Available;

	private static PointerL10n.Lang BuiltFor;

	/// <summary>Facing value chosen with C this session (used only when PreferenceSystem is missing).</summary>
	private static bool? SessionFacing;

	/// <summary>Centring per camera mode chosen this session (used only when PreferenceSystem is missing).</summary>
	private static readonly Dictionary<CameraMode, CentreSetting> SessionCentre = new Dictionary<CameraMode, CentreSetting>();

	/// <summary>
	/// Self-test: in-memory centring settings (null = the stored preferences). While set, reads and
	/// writes of <see cref="GetCentre"/> / <see cref="SetCentre"/> never touch the saved file.
	/// </summary>
	public static Dictionary<CameraMode, CentreSetting> TestCentre;

	/// <summary>Saved centring of one camera mode (Auto / Map / Player; build mode always Map).</summary>
	public static CentreSetting GetCentre(CameraMode mode)
	{
		if (TestCentre != null)
		{
			return CentreMath.Effective(mode, TestCentre.TryGetValue(mode, out CentreSetting t) ? t : CentreMath.Default(mode));
		}
		CentreSetting fallback = SessionCentre.TryGetValue(mode, out CentreSetting s) ? s : CentreMath.Default(mode);
		return CentreMath.FromStored(GetInt(CentreMath.Key(mode), (int)fallback), mode);
	}

	/// <summary>
	/// Stores the centring of one camera mode (X or the menu): saved by PreferenceSystem like a menu
	/// change, so it survives day changes, build mode and restarts. Without PreferenceSystem it lasts
	/// for this session. Build mode has no choice: it always stores Map.
	/// </summary>
	public static void SetCentre(CameraMode mode, CentreSetting value)
	{
		value = CentreMath.Effective(mode, value);
		if (TestCentre != null)
		{
			TestCentre[mode] = value;
			return;
		}
		SessionCentre[mode] = value;
		if (!Available)
		{
			return;
		}
		try
		{
			Backend.SetInt(CentreMath.Key(mode), (int)value);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Could not store camera centring " + mode + ": " + ex.Message);
		}
	}

	/// <summary>Build-8 migrations done (self-test).</summary>
	public static int BuildCentreMigrations { get; private set; }

	/// <summary>
	/// Build-8 stored a build-mode centring (Auto / Map / Player, Player = edge scrolling). Build mode is
	/// now always building-centred: a stored value other than Map is rewritten as Map (the key stays a
	/// hidden PreferenceSystem property, so loading the file never warns about an unknown key). Reads
	/// ignore the stored value anyway (<see cref="CentreMath.FromStored"/>). Returns the old value when
	/// it was rewritten.
	/// </summary>
	public static int? MigrateBuildCentre()
	{
		if (!Available)
		{
			return null;
		}
		try
		{
			int? stored = StoredCentre(CameraMode.Build);
			int? write = CentreMath.MigrateBuild(stored);
			if (!write.HasValue)
			{
				return null;
			}
			Backend.SetInt(CentreMath.Key(CameraMode.Build), write.Value);
			BuildCentreMigrations++;
			Debug.Log("[FreeBuild] Build-mode camera centring " + stored + " -> " + write.Value + " (build mode is always building-centred).");
			return stored;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Could not migrate build-mode camera centring: " + ex.Message);
			return null;
		}
	}

	/// <summary>Self-test: writes a raw stored value for a centring key (simulates an older version's file).</summary>
	public static bool WriteStoredCentre(CameraMode mode, int value)
	{
		if (!Available)
		{
			return false;
		}
		try
		{
			Backend.SetInt(CentreMath.Key(mode), value);
			return true;
		}
		catch
		{
			return false;
		}
	}

	/// <summary>Self-test: the value PreferenceSystem holds for a centring key (null when missing).</summary>
	public static int? StoredCentre(CameraMode mode)
	{
		if (!Available)
		{
			return null;
		}
		try
		{
			return Backend.GetInt(CentreMath.Key(mode), int.MinValue) is int v && v != int.MinValue ? v : (int?)null;
		}
		catch
		{
			return null;
		}
	}

	public static bool FacingPointer => TestFacing ?? GetBool(KeyFacing, SessionFacing ?? DefaultFacing);

	public static bool CentredCameraFeature => TestCentred ?? GetBool(KeyCentred, DefaultCentred);

	public static bool CameraZoom => TestZoom ?? GetBool(KeyZoom, DefaultZoom);

	public static int ArmLength => PointerMath.ClampArm(TestArm ?? GetInt(KeyArm, DefaultArm));

	public static bool Obstacles => TestObstacles ?? GetBool(KeyObstacles, DefaultObstacles);

	public static bool WalkThroughWalls => TestWalkThrough ?? GetBool(KeyWalkThrough, DefaultWalkThrough);

	/// <summary>L pings at the pointer (F1 builder.pointer.pingAtPointer, per player; on while the pointer master and the Builder module are on).</summary>
	public static bool PingAtPointer => TestPingAtPointer ?? (global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.PingAtPointer?.On ?? true);

	public static bool PreferenceSystemAvailable => Available;

	/// <summary>Reads a boolean option by key (default when PreferenceSystem is missing).</summary>
	public static bool GetOption(string key, bool fallback) => GetBool(key, fallback);

	/// <summary>Default a toggle is registered with in PreferenceSystem (self-test).</summary>
	public static bool RegisteredDefault(string key) => Backend.RegisteredDefault(key);

	/// <summary>Default PreferenceSystem actually holds for a registered option (self-test), or null (missing / not registered).</summary>
	public static object PreferenceSystemDefault(string key)
	{
		if (!Available)
		{
			return null;
		}
		try
		{
			return Backend.DefaultOf(key);
		}
		catch
		{
			return null;
		}
	}

	/// <summary>Writes a boolean option by key (saved by PreferenceSystem; no-op when it is missing).</summary>
	public static void SetOption(string key, bool value)
	{
		if (!Available)
		{
			return;
		}
		try
		{
			Backend.SetBool(key, value);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Could not set option " + key + ": " + ex.Message);
		}
	}

	/// <summary>
	/// C key: flips the stored "face the mouse pointer" option, the same preference the menu shows
	/// (PreferenceSystem saves it, so it persists like a menu change). Local to this player, like the
	/// menu option. Without PreferenceSystem the new value lasts for this session. Returns the new value.
	/// </summary>
	public static bool ToggleFacing()
	{
		bool next = !GetBool(KeyFacing, SessionFacing ?? DefaultFacing);
		SessionFacing = next;
		SetOption(KeyFacing, next);
		return next;
	}

	/// <summary>
	/// Called when the player changes one of the shared collision options in the menu (not when
	/// <see cref="SetCollisionPref"/> writes it). Set by <see cref="CollisionSync"/>.
	/// </summary>
	public static Action<CollisionKind, bool> CollisionOptionChanged;

	/// <summary>Original collision mods found at registration (info line in the given language, null = none).</summary>
	public static Func<PointerL10n.Lang, string> CollisionOriginalsInfo;

	private static bool SuppressCollisionCallback;

	private static readonly CallbackDedupe CollisionDedupe = new CallbackDedupe();

	/// <summary>The stored collision option, or null when PreferenceSystem is missing.</summary>
	public static bool? GetCollisionPref(CollisionKind kind)
	{
		if (!Available)
		{
			return null;
		}
		try
		{
			return Backend.GetBool(CollisionMath.OptionKeys[(int)kind], fallback: true);
		}
		catch
		{
			return null;
		}
	}

	/// <summary>Default the collision option was registered with (self-test), or null.</summary>
	public static bool? CollisionDefault(CollisionKind kind)
	{
		if (!Available)
		{
			return null;
		}
		try
		{
			return Backend.DefaultOf(CollisionMath.OptionKeys[(int)kind]) as bool?;
		}
		catch
		{
			return null;
		}
	}

	/// <summary>Writes a collision option (the menu shows it next time it opens) without raising <see cref="CollisionOptionChanged"/>.</summary>
	public static void SetCollisionPref(CollisionKind kind, bool collide)
	{
		if (!Available)
		{
			return;
		}
		SuppressCollisionCallback = true;
		try
		{
			Backend.SetBool(CollisionMath.OptionKeys[(int)kind], collide);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Could not store collision option: " + ex.Message);
		}
		finally
		{
			SuppressCollisionCallback = false;
		}
	}

	private static void OnCollisionOption(string key, bool collide)
	{
		if (SuppressCollisionCallback)
		{
			return;
		}
		int i = Array.IndexOf(CollisionMath.OptionKeys, key);
		if (i < 0 || !CollisionDedupe.Accept(key, collide, Time.frameCount))
		{
			return;
		}
		try
		{
			CollisionOptionChanged?.Invoke((CollisionKind)i, collide);
		}
		catch (Exception ex)
		{
			Debug.LogException(ex);
		}
	}

	public static void Register()
	{
		if (Registered)
		{
			return;
		}
		Registered = true;
		try
		{
			BuiltFor = PointerL10n.Current;
			Backend.Build(BuiltFor);
			Available = true;
			Debug.Log("[QoL/Builder] Options bound to the F1 settings registry.");
			MigrateBuildCentre();
		}
		catch (Exception ex)
		{
			Available = false;
			Debug.LogWarning("[FreeBuild] PreferenceSystem not available, pointer options use defaults: " + ex.GetType().Name + ": " + ex.Message);
		}
	}

	/// <summary>Self-test: the text of the first label / info line registered under <paramref name="key"/>, or null.</summary>
	public static string MenuText(string key)
	{
		if (!Available)
		{
			return null;
		}
		try
		{
			return Backend.TextOf(key);
		}
		catch
		{
			return null;
		}
	}

	/// <summary>Self-test: the text of this mod's button in PreferenceSystem's mod list, or null.</summary>
	public static string MenuButtonName()
	{
		if (!Available)
		{
			return null;
		}
		try
		{
			return Backend.MenuButtonName();
		}
		catch
		{
			return null;
		}
	}

	/// <summary>Self-test: PreferenceSystem's menu type key of this mod's top page (sub-pages end in "_&lt;page id&gt;"), or null.</summary>
	public static Type TopMenuType()
	{
		if (!Available)
		{
			return null;
		}
		try
		{
			return Backend.TopMenuType();
		}
		catch
		{
			return null;
		}
	}

	/// <summary>Self-test: the pages, option keys and saved values PreferenceSystem holds (null without PreferenceSystem).</summary>
	public static MenuReport MenuStructure()
	{
		if (!Available)
		{
			return null;
		}
		try
		{
			return Backend.Report();
		}
		catch (Exception ex)
		{
			return new MenuReport { SavedError = ex.GetType().Name + ": " + ex.Message };
		}
	}

	/// <summary>Self-test: re-labels the menu in <paramref name="lang"/> (the next periodic refresh puts the game language back).</summary>
	public static void TestRelabel(PointerL10n.Lang lang)
	{
		if (!Available)
		{
			return;
		}
		BuiltFor = lang;
		Backend.Relabel(lang);
	}

	/// <summary>Re-labels the option menu when the game language changes (call periodically).</summary>
	public static void RefreshLanguage()
	{
		if (!Available)
		{
			return;
		}
		PointerL10n.Lang lang = PointerL10n.Current;
		if (lang == BuiltFor)
		{
			return;
		}
		BuiltFor = lang;
		try
		{
			Backend.Relabel(lang);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Could not relabel pointer options: " + ex.Message);
		}
	}

	private static bool GetBool(string key, bool fallback)
	{
		if (!Available)
		{
			return fallback;
		}
		try
		{
			return Backend.GetBool(key, fallback);
		}
		catch
		{
			return fallback;
		}
	}

	private static int GetInt(string key, int fallback)
	{
		if (!Available)
		{
			return fallback;
		}
		try
		{
			return Backend.GetInt(key, fallback);
		}
		catch
		{
			return fallback;
		}
	}

	/// <summary>
	/// Storage of the options: the Core settings registry (F1, settings.json; WP-4a). The old PreferenceSystem
	/// keys stay as this class's API keys and are mapped to the registry keys here, so every caller and
	/// self-test keeps working. There is no options menu any more: menu-only calls return null / do nothing.
	/// Hot (decision 7): every read goes to the registry; switching the builder module or the pointer master
	/// off gives the vanilla value.
	/// </summary>
	private static class Backend
	{
		private static readonly Dictionary<string, string> Map = new Dictionary<string, string>
		{
			[KeyFacing] = "builder.pointer.facing",
			[KeyArm] = "builder.pointer.armLength",
			[KeyObstacles] = "builder.pointer.wallsBlockReach",
			[KeyWalkThrough] = "builder.pointer.walkThroughWalls",
			[KeyCentred] = "builder.camera.playerCentredFeature",
			[KeyZoom] = "builder.camera.wheelZoom",
			[OptionLayout.KeyItemSwap] = "builder.itemSwap.enabled",
			[Softcore.SoftcoreRules.Key] = "builder.softcore.enabled",
			[DayEnd.DayEndRules.Key] = "builder.dayEnd.manual",
			[OptionLayout.KeyCentrePlay] = "builder.camera.centre.play",
			[OptionLayout.KeyCentreEditor] = "builder.camera.centre.editor",
			["collisionPlayers"] = "builder.collision.players",
			["collisionCustomers"] = "builder.collision.customers",
			["collisionDoors"] = "builder.collision.doors",
			["collisionBuilding"] = "builder.collision.building"
		};

		/// <summary>Value of a key while its feature is switched off (module off or the pointer master off) = vanilla.</summary>
		private static readonly Dictionary<string, object> VanillaWhenOff = new Dictionary<string, object>
		{
			[KeyFacing] = false,
			[KeyArm] = PointerMath.MinArm,
			[KeyObstacles] = true,
			[KeyWalkThrough] = false,
			[KeyCentred] = false,
			[KeyZoom] = false,
			[OptionLayout.KeyItemSwap] = false,
			[Softcore.SoftcoreRules.Key] = false,
			[DayEnd.DayEndRules.Key] = false,
			["collisionPlayers"] = true,
			["collisionCustomers"] = true,
			["collisionDoors"] = true,
			["collisionBuilding"] = true
		};

		/// <summary>Build mode's centring has no setting (always building-centred): kept in memory for the old API.</summary>
		private static readonly Dictionary<string, int> Memory = new Dictionary<string, int>();

		private static bool _hooked;

		public static void Build(PointerL10n.Lang lang)
		{
			if (_hooked)
			{
				return;
			}
			_hooked = true;
			QolSettings.Changed += OnSettingChanged;
		}

		private static void OnSettingChanged(string newKey)
		{
			foreach (string oldKey in CollisionMath.OptionKeys)
			{
				if (Map.TryGetValue(oldKey, out string k) && k == newKey)
				{
					OnCollisionOption(oldKey, QolSettings.GetBool(newKey));
				}
			}
		}

		private static bool Off(string oldKey)
		{
			if (!QolGate.Builder || !QolSettings.ModuleOn("builder"))
			{
				return true;
			}
			SettingDescriptor d = QolSettings.Find(Map[oldKey]);
			return d?.Requires != null && !QolSettings.RequirementMet(d.Requires);
		}

		public static bool GetBool(string key, bool fallback)
		{
			if (!Map.TryGetValue(key, out string k) || QolSettings.Find(k) == null)
			{
				return fallback;
			}
			if (Off(key) && VanillaWhenOff.TryGetValue(key, out object v) && v is bool vb)
			{
				return vb;
			}
			return QolSettings.GetBool(k);
		}

		public static int GetInt(string key, int fallback)
		{
			if (Memory.TryGetValue(key, out int m))
			{
				return m;
			}
			if (!Map.TryGetValue(key, out string k))
			{
				return fallback;
			}
			SettingDescriptor d = QolSettings.Find(k);
			if (d == null)
			{
				return fallback;
			}
			if (d.Type == SettingType.Choice)
			{
				return Array.IndexOf(d.Choices, QolSettings.GetString(k)) is int i && i >= 0 ? i : fallback;
			}
			if (Off(key) && VanillaWhenOff.TryGetValue(key, out object v) && v is int vi)
			{
				return vi;
			}
			return QolSettings.GetInt(k);
		}

		public static void SetBool(string key, bool value)
		{
			if (Map.TryGetValue(key, out string k))
			{
				QolSettings.Set(k, value);
			}
		}

		public static void SetInt(string key, int value)
		{
			if (!Map.TryGetValue(key, out string k))
			{
				Memory[key] = value;
				return;
			}
			SettingDescriptor d = QolSettings.Find(k);
			if (d?.Type == SettingType.Choice)
			{
				if (value >= 0 && value < d.Choices.Length)
				{
					QolSettings.Set(k, d.Choices[value]);
				}
				return;
			}
			QolSettings.Set(k, (long)value);
		}

		/// <summary>Registry default in the old API's type (centring = int index).</summary>
		public static object DefaultOf(string key)
		{
			if (!Map.TryGetValue(key, out string k) || QolSettings.Find(k) is not SettingDescriptor d)
			{
				return null;
			}
			return d.Type switch
			{
				SettingType.Choice => Array.IndexOf(d.Choices, (string)d.Default),
				SettingType.Int => (int)(long)d.Default,
				_ => d.Default
			};
		}

		public static bool RegisteredDefault(string key) => DefaultOf(key) is bool b && b;

		public static void Relabel(PointerL10n.Lang lang)
		{
		}

		public static string TextOf(string key) => null;

		public static MenuReport Report() => null;

		public static Type TopMenuType() => null;

		public static string MenuButtonName() => null;
	}
}

/// <summary>Self-test view of the registered options menu (<see cref="PointerOptions.MenuStructure"/>).</summary>
public sealed class MenuReport
{
	/// <summary>Elements PreferenceSystem holds per page ("" = top page; Back button not included).</summary>
	public readonly Dictionary<string, int> PageElements = new Dictionary<string, int>();

	/// <summary>How often each option key is registered across all pages.</summary>
	public readonly Dictionary<string, int> KeyCounts = new Dictionary<string, int>();

	/// <summary>Page each option key is on.</summary>
	public readonly Dictionary<string, string> KeyPage = new Dictionary<string, string>();

	/// <summary>Texts of the page buttons on the top page, in order.</summary>
	public readonly List<string> PageButtons = new List<string>();

	/// <summary>Current values of the legacy option keys (as PreferenceSystem serialises them).</summary>
	public readonly Dictionary<string, string> Current = new Dictionary<string, string>();

	/// <summary>PreferenceSystem's save file for this mod and its values (null = no file yet: defaults).</summary>
	public string SavedFile;

	public Dictionary<string, string> Saved;

	public string SavedError;
}
