using System;
using System.Collections.Generic;
using Kitchen;
using Kitchen.Layouts;
using PlateUpQoL.Builder.Pointer;
using UnityEngine;
using PlateUpQoL.Core.L10n;

namespace PlateUpQoL.Builder.Collision;

/// <summary>
/// Applies the shared <see cref="CollisionFlags"/> to this machine's physics. Every group that is off
/// is done with <c>Physics.IgnoreCollision</c> between the chefs' colliders and the other group's
/// colliders (never by disabling colliders, so vanilla's own collider switching keeps working and
/// switching back on restores exactly the vanilla state). Pairs are checked every
/// <see cref="ScanInterval"/> (building: every <see cref="BuildingScanInterval"/>) and only
/// re-applied when Unity no longer ignores them. A pair whose collider is inactive when its group is
/// switched back on is restored as soon as the collider is active again. Nothing is scanned while
/// every group is on (the default).
///
/// Building = appliances / furniture and the restaurant's walls, hatches and illusion walls (door
/// panels belong to the door group). With building collision off the chefs are kept inside the
/// playable area like with "walk through walls".
///
/// Reimplements (credited in README): No Teammate Collision (Workshop 3840849184), No Customer
/// Collision (3662813991) and Doors Get Out Of My Way (3818556776, see <see cref="DoorSwing"/>).
/// If one of those mods is still loaded and active it runs its group and this class leaves that
/// group alone (the host shares it as off, see <see cref="CollisionSession.Shared"/>).
/// </summary>
public sealed class CollisionRules : MonoBehaviour
{
	public const float ScanInterval = 0.25f;

	public const float BuildingScanInterval = 1f;

	public static CollisionRules Instance;

	/// <summary>Original mods found at start, indexed by <see cref="CollisionKind"/>.</summary>
	public static readonly bool[] OriginalLoaded = new bool[CollisionFlags.Count];

	public static readonly string[] OriginalNames = new string[CollisionFlags.Count];

	private readonly HashSet<(Collider, Collider)>[] Ignored = new HashSet<(Collider, Collider)>[CollisionFlags.Count]
	{
		new HashSet<(Collider, Collider)>(),
		new HashSet<(Collider, Collider)>(),
		new HashSet<(Collider, Collider)>(),
		new HashSet<(Collider, Collider)>()
	};

	public readonly DoorSwing Doors = new DoorSwing();

	/// <summary>
	/// Self-test: stand-in colliders treated as members of a group (index = <see cref="CollisionKind"/>;
	/// for <see cref="CollisionKind.Players"/> they form one extra chef). Same code path as real objects.
	/// </summary>
	public static readonly List<Collider>[] TestFakes = new List<Collider>[CollisionFlags.Count]
	{
		new List<Collider>(),
		new List<Collider>(),
		new List<Collider>(),
		new List<Collider>()
	};

	/// <summary>Pairs switched back on while a collider was inactive: restored once it is active again (value = group).</summary>
	private readonly Dictionary<(Collider, Collider), CollisionKind> PendingRestore = new Dictionary<(Collider, Collider), CollisionKind>();

	private readonly List<Collider> BuildingCache = new List<Collider>();

	private readonly bool[] Want = new bool[CollisionFlags.Count];

	private CollisionFlags Applied = CollisionFlags.Vanilla;

	private float NextScan;

	private float NextBuildingScan;

	/// <summary>NoTeammateCollision's config.json: false = "Disabled" / Enabled false.</summary>
	private static bool TeammateConfigActive = true;

	private static bool TeammateServiceOnly;

	private static bool EnsureHooked;

	private static float NextEnsure;

	private static bool Detected;

	public CollisionFlags AppliedFlags => Applied;

	public int PairCount(CollisionKind kind) => Ignored[(int)kind].Count;

	public int PendingCount => PendingRestore.Count;

	/// <summary>Self-test: pending pairs that involve <paramref name="c"/>.</summary>
	public int PendingWith(Collider c)
	{
		int n = 0;
		foreach ((Collider a, Collider b) in PendingRestore.Keys)
		{
			n += a == c || b == c ? 1 : 0;
		}
		return n;
	}

	/// <summary>Building collision is off here: keep the local chefs inside the playable area.</summary>
	public static bool BuildingOff => Instance != null && Instance.Want[(int)CollisionKind.Building];

	/// <summary>Pairs currently ignored for a group (self-test).</summary>
	public List<(Collider, Collider)> Pairs(CollisionKind kind) => new List<(Collider, Collider)>(Ignored[(int)kind]);

