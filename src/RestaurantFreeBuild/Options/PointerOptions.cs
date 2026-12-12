using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using PreferenceSystem;
using RestaurantFreeBuild.Collision;
using RestaurantFreeBuild.Pointer;
using UnityEngine;

namespace RestaurantFreeBuild.Options;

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

	public const string KeyFacing = "pointerFacing";

	public const string KeyCentred = "pointerCentredCamera";

	public const string KeyZoom = "pointerZoom";

	public const string KeyArm = "pointerArmLength";

	public const string KeyObstacles = "pointerObstacles";

	public const string KeyWalkThrough = "pointerWalkThroughWalls";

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

	private static bool Registered;

	private static bool Available;

	private static PointerL10n.Lang BuiltFor;

	/// <summary>Facing value chosen with C this session (used only when PreferenceSystem is missing).</summary>
	private static bool? SessionFacing;

	public static bool FacingPointer => TestFacing ?? GetBool(KeyFacing, SessionFacing ?? DefaultFacing);

	public static bool CentredCameraFeature => TestCentred ?? GetBool(KeyCentred, DefaultCentred);

	public static bool CameraZoom => TestZoom ?? GetBool(KeyZoom, DefaultZoom);

	public static int ArmLength => PointerMath.ClampArm(TestArm ?? GetInt(KeyArm, DefaultArm));

	public static bool Obstacles => TestObstacles ?? GetBool(KeyObstacles, DefaultObstacles);

	public static bool WalkThroughWalls => TestWalkThrough ?? GetBool(KeyWalkThrough, DefaultWalkThrough);

	public static bool PreferenceSystemAvailable => Available;

	/// <summary>Reads a boolean option by key (default when PreferenceSystem is missing).</summary>
	public static bool GetOption(string key, bool fallback) => GetBool(key, fallback);

	/// <summary>Default a toggle is registered with in PreferenceSystem (self-test).</summary>
	public static bool RegisteredDefault(string key) => Backend.RegisteredDefault(key);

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
			Debug.Log("[FreeBuild] Pointer options registered with PreferenceSystem.");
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
	/// Everything that touches PreferenceSystem types lives here, so a missing PreferenceSystem
	/// only fails these calls (caught above) instead of the whole mod.
	/// </summary>
	private static class Backend
	{
		private enum Kind
		{
			Label,
			Info,
			Toggle,
			Arm,
			Collision,
			Originals
		}

		private struct Spec
		{
			public Kind Kind;

			public string Key;
		}

		private static PreferenceSystemManager Manager;

		/// <summary>The manager's top-level element list (same object the menu reads when it opens).</summary>
		private static IList TopLevel;

		private static readonly List<(int index, Spec spec)> Elements = new List<(int, Spec)>();

		public static void Build(PointerL10n.Lang lang)
		{
			Manager = new PreferenceSystemManager(ModGuid, ModName);
			TopLevel = FindTopLevel(Manager);
			Add(Kind.Label, "title", lang);
			Add(Kind.Toggle, KeyFacing, lang);
			Add(Kind.Info, "facingInfo", lang);
			Add(Kind.Arm, KeyArm, lang);
			Add(Kind.Info, "armInfo", lang);
			Add(Kind.Toggle, KeyObstacles, lang);
			Add(Kind.Toggle, KeyWalkThrough, lang);
			Manager.AddSpacer();
			Add(Kind.Toggle, KeyCentred, lang);
			Add(Kind.Info, "centredInfo", lang);
			Add(Kind.Toggle, KeyZoom, lang);
			Manager.AddSpacer();
			Add(Kind.Info, "mpInfo", lang);
			Manager.AddSpacer();
			Add(Kind.Toggle, Softcore.SoftcoreRules.Key, lang);
			Add(Kind.Info, "softcoreInfo", lang);
			Manager.AddSpacer();
			Add(Kind.Label, "collTitle", lang);
			foreach (string key in CollisionMath.OptionKeys)
			{
				Add(Kind.Collision, key, lang);
			}
			Add(Kind.Info, "collInfo", lang);
			if (!string.IsNullOrEmpty(CollisionOriginalsInfo?.Invoke(lang)))
			{
				Add(Kind.Originals, "collOriginal", lang);
			}
			Manager.RegisterMenu(PreferenceSystemManager.MenuType.MainMenu);
			RenameMenu(lang);
		}

		private static void Add(Kind kind, string key, PointerL10n.Lang lang)
		{
			int index = TopLevel?.Count ?? -1;
			switch (kind)
			{
			case Kind.Label:
				Manager.AddLabel(PointerL10n.T(key, lang));
				break;
			case Kind.Info:
				Manager.AddInfo(PointerL10n.T(key, lang));
				break;
			case Kind.Originals:
				Manager.AddInfo(CollisionOriginalsInfo?.Invoke(lang) ?? "");
				break;
			case Kind.Toggle:
				Manager.AddOption(key, DefaultFor(key), new bool[2] { false, true }, ToggleStrings(key, lang));
				break;
			case Kind.Arm:
				Manager.AddOption(key, DefaultArm, ArmValues(), ArmStrings(lang));
				break;
			case Kind.Collision:
				Manager.AddOption(key, true, new bool[2] { false, true }, ToggleStrings(key, lang), (Action<bool>)delegate(bool v)
				{
					OnCollisionOption(key, v);
				});
				break;
			}
			if (index >= 0)
			{
				Elements.Add((index, new Spec
				{
					Kind = kind,
					Key = key
				}));
			}
		}

		public static bool GetBool(string key, bool fallback)
		{
			if (Manager == null)
			{
				return fallback;
			}
			return Manager.TryGet<bool>(key, out var value) ? value : fallback;
		}

		public static object DefaultOf(string key)
		{
			return Manager != null && Manager.Defaults != null && Manager.Defaults.TryGetValue(key, out object v) ? v : null;
		}

		public static void SetBool(string key, bool value)
		{
			Manager?.Set(key, value);
		}

		public static int GetInt(string key, int fallback)
		{
			if (Manager == null)
			{
				return fallback;
			}
			return Manager.TryGet<int>(key, out var value) ? value : fallback;
		}

		public static bool RegisteredDefault(string key) => DefaultFor(key);

		private static bool DefaultFor(string key)
		{
			return key switch
			{
				KeyFacing => DefaultFacing,
				KeyCentred => DefaultCentred,
				KeyZoom => DefaultZoom,
				KeyObstacles => DefaultObstacles,
				KeyWalkThrough => DefaultWalkThrough,
				Softcore.SoftcoreRules.Key => Softcore.SoftcoreRules.Default,
				_ when Array.IndexOf(CollisionMath.OptionKeys, key) >= 0 => true,
				_ => false,
			};
		}

		private static string ToggleLabelKey(string key)
		{
			return key switch
			{
				KeyFacing => "facing",
				KeyCentred => "centred",
				KeyZoom => "zoom",
				KeyObstacles => "obstacles",
				KeyWalkThrough => "walk",
				Softcore.SoftcoreRules.Key => "softcore",
				"collisionPlayers" => "collPlayers",
				"collisionCustomers" => "collCustomers",
				"collisionDoors" => "collDoors",
				"collisionBuilding" => "collBuilding",
				_ => key,
			};
		}

		private static string[] ToggleStrings(string key, PointerL10n.Lang lang)
		{
			string label = ToggleLabelKey(key);
			return new string[2]
			{
				PointerL10n.Toggle(label, value: false, lang),
				PointerL10n.Toggle(label, value: true, lang)
			};
		}

		private static int[] ArmValues()
		{
			int[] values = new int[PointerMath.MaxArm - PointerMath.MinArm + 1];
			for (int i = 0; i < values.Length; i++)
			{
				values[i] = PointerMath.MinArm + i;
			}
			return values;
		}

		private static string[] ArmStrings(PointerL10n.Lang lang)
		{
			int[] values = ArmValues();
			string[] strings = new string[values.Length];
			for (int i = 0; i < values.Length; i++)
			{
				strings[i] = PointerL10n.Arm(values[i], lang);
			}
			return strings;
		}

		/// <summary>
		/// PreferenceSystem copies texts into private element structs when the menu is built. The
		/// menu reads them again every time it opens, so updating those structs in place re-labels it.
		/// </summary>
		public static void Relabel(PointerL10n.Lang lang)
		{
			RenameMenu(lang);
			if (TopLevel == null)
			{
				return;
			}
			foreach ((int index, Spec spec) in Elements)
			{
				if (index < 0 || index >= TopLevel.Count)
				{
					continue;
				}
				object tuple = TopLevel[index];
				object data = tuple?.GetType().GetField("Item2")?.GetValue(tuple);
				if (data == null)
				{
					continue;
				}
				switch (spec.Kind)
				{
				case Kind.Label:
				case Kind.Info:
					data.GetType().GetField("Text", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.SetValue(data, PointerL10n.T(spec.Key, lang));
					break;
				case Kind.Originals:
					data.GetType().GetField("Text", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.SetValue(data, CollisionOriginalsInfo?.Invoke(lang) ?? "");
					break;
				case Kind.Toggle:
				case Kind.Collision:
					ReplaceStrings(data, ToggleStrings(spec.Key, lang));
					break;
				case Kind.Arm:
					ReplaceStrings(data, ArmStrings(lang));
					break;
				}
			}
		}

		public static string TextOf(string key)
		{
			if (TopLevel == null)
			{
				return null;
			}
			foreach ((int index, Spec spec) in Elements)
			{
				if (spec.Key != key || index < 0 || index >= TopLevel.Count)
				{
					continue;
				}
				object tuple = TopLevel[index];
				object data = tuple?.GetType().GetField("Item2")?.GetValue(tuple);
				return data?.GetType().GetField("Text", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(data) as string;
			}
			return null;
		}

		private static void ReplaceStrings(object optionData, string[] strings)
		{
			if (optionData.GetType().GetField("Strings", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(optionData) is List<string> list && list.Count == strings.Length)
			{
				for (int i = 0; i < strings.Length; i++)
				{
					list[i] = strings[i];
				}
			}
		}

		/// <summary>
		/// The button in PreferenceSystem's mod list shows the name given to the manager's constructor
		/// (English). PreferenceSystem keeps it in the private static
		/// <c>PreferenceSystemMenu&lt;MenuAction&gt;.RegisteredMenus[(topLevelTypeKey, typeof(MenuAction))]</c>
		/// and reads it on every redraw, so replacing that value renames the button the next time the list
		/// opens. The manager's own MOD_NAME (also its type key) is left alone. Fail-safe: the English name stays.
		/// </summary>
		private static void RenameMenu(PointerL10n.Lang lang)
		{
			try
			{
				IDictionary menus = RegisteredMenus();
				object topKey = Manager == null ? null : typeof(PreferenceSystemManager).GetField("_topLevelTypeKey", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(Manager);
				if (menus == null || !(topKey is Type top))
				{
					return;
				}
				string name = PointerL10n.T("menuName", lang);
				List<object> keys = new List<object>();
				foreach (object key in menus.Keys)
				{
					if (key is ValueTuple<Type, Type> k && k.Item1 == top)
					{
						keys.Add(key);
					}
				}
				foreach (object key in keys)
				{
					menus[key] = name;
				}
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[FreeBuild] Could not rename the options menu button: " + ex.Message);
			}
		}

		/// <summary>The menu button text PreferenceSystem shows for this mod (self-test), or null.</summary>
		public static string MenuButtonName()
		{
			IDictionary menus = RegisteredMenus();
			object topKey = Manager == null ? null : typeof(PreferenceSystemManager).GetField("_topLevelTypeKey", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(Manager);
			if (menus == null || !(topKey is Type top))
			{
				return null;
			}
			foreach (DictionaryEntry e in menus)
			{
				if (e.Key is ValueTuple<Type, Type> k && k.Item1 == top)
				{
					return e.Value as string;
				}
			}
			return null;
		}

		private static IDictionary RegisteredMenus()
		{
			Type open = typeof(PreferenceSystemManager).Assembly.GetType("PreferenceSystem.Menus.PreferenceSystemMenu`1");
			Type closed = open?.MakeGenericType(typeof(Kitchen.MenuAction));
			return closed?.GetField("RegisteredMenus", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(null) as IDictionary;
		}

		private static IList FindTopLevel(PreferenceSystemManager manager)
		{
			try
			{
				object stack = typeof(PreferenceSystemManager).GetField("_elements", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(manager);
				return stack?.GetType().GetMethod("Peek")?.Invoke(stack, null) as IList;
			}
			catch
			{
				return null;
			}
		}
	}
}
