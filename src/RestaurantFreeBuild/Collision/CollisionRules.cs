using System;
using System.Collections.Generic;
using Kitchen;
using RestaurantFreeBuild.Pointer;
using UnityEngine;

namespace RestaurantFreeBuild.Collision;

/// <summary>
/// Applies the shared <see cref="CollisionFlags"/> to this machine's physics. Every group that is off
/// is done with <c>Physics.IgnoreCollision</c> between the chefs' colliders and the other group's
/// colliders (never by disabling colliders, so vanilla's own collider switching keeps working and
/// switching back on restores exactly the vanilla state). Pairs are re-applied every
/// <see cref="ScanInterval"/> because Unity forgets them when a collider is deactivated. Nothing
/// is scanned while every group is on (the default).
///
/// Reimplements (credited in README): No Teammate Collision (Workshop 3840849184), No Customer
/// Collision (3662813991) and Doors Get Out Of My Way (3818556776, see <see cref="DoorSwing"/>).
/// If one of those mods is still loaded it owns its group and this class leaves that group alone.
/// </summary>
public sealed class CollisionRules : MonoBehaviour
{
	public const float ScanInterval = 0.25f;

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

	private CollisionFlags Applied = CollisionFlags.Vanilla;

	private float NextScan;

	private static bool EnsureHooked;

	private static float NextEnsure;

	private static bool Detected;

	public CollisionFlags AppliedFlags => Applied;

	public int PairCount(CollisionKind kind) => Ignored[(int)kind].Count;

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
				Debug.LogWarning("[FreeBuild] Collision: original mod " + name + " is loaded. It keeps " + kind.Value + " collision off on its own; the " + kind.Value + " option of Restaurant Free Build is ignored while it is installed (unsubscribe it to use the option).");
			}
		}
	}

	/// <summary>Info line for the options menu, or null when no original mod is loaded.</summary>
	public static string OriginalsInfo()
	{
		DetectOriginals();
		List<string> names = new List<string>();
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			if (OriginalLoaded[i])
			{
				names.Add(OriginalNames[i]);
			}
		}
		return names.Count == 0 ? null : UiText.Format("ptr.collOriginal", string.Join(", ", names));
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
			Doors.Update(CollisionMath.WantIgnored(flags, CollisionKind.Doors, OriginalLoaded[(int)CollisionKind.Doors]), Time.realtimeSinceStartup);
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
			Restore((CollisionKind)i);
		}
		Doors.ReleaseAll();
		if (Instance == this)
		{
			Instance = null;
		}
	}

	/// <summary>Brings this machine's physics in line with <paramref name="flags"/> (also used by the self-test).</summary>
	public void Maintain(CollisionFlags flags)
	{
		Applied = flags;
		NextScan = Time.unscaledTime + ScanInterval;
		bool[] want = new bool[CollisionFlags.Count];
		bool any = false;
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			want[i] = CollisionMath.WantIgnored(flags, (CollisionKind)i, OriginalLoaded[i]);
			any |= want[i];
		}
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			if (!want[i])
			{
				Restore((CollisionKind)i);
			}
		}
		if (!any)
		{
			return;
		}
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
		if (want[(int)CollisionKind.Players])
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
		if (want[(int)CollisionKind.Customers])
		{
			others.Clear();
			foreach (CustomerView view in FindObjectsOfType<CustomerView>())
			{
				AddSolid(others, view);
			}
			others.AddRange(TestFakes[(int)CollisionKind.Customers]);
			IgnoreWithPlayers(CollisionKind.Customers, players, others);
		}
		if (want[(int)CollisionKind.Doors])
		{
			others.Clear();
			Doors.CollectColliders(others, Time.realtimeSinceStartup);
			others.AddRange(TestFakes[(int)CollisionKind.Doors]);
			IgnoreWithPlayers(CollisionKind.Doors, players, others);
		}
		if (want[(int)CollisionKind.Appliances])
		{
			others.Clear();
			foreach (ApplianceView view in FindObjectsOfType<ApplianceView>())
			{
				AddSolid(others, view);
			}
			others.AddRange(TestFakes[(int)CollisionKind.Appliances]);
			IgnoreWithPlayers(CollisionKind.Appliances, players, others);
		}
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
				Physics.IgnoreCollision(x, y, ignore: true);
				set.Add((x, y));
			}
		}
	}

	/// <summary>Switches a group back on: every pair this class ignored collides again (unless another group or walk-through still wants it ignored).</summary>
	private void Restore(CollisionKind kind)
	{
		HashSet<(Collider, Collider)> set = Ignored[(int)kind];
		if (set.Count == 0)
		{
			return;
		}
		foreach ((Collider a, Collider b) in set)
		{
			if (!Usable(a) || !Usable(b) || StillWanted(kind, a, b))
			{
				continue;
			}
			Physics.IgnoreCollision(a, b, ignore: false);
		}
		set.Clear();
	}

	private bool StillWanted(CollisionKind kind, Collider a, Collider b)
	{
		for (int i = 0; i < CollisionFlags.Count; i++)
		{
			if (i != (int)kind && CollisionMath.WantIgnored(Applied, (CollisionKind)i, OriginalLoaded[i]) && (Ignored[i].Contains((a, b)) || Ignored[i].Contains((b, a))))
			{
				return true;
			}
		}
		LocalPointer lp = LocalPointer.Instance;
		return lp != null && (lp.WalkThroughOwns(a, b) || lp.WalkThroughOwns(b, a));
	}

	/// <summary>Self-test: is the pair currently ignored by Unity?</summary>
	public static bool PhysicsIgnores(Collider a, Collider b)
	{
		return Physics.GetIgnoreCollision(a, b);
	}
}
