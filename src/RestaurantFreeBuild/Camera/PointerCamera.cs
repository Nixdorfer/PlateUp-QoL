using System;
using Cinemachine;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using RestaurantFreeBuild.Options;
using RestaurantFreeBuild.Pointer;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RestaurantFreeBuild.CameraControl;

/// <summary>
/// Local camera control: mouse-wheel zoom (camera distance) and player-centred framing (X).
/// Uses an own Cinemachine virtual camera with a higher priority than the game's (game + 50, below
/// FreeBuild's edit camera at game + 100). Each frame it reads the game camera's pose, finds the
/// point it looks at on the floor, and places itself along the same view direction at
/// (vanilla distance x zoom) from either that point (building-centred) or the local player
/// (player-centred). Lens and orientation are the game's, so movement directions stay correct.
/// When zoom is 1 and building-centred, the own camera is switched off and the game camera is
/// fully vanilla again.
/// </summary>
public sealed class PointerCamera : MonoBehaviour
{
	/// <summary>
	/// Building size in tiles (X, Y). MERGE NOTE: main's PART 2 building-size API should replace this
	/// provider; the default measures the inside tiles of the current LayoutView blueprint.
	/// </summary>
	public static Func<Vector2Int> BuildingSizeProvider = DefaultBuildingSize;

	public const int PriorityBoost = 50;

	public const float MinDistance = 6f;

	public const float MaxDistance = 150f;

	public static PointerCamera Instance;

	public float ZoomTarget = 1f;

	public float Zoom = 1f;

	public bool PlayerCentred;

	/// <summary>Diagnostics for the self-test.</summary>
	public Vector3 LastFocus;

	public float LastDistance;

	public float LastBaseDistance;

	public Vector2Int LastBuildingSize;

	public bool OwnCameraLive => Own != null && Own.enabled;

	private CinemachineVirtualCamera Game;

	private CinemachineVirtualCamera Own;

	private CinemachineVirtualCameraBase.StandbyUpdateMode GameStandby;

	private Vector3 Focus;

	private bool FocusValid;

	private bool SizeKnown;

	private float NextSizeCheck;

	private static readonly AccessTools.FieldRef<GameCreator, CinemachineVirtualCamera> GameCamRef = TryFieldRef();

	private static float CachedSizeTime = -10f;

	private static Vector2Int CachedSize;

	private void Awake()
	{
		Instance = this;
	}

	private void Update()
	{
		try
		{
			Tick(Time.unscaledDeltaTime);
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Pointer camera error: " + ex);
			Deactivate();
			enabled = false;
		}
	}

	private void OnDestroy()
	{
		Deactivate();
		if (Own != null)
		{
			UnityEngine.Object.Destroy(Own.gameObject);
		}
	}

	public void ToggleCentred()
	{
		if (PointerOptions.CentredCameraFeature)
		{
			PlayerCentred = !PlayerCentred;
		}
	}

	public void SetZoomTarget(float zoom)
	{
		ZoomTarget = Mathf.Clamp(zoom, PointerMath.MinZoom, PointerMath.MaxZoom);
	}

	private void Tick(float dt)
	{
		bool zoomFeature = PointerOptions.CameraZoom;
		bool centreFeature = PointerOptions.CentredCameraFeature;
		if (!FindGameCamera() || !LocalPlayers.TryAverageLocalPosition(out var player))
		{
			Deactivate();
			SizeKnown = false;
			return;
		}
		if (Time.unscaledTime >= NextSizeCheck)
		{
			NextSizeCheck = Time.unscaledTime + 1f;
			Vector2Int size = SafeSize();
			if (!SizeKnown || size != LastBuildingSize)
			{
				SizeKnown = true;
				LastBuildingSize = size;
				PlayerCentred = centreFeature && PointerMath.ShouldAutoCentre(size.x, size.y);
			}
		}
		if (!centreFeature)
		{
			PlayerCentred = false;
		}
		bool blocked = UiBlockers.Any();
		if (!blocked && centreFeature && XPressed())
		{
			PlayerCentred = !PlayerCentred;
		}
		if (!zoomFeature)
		{
			ZoomTarget = 1f;
		}
		else if (!blocked)
		{
			float notches = ReadWheelNotches();
			if (notches != 0f)
			{
				ZoomTarget = PointerMath.ZoomStep(ZoomTarget, notches);
			}
		}
		Zoom = PointerMath.Damp(Zoom, ZoomTarget, 12f, dt);
		if (Mathf.Abs(Zoom - ZoomTarget) < 0.0005f)
		{
			Zoom = ZoomTarget;
		}
		CameraState state = Game.State;
		Quaternion rotation = state.FinalOrientation;
		Vector3 from = state.FinalPosition;
		Vector3 forward = rotation * Vector3.forward;
		if (forward.y > -0.05f)
		{
			Deactivate();
			return;
		}
		float t = (0f - from.y) / forward.y;
		Vector3 vanillaFocus = from + forward * t;
		LastBaseDistance = t;
		if (!FocusValid)
		{
			Focus = vanillaFocus;
			FocusValid = true;
		}
		Vector3 wanted = PlayerCentred ? new Vector3(player.x, 0f, player.z) : vanillaFocus;
		float k = PointerMath.Damp(0f, 1f, 8f, dt);
		Focus = Vector3.Lerp(Focus, wanted, k);
		bool needed = PlayerCentred || Mathf.Abs(Zoom - 1f) > 0.002f || Mathf.Abs(ZoomTarget - 1f) > 0.002f || (Focus - vanillaFocus).sqrMagnitude > 0.0025f;
		if (!needed)
		{
			Focus = vanillaFocus;
			Deactivate();
			return;
		}
		float distance = Mathf.Clamp(t * Zoom, MinDistance, MaxDistance);
		EnsureOwn();
		Own.transform.SetPositionAndRotation(Focus - forward * distance, rotation);
		Own.m_Lens = state.Lens;
		Own.Priority = Game.Priority + PriorityBoost;
		if (!Own.enabled)
		{
			GameStandby = Game.m_StandbyUpdate;
			Game.m_StandbyUpdate = CinemachineVirtualCameraBase.StandbyUpdateMode.Always;
			Own.enabled = true;
		}
		LastFocus = Focus;
		LastDistance = distance;
	}

