using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using PreferenceSystem;
using RestaurantFreeBuild.CameraControl;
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
			Debug.Log("[FreeBuild] Pointer options registered with PreferenceSystem.");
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
	/// Everything that touches PreferenceSystem types lives here, so a missing PreferenceSystem
	/// only fails these calls (caught above) instead of the whole mod.
	/// The menu is split into pages (<see cref="OptionLayout"/>) with PreferenceSystem's own
	/// sub-menus (<c>AddSubmenu</c> … <c>SubmenuDone</c>; every page gets PreferenceSystem's Back button).
	/// </summary>
	private static class Backend
	{
		/// <summary>One menu line: the element list it lives in (top page or a sub-page) and its index there.</summary>
		private struct Entry
		{
			public IList List;

			public int Index;

			public OptionItem Item;
		}

		private static PreferenceSystemManager Manager;

		private static readonly List<Entry> Entries = new List<Entry>();

		/// <summary>Element list of every page ("" = top page), the same lists the menus read when they open.</summary>
		private static readonly Dictionary<string, IList> PageLists = new Dictionary<string, IList>();

		public static void Build(PointerL10n.Lang lang)
		{
			Manager = new PreferenceSystemManager(ModGuid, ModName);
			PageLists[""] = CurrentList();
			foreach (OptionItem item in OptionLayout.Top)
			{
				if (item.Kind != OptionKind.Page)
				{
					Add(item, lang);
					continue;
				}
				OptionPage page = OptionLayout.Page(item.Key);
				Add(item, lang);
				PageLists[page.Id] = CurrentList();
				foreach (OptionItem inner in page.Items)
				{
					Add(inner, lang);
				}
				Manager.SubmenuDone();
			}
			// Build-8's build-mode centring: no menu option any more, kept as a hidden property so the
			// stored value loads (and is migrated to Map) instead of warning about an unknown key.
			Manager.AddProperty(OptionLayout.KeyCentreBuild, (int)CentreSetting.Map);
			Manager.RegisterMenu(PreferenceSystemManager.MenuType.MainMenu);
			RenameMenu(lang);
		}

		private static string PageButtonText(string pageId, PointerL10n.Lang lang)
		{
			return PointerL10n.T(OptionLayout.Page(pageId)?.ButtonKey ?? pageId, lang);
		}

		private static void Add(OptionItem item, PointerL10n.Lang lang)
		{
			IList list = CurrentList();
			string key = item.Key;
			if (item.IsOption)
			{
				// Vanilla style: the option's name as a label above a box that shows only the value.
				OptionItem name = new OptionItem(OptionKind.Label, OptionLayout.NameKey(item));
				Record(list, list?.Count ?? -1, name);
				Manager.AddLabel(PointerL10n.T(name.Key, lang));
			}
			int index = list?.Count ?? -1;
			switch (item.Kind)
			{
			case OptionKind.Label:
				Manager.AddLabel(PointerL10n.T(key, lang));
				break;
			case OptionKind.Info:
				Manager.AddInfo(PointerL10n.T(key, lang));
				break;
			case OptionKind.Originals:
				if (string.IsNullOrEmpty(CollisionOriginalsInfo?.Invoke(lang)))
				{
					return;
				}
				Manager.AddInfo(OriginalsText(key, lang));
				break;
			case OptionKind.Page:
				// Opens the page's own element list; everything added until SubmenuDone goes there.
				Manager.AddSubmenu(PageButtonText(key, lang), key);
				break;
			case OptionKind.Toggle:
				Manager.AddOption(key, DefaultFor(key), new bool[2] { false, true }, ToggleStrings(key, lang));
				break;
			case OptionKind.Arm:
				Manager.AddOption(key, DefaultArm, ArmValues(), ArmStrings(lang));
				break;
			case OptionKind.Collision:
				Manager.AddOption(key, true, new bool[2] { false, true }, ToggleStrings(key, lang), (Action<bool>)delegate(bool v)
				{
					OnCollisionOption(key, v);
				});
				break;
			case OptionKind.Centre:
				Manager.AddOption(key, (int)CentreMath.Default(ModeOf(key)), new int[3] { 0, 1, 2 }, CentreStrings(lang));
				break;
			}
			Record(list, index, item);
		}

		private static void Record(IList list, int index, OptionItem item)
		{
			if (list != null && index >= 0)
			{
				Entries.Add(new Entry
				{
					List = list,
					Index = index,
					Item = item
				});
			}
		}

		/// <summary>Original-mod element: heading + the groups the original mods run.</summary>
		private static string OriginalsText(string key, PointerL10n.Lang lang)
		{
			return OptionLayout.OriginalsText(PointerL10n.T(key, lang), CollisionOriginalsInfo?.Invoke(lang) ?? "");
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

		public static void SetInt(string key, int value)
		{
			Manager?.Set(key, value);
		}

		private static CameraMode ModeOf(string key)
		{
			foreach (CameraMode mode in CentreMath.Modes)
			{
				if (CentreMath.Key(mode) == key)
				{
					return mode;
				}
			}
			return CameraMode.Normal;
		}

		/// <summary>Values of a centring option: Auto / Map / Player (stored 0 / 1 / 2).</summary>
		private static string[] CentreStrings(PointerL10n.Lang lang)
		{
			string[] strings = new string[OptionLayout.CentreValueKeys.Length];
			for (int i = 0; i < strings.Length; i++)
			{
				strings[i] = PointerL10n.T(OptionLayout.CentreValueKeys[i], lang);
			}
			return strings;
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
				OptionLayout.KeyItemSwap => ItemSwap.ItemSwapRules.DefaultOn,
				Softcore.SoftcoreRules.Key => Softcore.SoftcoreRules.Default,
				DayEnd.DayEndRules.Key => DayEnd.DayEndRules.Default,
				_ when Array.IndexOf(CollisionMath.OptionKeys, key) >= 0 => true,
				_ => false,
			};
		}

		/// <summary>Values of an on / off option (its name is the label above it).</summary>
		private static string[] ToggleStrings(string key, PointerL10n.Lang lang)
		{
			return new string[2]
			{
				PointerL10n.T("off", lang),
				PointerL10n.T("on", lang)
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

		private static object DataOf(Entry e)
		{
			if (e.List == null || e.Index < 0 || e.Index >= e.List.Count)
			{
				return null;
			}
			object tuple = e.List[e.Index];
			return tuple?.GetType().GetField("Item2")?.GetValue(tuple);
		}

		private static FieldInfo FieldOf(object data, string name)
		{
			return data?.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		}

		/// <summary>
		/// PreferenceSystem copies texts into private element structs when the menu is built. The
		/// menus read them again every time they open, so updating those structs in place re-labels
		/// them (top page, page buttons and every sub-page).
		/// </summary>
		public static void Relabel(PointerL10n.Lang lang)
		{
			RenameMenu(lang);
			foreach (Entry e in Entries)
			{
				object data = DataOf(e);
				if (data == null)
				{
					continue;
				}
				switch (e.Item.Kind)
				{
				case OptionKind.Label:
				case OptionKind.Info:
					FieldOf(data, "Text")?.SetValue(data, PointerL10n.T(e.Item.Key, lang));
					break;
				case OptionKind.Originals:
					FieldOf(data, "Text")?.SetValue(data, OriginalsText(e.Item.Key, lang));
					break;
				case OptionKind.Page:
					FieldOf(data, "ButtonText")?.SetValue(data, PageButtonText(e.Item.Key, lang));
					break;
				case OptionKind.Toggle:
				case OptionKind.Collision:
					ReplaceStrings(data, ToggleStrings(e.Item.Key, lang));
					break;
				case OptionKind.Arm:
					ReplaceStrings(data, ArmStrings(lang));
					break;
				case OptionKind.Centre:
					ReplaceStrings(data, CentreStrings(lang));
					break;
				}
			}
		}

		/// <summary>Shown text of the first label / info line / page button registered under <paramref name="key"/>.</summary>
		public static string TextOf(string key)
		{
			foreach (Entry e in Entries)
			{
				if (e.Item.Key != key || e.Item.IsOption)
				{
					continue;
				}
				object data = DataOf(e);
				return (FieldOf(data, "Text") ?? FieldOf(data, "ButtonText"))?.GetValue(data) as string;
			}
			return null;
		}

		/// <summary>Self-test: what PreferenceSystem actually holds for each page.</summary>
		public static MenuReport Report()
		{
			MenuReport r = new MenuReport();
			foreach (KeyValuePair<string, IList> page in PageLists)
			{
				r.PageElements[page.Key] = page.Value?.Count ?? -1;
				if (page.Value == null)
				{
					continue;
				}
				foreach (object tuple in page.Value)
				{
					object kind = tuple?.GetType().GetField("Item1")?.GetValue(tuple);
					object data = tuple?.GetType().GetField("Item2")?.GetValue(tuple);
					string k = FieldOf(data, "Key")?.GetValue(data) as string;
					if (k != null && FieldOf(data, "Strings") != null)
					{
						r.KeyCounts[k] = (r.KeyCounts.TryGetValue(k, out int n) ? n : 0) + 1;
						r.KeyPage[k] = page.Key;
					}
					if (page.Key == "" && kind != null && kind.ToString() == "SubmenuButton")
					{
						r.PageButtons.Add(FieldOf(data, "ButtonText")?.GetValue(data) as string);
					}
				}
			}
			try
			{
				object prefs = typeof(PreferenceSystemManager).GetField("_prefManager", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(Manager);
				r.SavedFile = FieldOf(prefs, "preferenceFilePath")?.GetValue(prefs) as string;
				if (!string.IsNullOrEmpty(r.SavedFile) && System.IO.File.Exists(r.SavedFile))
				{
					r.Saved = ParseSaved(System.IO.File.ReadAllText(r.SavedFile));
				}
			}
			catch (Exception ex)
			{
				r.SavedError = ex.GetType().Name + ": " + ex.Message;
			}
			foreach (string key in OptionLayout.AllKeys())
			{
				bool isInt = key == KeyArm || Array.IndexOf(OptionLayout.CentreKeys, key) >= 0;
				r.Current[key] = isInt ? (Manager != null && Manager.TryGet<int>(key, out int n) ? n.ToString() : null) : (Manager != null && Manager.TryGet<bool>(key, out bool b) ? b.ToString() : null);
			}
			return r;
		}

		/// <summary>PreferenceSystem's saved file: a JSON list of { Key, Value, Type } (values as strings).</summary>
		private static Dictionary<string, string> ParseSaved(string json)
		{
			Dictionary<string, string> saved = new Dictionary<string, string>();
			foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(json ?? "", "\\{[^{}]*\\}"))
			{
				System.Text.RegularExpressions.Match k = System.Text.RegularExpressions.Regex.Match(m.Value, "\"Key\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
				System.Text.RegularExpressions.Match v = System.Text.RegularExpressions.Regex.Match(m.Value, "\"Value\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
				if (k.Success && v.Success)
				{
					saved[k.Groups[1].Value] = v.Groups[1].Value;
				}
			}
			return saved;
		}

		private static void ReplaceStrings(object optionData, string[] strings)
		{
			if (FieldOf(optionData, "Strings")?.GetValue(optionData) is List<string> list && list.Count == strings.Length)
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

		public static Type TopMenuType()
		{
			return Manager == null ? null : typeof(PreferenceSystemManager).GetField("_topLevelTypeKey", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(Manager) as Type;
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

		/// <summary>The element list PreferenceSystem is adding to right now (top page or the open sub-page).</summary>
		private static IList CurrentList()
		{
			try
			{
				object stack = typeof(PreferenceSystemManager).GetField("_elements", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(Manager);
				return stack?.GetType().GetMethod("Peek")?.Invoke(stack, null) as IList;
			}
			catch
			{
				return null;
			}
		}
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