	/// <summary>Called from mod activation; the component is created once a menu or game scene exists.</summary>
	public static void Create()
	{
		if (EnsureHooked)
		{
			return;
		}
		EnsureHooked = true;
		Application.onBeforeRender += Ensure;
	}

	private static void Ensure()
	{
		if (Instance != null || Time.realtimeSinceStartup < NextEnsure)
		{
			return;
		}
		NextEnsure = Time.realtimeSinceStartup + 1f;
		if (GameInfo.CurrentScene == SceneType.Null && FindObjectOfType<MainMenuView>() == null)
		{
			return;
		}
		GameObject go = new GameObject("FreeBuild Collision");
		DontDestroyOnLoad(go);
		Instance = go.AddComponent<CollisionRules>();
	}

	/// <summary>Finds the original Workshop mods among the loaded assemblies (logged once).</summary>
	public static void DetectOriginals()
	{
		if (Detected)
		{
			return;
		}
		Detected = true;
		foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies())
		{
			string name;
			try
			{
				name = a.GetName().Name;
			}
			catch
			{
				continue;
			}
			CollisionKind? kind = CollisionMath.KindOfOriginal(name);
			if (kind.HasValue)
			{
				OriginalLoaded[(int)kind.Value] = true;
				OriginalNames[(int)kind.Value] = name;
				if (kind.Value == CollisionKind.Players)
				{
					ReadTeammateConfig();
				}
				Debug.LogWarning("[FreeBuild] Collision: original mod " + name + " is loaded" + (kind.Value == CollisionKind.Players ? " (config: " + (TeammateConfigActive ? (TeammateServiceOnly ? "ServiceOnly" : "Always") : "Disabled") + ")" : "") + ". While it is active it runs " + kind.Value + " collision and the " + kind.Value + " option of Restaurant Free Build is not applied on this machine.");
			}
		}
	}

	/// <summary>Same file and defaults as NoTeammateCollision's own ModConfig.</summary>
	private static void ReadTeammateConfig()
	{
		try
		{
			string mods = KitchenMods.FolderModSource.ModsFolder;
			string path = System.IO.Path.Combine(mods, "NoTeammateCollision", "config.json");
			if (!System.IO.File.Exists(path))
			{
				path = System.IO.Path.Combine(mods, "NoTeammateCollision.config.json");
			}
			if (!System.IO.File.Exists(path))
			{
				return;
			}
			TeammateConfig cfg = JsonUtility.FromJson<TeammateConfig>(System.IO.File.ReadAllText(path));
			if (cfg != null)
			{
				CollisionMath.TeammateMode(cfg.Enabled, cfg.Mode, out TeammateConfigActive, out TeammateServiceOnly);
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Collision: could not read NoTeammateCollision config, assuming active: " + ex.Message);
		}
	}

	[Serializable]
	private sealed class TeammateConfig
	{
		public bool Enabled = true;

		public string Mode = "Always";
	}

	/// <summary>Is the original mod of this group loaded and running its group right now (on this machine)?</summary>
	public static bool OriginalActive(CollisionKind kind)
	{
		if (!OriginalLoaded[(int)kind])
		{
			return false;
		}
		if (kind != CollisionKind.Players)
		{
			return true;
		}
		bool prep;
		try
		{
			prep = GameInfo.IsPreparationTime;
		}
		catch
		{
			prep = false;
		}
		return CollisionMath.TeammateActive(TeammateConfigActive, TeammateServiceOnly, prep);
	}

	/// <summary>
	/// Options menu line under the heading "collOriginal": the groups the original mods run on this
	/// machine, by their option names ("Players, Doors"), or null when no original mod is loaded.
	/// </summary>
	public static string OriginalsInfo(QolLang lang)
	{
		DetectOriginals();
		List<string> names = new List<string>();
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			if (OriginalLoaded[i])
			{
				names.Add(PointerL10n.T(Options.OptionLayout.ToggleLabelKey(CollisionMath.OptionKeys[i]), lang));
			}
		}
		return names.Count == 0 ? null : string.Join(PointerL10n.IsChinese(lang) ? "、" : ", ", names);
	}

	private void Awake()
	{
		DetectOriginals();
	}

	private void Update()
	{
		try
		{
			CollisionSync.Tick();
			CollisionFlags flags = CollisionSync.Effective;
			if (!flags.Equals(Applied) || Time.unscaledTime >= NextScan)
			{
				Maintain(flags);
			}
			Doors.Update(Want[(int)CollisionKind.Doors], Time.realtimeSinceStartup);
		}
		catch (Exception ex)
		{
			if (!LoggedError)
			{
				LoggedError = true;
				Debug.LogError("[FreeBuild] Collision update failed: " + ex);
			}
		}
	}

	private bool LoggedError;

	private void OnDestroy()
	{
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			Want[i] = false;
		}
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			Restore((CollisionKind)i, handover: false);
		}
		Doors.ReleaseAll();
		if (Instance == this)
		{
			Instance = null;
		}
	}

	/// <summary>Brings this machine's physics in line with <paramref name="flags"/> (also used by the self-test; <paramref name="force"/> = rescan the building now).</summary>
	public void Maintain(CollisionFlags flags, bool force = false)
	{
		bool changed = force || !flags.Equals(Applied);
		Applied = flags;
		float now = Time.unscaledTime;
		NextScan = now + ScanInterval;
		bool[] active = new bool[CollisionFlags.Count];
		bool any = false;
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			active[i] = OriginalActive((CollisionKind)i);
			Want[i] = CollisionMath.WantIgnored(flags, (CollisionKind)i, active[i]);
			any |= Want[i];
		}
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			if (!Want[i])
			{
				// An original mod that just became active keeps these pairs ignored itself.
				Restore((CollisionKind)i, handover: active[i]);
			}
		}
		if (any)
		{
			Apply(now, changed);
		}
		ProcessPending();
	}

	private void Apply(float now, bool changed)
	{
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			// Destroyed customers / appliances leave dead pairs behind.
			Ignored[i].RemoveWhere(((Collider, Collider) p) => p.Item1 == null || p.Item2 == null);
		}
		List<List<Collider>> players = PlayerColliders();
		if (players.Count == 0)
		{
			return;
		}
		if (Want[(int)CollisionKind.Players])
		{
			List<List<Collider>> chefs = new List<List<Collider>>(players);
			if (TestFakes[(int)CollisionKind.Players].Count > 0)
			{
				chefs.Add(TestFakes[(int)CollisionKind.Players]);
			}
			for (int a = 0; a < chefs.Count; a++)
			{
				for (int b = a + 1; b < chefs.Count; b++)
				{
					IgnoreAll(CollisionKind.Players, chefs[a], chefs[b]);
				}
			}
		}
		List<Collider> others = new List<Collider>();
		if (Want[(int)CollisionKind.Customers])
		{
			others.Clear();
			foreach (CustomerView view in FindObjectsOfType<CustomerView>())
			{
				AddSolid(others, view);
			}
			others.AddRange(TestFakes[(int)CollisionKind.Customers]);
			IgnoreWithPlayers(CollisionKind.Customers, players, others);
		}
		if (Want[(int)CollisionKind.Doors])
		{
			others.Clear();
			Doors.CollectColliders(others, Time.realtimeSinceStartup);
			others.AddRange(TestFakes[(int)CollisionKind.Doors]);
			IgnoreWithPlayers(CollisionKind.Doors, players, others);
		}
		if (Want[(int)CollisionKind.Building] && (changed || now >= NextBuildingScan || TestFakes[(int)CollisionKind.Building].Count > 0))
		{
			// Hundreds of colliders on a big restaurant: scanned once a second, not every 0.25 s.
			NextBuildingScan = now + BuildingScanInterval;
			BuildingColliders(BuildingCache);
			BuildingCache.AddRange(TestFakes[(int)CollisionKind.Building]);
			IgnoreWithPlayers(CollisionKind.Building, players, BuildingCache);
		}
	}

	/// <summary>Appliances / furniture plus walls, hatches and illusion walls; door parts are left to the door group.</summary>
	public static void BuildingColliders(List<Collider> list)
	{
		list.Clear();
		foreach (ApplianceView view in FindObjectsOfType<ApplianceView>())
		{
			AddSolid(list, view);
		}
		HashSet<Collider> doorParts = new HashSet<Collider>();
		foreach (DoorController door in FindObjectsOfType<DoorController>())
		{
			if (door == null)
			{
				continue;
			}
			if (door.Collider != null)
			{
				doorParts.Add(door.Collider);
			}
			foreach (Collider c in door.GetComponentsInChildren<Collider>(includeInactive: true))
			{
				doorParts.Add(c);
			}
		}
		foreach (Collider c in LocalPointer.WallColliders())
		{
			if (c != null && !doorParts.Contains(c) && !IsDoorPart(c))
			{
				list.Add(c);
			}
		}
	}

	private static bool IsDoorPart(Collider c)
	{
		for (Transform t = c.transform; t != null; t = t.parent)
		{
			if (t.GetComponent<DoorController>() != null)
			{
				return true;
			}
			if (t.GetComponent<LayoutView>() != null)
			{
				return false;
			}
		}
		return false;
	}

	/// <summary>Non-trigger colliders of every chef (local and remote), one list per chef.</summary>
	public static List<List<Collider>> PlayerColliders()
	{
		List<List<Collider>> result = new List<List<Collider>>();
		foreach (PlayerView view in FindObjectsOfType<PlayerView>())
		{
			List<Collider> list = new List<Collider>();
			AddSolid(list, view);
			if (list.Count > 0)
			{
				result.Add(list);
			}
		}
		return result;
	}

	public static void AddSolid(List<Collider> list, Component root)
	{
		if (root == null || !root.gameObject.activeInHierarchy)
		{
			return;
		}
		foreach (Collider c in root.GetComponentsInChildren<Collider>())
		{
			if (c != null && !c.isTrigger)
			{
				list.Add(c);
			}
		}
	}

	public static bool Usable(Collider c)
	{
		return c != null && c.enabled && c.gameObject.activeInHierarchy;
	}

	private void IgnoreWithPlayers(CollisionKind kind, List<List<Collider>> players, List<Collider> others)
	{
		foreach (List<Collider> p in players)
		{
			IgnoreAll(kind, p, others);
		}
	}

	private void IgnoreAll(CollisionKind kind, List<Collider> a, List<Collider> b)
	{
		HashSet<(Collider, Collider)> set = Ignored[(int)kind];
		foreach (Collider x in a)
		{
			if (!Usable(x))
			{
				continue;
			}
			foreach (Collider y in b)
			{
				if (x == y || !Usable(y))
				{
					continue;
				}
				// Only touch PhysX when Unity does not ignore the pair yet (new collider, or it was reset).
				if (!Physics.GetIgnoreCollision(x, y))
				{
					Physics.IgnoreCollision(x, y, ignore: true);
				}
				set.Add((x, y));
				if (PendingRestore.Count > 0)
				{
					PendingRestore.Remove((x, y));
				}
			}
		}
	}

	/// <summary>
	/// Switches a group back on: every pair this class ignored collides again, unless another group or
	/// walk-through still wants it ignored. Pairs with an inactive collider wait in
	/// <see cref="PendingRestore"/>. <paramref name="handover"/>: an original mod took the group over
	/// and keeps the pairs ignored, so only the records are dropped.
	/// </summary>
	private void Restore(CollisionKind kind, bool handover)
	{
		HashSet<(Collider, Collider)> set = Ignored[(int)kind];
		if (set.Count == 0)
		{
			return;
		}
		foreach ((Collider a, Collider b) in set)
		{
			if (handover || a == null || b == null || HeldByOther(kind, a, b))
			{
				continue;
			}
			if (Usable(a) && Usable(b))
			{
				Physics.IgnoreCollision(a, b, ignore: false);
			}
			else
			{
				PendingRestore[(a, b)] = kind;
			}
		}
		set.Clear();
	}

	/// <summary>Restores pending pairs whose colliders are active again (each Maintain).</summary>
	private void ProcessPending()
	{
		if (PendingRestore.Count == 0)
		{
			return;
		}
		List<(Collider, Collider)> done = new List<(Collider, Collider)>();
		foreach (KeyValuePair<(Collider, Collider), CollisionKind> kv in PendingRestore)
		{
			(Collider a, Collider b) = kv.Key;
			if (a == null || b == null)
			{
				done.Add(kv.Key);
				continue;
			}
			if (Want[(int)kv.Value])
			{
				continue; // its group is off again: IgnoreAll claims it once the collider is active
			}
			if (HeldByOther(kv.Value, a, b))
			{
				done.Add(kv.Key);
				continue;
			}
			if (Usable(a) && Usable(b))
			{
				Physics.IgnoreCollision(a, b, ignore: false);
				done.Add(kv.Key);
			}
		}
		foreach ((Collider, Collider) p in done)
		{
			PendingRestore.Remove(p);
		}
	}

	private bool HeldByOther(CollisionKind kind, Collider a, Collider b)
	{
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			if (i != (int)kind && Want[i] && (Ignored[i].Contains((a, b)) || Ignored[i].Contains((b, a))))
			{
				return true;
			}
		}
		LocalPointer lp = LocalPointer.Instance;
		return lp != null && (lp.WalkThroughOwns(a, b) || lp.WalkThroughOwns(b, a));
	}

	/// <summary>True when a group that is off right now keeps this pair ignored (walk-through must not restore it).</summary>
	public bool Holds(Collider a, Collider b)
	{
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			if (Want[i] && (Ignored[i].Contains((a, b)) || Ignored[i].Contains((b, a))))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>Self-test: is the pair currently ignored by Unity?</summary>
	public static bool PhysicsIgnores(Collider a, Collider b)
	{
		return Physics.GetIgnoreCollision(a, b);
	}
}
