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
/// Uses an own Cinemachine virtual camera with a higher priority than the game's (game + 50). Each frame it reads the game camera's pose, finds the
/// point it looks at on the floor, and places itself along the same view direction at
/// (vanilla distance x zoom) from either that point (building-centred) or the local player
/// (player-centred). Lens and orientation are the game's, so movement directions stay correct.
/// When zoom is 1 and building-centred, the own camera is switched off and the game camera is
/// fully vanilla again.
/// While FreeBuild's in-map editor is open (<see cref="EditMode.IsActive"/>) the camera eases to the
/// editor framing (<see cref="EditFraming"/>): same orientation and lens, moved so the whole lot fits
/// between the editor's side columns, status bar and layer bar at any resolution (falls back to the
/// vanilla building framing when that is not available); wheel and X are ignored then. The player's
/// zoom and centring choice are kept and come back when the editor closes.
/// </summary>
public sealed class PointerCamera : MonoBehaviour
{
	/// <summary>
	/// Building size in tiles (X, Y) used for the automatic player-centred camera: the indoor
	/// bounding box from <see cref="BuildingInfo"/> (FreeBuild's building-size accessor). The lot
	/// (size panel X / Y) is not used because vanilla lots include an outdoor margin around the
	/// building. Outside a restaurant (HQ) it falls back to measuring the LayoutView.
	/// </summary>
	public static Func<Vector2Int> BuildingSizeProvider = FreeBuildSize;

	/// <summary>True while the edit mode overrides the player's zoom and centring (diagnostics / self-test).</summary>
	public bool EditOverride { get; private set; }

	/// <summary>True while the editor framing (whole lot between the editor panels) is in use.</summary>
	public bool EditFramed { get; private set; }

	/// <summary>Camera distance the editor framing asks for (0 when not framed).</summary>
	public float EditFitDistance { get; private set; }

	/// <summary>Upper distance limit while the editor frames a large lot.</summary>
	public const float MaxEditDistance = 400f;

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
		BuildingInfo.Changed += OnBuildingChanged;
	}

	/// <summary>Building size changed (apply, undo all, another player's change, load): re-evaluate now.</summary>
	private void OnBuildingChanged()
	{
		NextSizeCheck = 0f;
		SizeKnown = false;
	}

	/// <summary>Re-evaluates the automatic player-centred mode from the current building size.</summary>
	public void ReevaluateSize()
	{
		LastBuildingSize = SafeSize();
		SizeKnown = true;
		PlayerCentred = PointerOptions.CentredCameraFeature && PointerMath.ShouldAutoCentre(LastBuildingSize.x, LastBuildingSize.y);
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
		BuildingInfo.Changed -= OnBuildingChanged;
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
		EditFramed = false;
		EditFitDistance = 0f;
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
				ReevaluateSize();
			}
		}
		if (!centreFeature)
		{
			PlayerCentred = false;
		}
		bool editing = EditModeActive();
		EditOverride = editing;
		bool blocked = editing || UiBlockers.Any();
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
		bool centred = PlayerCentred && !editing;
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
		Vector3 editFocus = Vector3.zero;
		float editDistance = 0f;
		bool framed = editing && !state.Lens.Orthographic && TryEditFrame(rotation, state.Lens.FieldOfView, out editFocus, out editDistance) && t > 0.01f;
		EditFramed = framed;
		EditFitDistance = framed ? editDistance : 0f;
		float zoomGoal = framed ? (editDistance / t) : (editing ? 1f : ZoomTarget);
		Zoom = PointerMath.Damp(Zoom, zoomGoal, 12f, dt);
		if (Mathf.Abs(Zoom - zoomGoal) < 0.0005f)
		{
			Zoom = zoomGoal;
		}
		if (!FocusValid)
		{
			Focus = vanillaFocus;
			FocusValid = true;
		}
		Vector3 wanted = framed ? editFocus : (centred ? new Vector3(player.x, 0f, player.z) : vanillaFocus);
		float k = PointerMath.Damp(0f, 1f, 8f, dt);
		Focus = Vector3.Lerp(Focus, wanted, k);
		bool needed = centred || Mathf.Abs(Zoom - 1f) > 0.002f || Mathf.Abs(zoomGoal - 1f) > 0.002f || (Focus - vanillaFocus).sqrMagnitude > 0.0025f;
		if (!needed)
		{
			Focus = vanillaFocus;
			Deactivate();
			return;
		}
		float distance = Mathf.Clamp(t * Zoom, MinDistance, (framed || Zoom > PointerMath.MaxZoom + 0.01f) ? MaxEditDistance : MaxDistance);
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

	private static bool TryEditFrame(Quaternion rotation, float fov, out Vector3 focus, out float distance)
	{
		try
		{
			return EditFraming.TryFrame(rotation, fov, out focus, out distance);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Editor framing failed: " + ex.Message);
			focus = Vector3.zero;
			distance = 0f;
			return false;
		}
	}

	private static bool EditModeActive()
	{
		try
		{
			return EditMode.IsActive;
		}
		catch
		{
			return false;
		}
	}

	/// <summary>Indoor size from <see cref="BuildingInfo"/>; outside a restaurant, the measured LayoutView.</summary>
	public static Vector2Int FreeBuildSize()
	{
		if (BuildingInfo.Valid)
		{
			return new Vector2Int(BuildingInfo.IndoorWidth, BuildingInfo.IndoorHeight);
		}
		return DefaultBuildingSize();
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
