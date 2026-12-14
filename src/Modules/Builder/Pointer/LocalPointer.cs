using System.Collections.Generic;
using Controllers;
using HarmonyLib;
using Kitchen;
using Platforms;
using PlateUpQoL.Builder.CameraControl;
using PlateUpQoL.Builder.Options;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PlateUpQoL.Builder.Pointer;

/// <summary>Tracks PlayerView instances (the local ones drive facing, camera and pointer messages).</summary>
public static class LocalPlayers
{
	private static readonly HashSet<PlayerView> Views = new HashSet<PlayerView>();

	private static readonly List<PlayerView> Dead = new List<PlayerView>();

	/// <summary>Field accessors live in their own class so a renamed field cannot break the PlayerView.Update postfix.</summary>
	private static class Refs
	{
		public static readonly AccessTools.FieldRef<PlayerView, bool> IsMine = AccessTools.FieldRefAccess<PlayerView, bool>("IsMyPlayer");

		public static readonly AccessTools.FieldRef<PlayerView, PlayerView.ViewData> Data = AccessTools.FieldRefAccess<PlayerView, PlayerView.ViewData>("Data");

		public static readonly AccessTools.FieldRef<PlayerView, PlayerMovementComponent> Movement = AccessTools.FieldRefAccess<PlayerView, PlayerMovementComponent>("PlayerMovementComp");
	}

	private static bool Broken;

	public static void Postfix(PlayerView __instance)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		Views.Add(__instance);
	}

	public static List<PlayerView> Local()
	{
		List<PlayerView> list = new List<PlayerView>();
		foreach (PlayerView view in Views)
		{
			if (view == null)
			{
				Dead.Add(view);
			}
			else if (view.isActiveAndEnabled && !Broken && IsMine(view))
			{
				list.Add(view);
			}
		}
		if (Dead.Count > 0)
		{
			foreach (PlayerView view in Dead)
			{
				Views.Remove(view);
			}
			Dead.Clear();
		}
		return list;
	}

	private static bool IsMine(PlayerView view)
	{
		try
		{
			return Refs.IsMine(view);
		}
		catch (System.Exception ex)
		{
			Broken = true;
			Debug.LogError("[FreeBuild] Pointer: PlayerView fields not found, pointer features disabled: " + ex.Message);
			return false;
		}
	}

	public static int PlayerId(PlayerView view)
	{
		return Refs.Data(view).PlayerID;
	}

	public static bool IsPaused(PlayerView view)
	{
		return Refs.Data(view).IsPaused;
	}

	public static PlayerMovementComponent Movement(PlayerView view)
	{
		return Refs.Movement(view);
	}

	public static Vector3 Position(PlayerView view)
	{
		PlayerMovementComponent movement = Movement(view);
		return movement != null ? movement.GetCurrentPosition() : view.transform.position;
	}

	public static bool TryAverageLocalPosition(out Vector3 position)
	{
		position = Vector3.zero;
		int count = 0;
		foreach (PlayerView view in Local())
		{
			position += Position(view);
			count++;
		}
		if (count == 0)
		{
			return false;
		}
		position /= (float)count;
		return true;
	}
}

/// <summary>
/// Local driver: projects the mouse onto the world every frame, publishes each local
/// keyboard player's pointer state to the host, keeps walk-through-walls collisions in sync and
/// keeps walking players inside the playable bounds.
/// </summary>
public sealed class LocalPointer : MonoBehaviour
{
	/// <summary>Height of the "counter top" plane used to pick tall appliances.</summary>
	public const float TopPlaneY = 0.8f;

	public static LocalPointer Instance;

	/// <summary>Self-test: replaces the mouse with fixed world points.</summary>
	public static Vector3? TestGround;

	public static Vector3? TestTop;

	/// <summary>Self-test: treat every local player as keyboard + mouse.</summary>
	public static bool TestForceKeyboard;

	public bool HasPointer;

	public Vector3 Ground;

	public Vector3 Top;

	public bool InputBlocked;

	public int WallPairsIgnored => Ignored.Count;

	/// <summary>True when walk-through-walls currently keeps this (chef, wall) pair ignored.</summary>
	public bool WalkThroughOwns(Collider player, Collider wall) => WalkApplied && Ignored.Contains((player, wall));

	private readonly HashSet<(Collider player, Collider wall)> Ignored = new HashSet<(Collider, Collider)>();

	private float NextWalkScan;

	private bool WalkApplied;

	private float NextLanguageCheck;

	private static bool EnsureHooked;

	private static float NextEnsure;