	private void EnsureOwn()
	{
		if (Own != null)
		{
			return;
		}
		GameObject go = new GameObject("FreeBuild PointerCam");
		UnityEngine.Object.DontDestroyOnLoad(go);
		go.SetActive(false);
		Own = go.AddComponent<CinemachineVirtualCamera>();
		Own.enabled = false;
		go.SetActive(true);
	}

	private void Deactivate()
	{
		if (Own != null && Own.enabled)
		{
			Own.enabled = false;
			if (Game != null)
			{
				Game.m_StandbyUpdate = GameStandby;
			}
		}
		FocusValid = false;
		LastDistance = 0f;
	}

	private bool FindGameCamera()
	{
		if (Game != null && Game.isActiveAndEnabled)
		{
			return true;
		}
		Game = null;
		try
		{
			GameCreator creator = Session.GameCreator;
			if (creator != null && GameCamRef != null)
			{
				Game = GameCamRef(creator);
			}
		}
		catch
		{
			Game = null;
		}
		if (Game == null)
		{
			foreach (CinemachineVirtualCamera cam in UnityEngine.Object.FindObjectsOfType<CinemachineVirtualCamera>())
			{
				if (cam != Own && cam.gameObject.name.IndexOf("FreeBuild", StringComparison.Ordinal) < 0)
				{
					Game = cam;
					break;
				}
			}
		}
		return Game != null && Game.isActiveAndEnabled;
	}

	private static AccessTools.FieldRef<GameCreator, CinemachineVirtualCamera> TryFieldRef()
	{
		try
		{
			return AccessTools.FieldRefAccess<GameCreator, CinemachineVirtualCamera>("CinemachineCamera");
		}
		catch
		{
			return null;
		}
	}

	private static bool XPressed()
	{
		try
		{
			Keyboard keyboard = Keyboard.current;
			if (keyboard != null)
			{
				return keyboard.xKey.wasPressedThisFrame;
			}
		}
		catch
		{
		}
		return Input.GetKeyDown(KeyCode.X);
	}

	private static float ReadWheelNotches()
	{
		float raw = 0f;
		try
		{
			Mouse mouse = Mouse.current;
			if (mouse != null)
			{
				raw = mouse.scroll.ReadValue().y;
			}
			else
			{
				raw = Input.mouseScrollDelta.y;
			}
		}
		catch
		{
			raw = Input.mouseScrollDelta.y;
		}
		return PointerMath.NormaliseScroll(raw);
	}

	private static Vector2Int SafeSize()
	{
		try
		{
			return BuildingSizeProvider?.Invoke() ?? Vector2Int.zero;
		}
		catch
		{
			return Vector2Int.zero;
		}
	}

	/// <summary>Inside tiles of the active LayoutView blueprint, as (width X, depth Y). Cached for one second.</summary>
	public static Vector2Int DefaultBuildingSize()
	{
		if (Time.unscaledTime - CachedSizeTime < 1f)
		{
			return CachedSize;
		}
		CachedSizeTime = Time.unscaledTime;
		Vector2Int best = Vector2Int.zero;
		foreach (LayoutView view in UnityEngine.Object.FindObjectsOfType<LayoutView>())
		{
			LayoutBlueprint blueprint = (view != null && view.IsInitialised && view.Builder != null) ? view.Builder.Blueprint : null;
			if (blueprint?.Tiles == null)
			{
				continue;
			}
			int minX = int.MaxValue;
			int minY = int.MaxValue;
			int maxX = int.MinValue;
			int maxY = int.MinValue;
			foreach (var tile in blueprint.Tiles)
			{
				if (!LayoutHelpers.IsInside(tile.Value))
				{
					continue;
				}
				minX = Math.Min(minX, tile.Key.x);
				minY = Math.Min(minY, tile.Key.y);
				maxX = Math.Max(maxX, tile.Key.x);
				maxY = Math.Max(maxY, tile.Key.y);
			}
			if (minX <= maxX)
			{
				Vector2Int size = new Vector2Int(maxX - minX + 1, maxY - minY + 1);
				if (size.x * size.y > best.x * best.y)
				{
					best = size;
				}
			}
		}
		CachedSize = best;
		return best;
	}
}