	/// <summary>
	/// Called from mod activation. A GameObject created there is destroyed by the boot sequence
	/// before it ever updates, so the component is created (and re-created if it gets destroyed)
	/// from a render callback once the title screen or a game scene exists.
	/// </summary>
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
		if (GameInfo.CurrentScene == SceneType.Null && Object.FindObjectOfType<MainMenuView>() == null)
		{
			return;
		}
		GameObject go = new GameObject("FreeBuild Pointer");
		Object.DontDestroyOnLoad(go);
		Instance = go.AddComponent<LocalPointer>();
		go.AddComponent<PointerCamera>();
		Debug.Log("[FreeBuild] Pointer component created (scene " + GameInfo.CurrentScene + ")");
	}

	private void Update()
	{
		// Registered on the first frame, after every mod (PreferenceSystem included) has activated.
		PointerOptions.Register();
		UpdatePointer();
		InputBlocked = SafeLocalInputBlocked();
		PublishLocalPlayers();
		MaintainWalkThrough(force: false);
		if (Time.unscaledTime >= NextLanguageCheck)
		{
			NextLanguageCheck = Time.unscaledTime + 1f;
			PointerOptions.RefreshLanguage();
		}
	}

	private void FixedUpdate()
	{
		// Walls do not stop the chef with walk-through or with the shared building collision off.
		if (!PointerOptions.WalkThroughWalls && !Collision.CollisionRules.BuildingOff)
		{
			return;
		}
		Bounds bounds;
		try
		{
			bounds = GameInfo.GetCurrentPlayableBounds(expand_slightly: false, contract_slightly: true);
		}
		catch
		{
			return;
		}
		if (bounds.size.x <= 0.1f || bounds.size.z <= 0.1f)
		{
			return;
		}
		foreach (PlayerView view in LocalPlayers.Local())
		{
			Rigidbody body = FacingPatch.Body(LocalPlayers.Movement(view));
			if (body == null)
			{
				continue;
			}
			Vector3 p = body.position;
			Vector3 flat = new Vector3(p.x, bounds.center.y, p.z);
			if (!bounds.Contains(flat))
			{
				Vector3 c = bounds.ClosestPoint(flat);
				body.position = new Vector3(c.x, p.y, c.z);
				body.velocity = Vector3.zero;
			}
		}
	}

	/// <summary>
	/// Pointer facing and pointer targeting are suspended while the in-map layout editor is open:
	/// the mouse belongs to the editor then (the host sees Active = false and keeps vanilla targeting).
	/// </summary>
	public static bool Suspended => EditMode.IsActive;

	public static bool IsKeyboard(int playerId)
	{
		if (TestForceKeyboard)
		{
			return true;
		}
		BaseInputSource source = InputSourceIdentifier.DefaultInputSource;
		return source != null && (source.GetCurrentController(playerId) & ControllerType.Keyboard) != 0;
	}

	/// <summary>Used by the facing patch: where this local player should look, if pointer facing applies.</summary>
	public static bool TryGetFacingTarget(int playerId, out Vector3 target)
	{
		target = default(Vector3);
		LocalPointer p = Instance;
		if (p == null || !p.HasPointer || p.InputBlocked || Suspended || Crane.CraneClient.IsLocalCrane(playerId) || !PointerOptions.FacingPointer || !IsKeyboard(playerId))
		{
			return false;
		}
		target = p.Ground;
		return true;
	}

	public PointerState BuildState(int playerId)
	{
		return new PointerState
		{
			PlayerId = playerId,
			Active = HasPointer && !Suspended && !Crane.CraneClient.IsLocalCrane(playerId) && PointerOptions.FacingPointer && IsKeyboard(playerId),
			GroundX = Ground.x,
			GroundZ = Ground.z,
			TopX = Top.x,
			TopZ = Top.z,
			Arm = PointerOptions.ArmLength,
			Obstacles = PointerOptions.Obstacles,
			WalkThrough = PointerOptions.WalkThroughWalls,
			PingAtPointer = PointerOptions.PingAtPointer
		};
	}

	private void UpdatePointer()
	{
		if (TestGround.HasValue)
		{
			Ground = TestGround.Value;
			Top = TestTop ?? Ground;
			HasPointer = true;
			return;
		}
		UnityEngine.Camera cam = UnityEngine.Camera.main;
		if (cam == null)
		{
			HasPointer = false;
			return;
		}
		if (UiBlockers.PointerOverUi())
		{
			return;
		}
		Vector2 mouse = MousePosition();
		Ray ray = cam.ScreenPointToRay(new Vector3(mouse.x, mouse.y, 0f));
		if (!PointerMath.RayPlaneY(ray.origin.x, ray.origin.y, ray.origin.z, ray.direction.x, ray.direction.y, ray.direction.z, 0f, out var gx, out var gz))
		{
			return;
		}
		Ground = new Vector3(gx, 0f, gz);
		Top = PointerMath.RayPlaneY(ray.origin.x, ray.origin.y, ray.origin.z, ray.direction.x, ray.direction.y, ray.direction.z, TopPlaneY, out var tx, out var tz) ? new Vector3(tx, 0f, tz) : Ground;
		HasPointer = true;
	}

	public static Vector2 MousePosition()
	{
		try
		{
			Mouse mouse = Mouse.current;
			if (mouse != null)
			{
				return mouse.position.ReadValue();
			}
		}
		catch
		{
		}
		return Input.mousePosition;
	}

	private void PublishLocalPlayers()
	{
		List<PlayerView> local = LocalPlayers.Local();
		if (local.Count == 0)
		{
			return;
		}
		foreach (PlayerView view in local)
		{
			try
			{
				PointerNet.Publish(BuildState(LocalPlayers.PlayerId(view)));
			}
			catch (System.Exception ex)
			{
				Debug.LogWarning("[FreeBuild] Pointer publish failed: " + ex.Message);
			}
			try
			{
				ItemSwap.ItemSwapSettings.PublishLocal(LocalPlayers.PlayerId(view));
			}
			catch (System.Exception ex)
			{
				Debug.LogWarning("[FreeBuild] Item swap option publish failed: " + ex.Message);
			}
			try
			{
				Crane.CraneAutoPref.PublishLocal(LocalPlayers.PlayerId(view));
			}
			catch (System.Exception ex)
			{
				Debug.LogWarning("[FreeBuild] Build mode option publish failed: " + ex.Message);
			}
		}
	}

	private static bool SafeLocalInputBlocked()
	{
		try
		{
			return UiBlockers.LocalInputBlocked();
		}
		catch
		{
			return false;
		}
	}

	/// <summary>
	/// Walk through walls = ignore collisions between the local chef and every tall collider of the
	/// restaurant geometry (walls, hatches, doors, illusion walls). Floors (thin) are kept. Re-scanned
	/// twice a second because FreeBuild rebuilds wall objects when the layout changes.
	/// </summary>
	public void MaintainWalkThrough(bool force)
	{
		bool walk = PointerOptions.WalkThroughWalls;
		if (!force && Time.unscaledTime < NextWalkScan && walk == WalkApplied)
		{
			return;
		}
		NextWalkScan = Time.unscaledTime + 0.5f;
		if (!walk)
		{
			if (Ignored.Count > 0)
			{
				Collision.CollisionRules rules = Collision.CollisionRules.Instance;
				foreach ((Collider a, Collider b) in Ignored)
				{
					// Door / building collision off keeps its pairs ignored.
					if (a != null && b != null && (rules == null || !rules.Holds(a, b)))
					{
						Physics.IgnoreCollision(a, b, ignore: false);
					}
				}
				Ignored.Clear();
			}
			WalkApplied = false;
			return;
		}
		WalkApplied = true;
		List<Collider> players = new List<Collider>();
		foreach (PlayerView view in LocalPlayers.Local())
		{
			foreach (Collider c in view.GetComponentsInChildren<Collider>(includeInactive: true))
			{
				if (c != null && !c.isTrigger)
				{
					players.Add(c);
				}
			}
		}
		if (players.Count == 0)
		{
			return;
		}
		List<Collider> walls = WallColliders();
		foreach (Collider p in players)
		{
			foreach (Collider w in walls)
			{
				if (Ignored.Add((p, w)))
				{
					Physics.IgnoreCollision(p, w, ignore: true);
				}
			}
		}
	}

	public static List<Collider> WallColliders()
	{
		List<Collider> list = new List<Collider>();
		foreach (LayoutView view in Object.FindObjectsOfType<LayoutView>())
		{
			if (view == null || view.Builder == null)
			{
				continue;
			}
			HashSet<Collider> known = new HashSet<Collider>();
			if (view.Builder.Walls != null)
			{
				foreach (var wall in view.Builder.Walls)
				{
					if (wall.Collider != null && known.Add(wall.Collider))
					{
						list.Add(wall.Collider);
					}
				}
			}
			foreach (Collider c in view.GetComponentsInChildren<Collider>(includeInactive: true))
			{
				if (c != null && !c.isTrigger && !known.Contains(c) && IsTall(c))
				{
					known.Add(c);
					list.Add(c);
				}
			}
		}
		return list;
	}

	private static bool IsTall(Collider c)
	{
		if (c is BoxCollider box)
		{
			return Mathf.Abs(box.size.y * box.transform.lossyScale.y) > 0.5f;
		}
		return c.bounds.size.y > 0.5f;
	}
}
