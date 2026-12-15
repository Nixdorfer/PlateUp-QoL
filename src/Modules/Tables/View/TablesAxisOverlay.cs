using System;
using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Core.UI;
using PlateUpQoL.Tables.Ecs;
using PlateUpQoL.Tables.Logic;
using UnityEngine;

namespace PlateUpQoL.Tables.View;

/// <summary>
/// Client-side axis overlay (F1 tables.axisOverlay, per player): during the preparation phase every joinable table view gets a
/// thin line along its facing axis, so symmetric tables show which way they join. Reads only the views (ApplianceView data +
/// transform), so it works the same for host and clients; nothing is sent or saved.
/// </summary>
public sealed class TablesAxisOverlay : MonoBehaviour
{
	public const string KeeperName = "dining table axis overlay";

	public static readonly Color LineColour = new Color(0.2f, 0.85f, 1f, 0.9f);

	public const float LineLength = 0.72f;

	public const float LineWidth = 0.07f;

	private static TablesAxisOverlay _instance;

	private static AccessTools.FieldRef<ApplianceView, ApplianceView.ViewData> _viewData;

	private static bool _viewDataFailed;

	private sealed class Mark
	{
		public GameObject Go;

		public LineRenderer Line;

		public float Top;

		/// <summary>The view's renderers (refreshed by the scan); the top is measured from them every frame.</summary>
		public Renderer[] Renderers;
	}

	private readonly Dictionary<ApplianceView, Mark> _marks = new Dictionary<ApplianceView, Mark>();

	private Material _material;

	private float _nextScan;

	public static int LastUpdateFrame { get; private set; } = -1;

	/// <summary>Self-test: forces the overlay on regardless of the preparation phase (null = normal rule).</summary>
	internal static bool? TestForceVisible;

	public static TablesAxisOverlay Instance => _instance;

	public static void Keep()
	{
		QolKeeper.Keep(KeeperName, () => _instance, () => LastUpdateFrame, delegate
		{
			_instance = null;
			GameObject host = new GameObject("PlateUpQoL.TablesAxisOverlay");
			DontDestroyOnLoad(host);
			_instance = host.AddComponent<TablesAxisOverlay>();
		});
	}

	/// <summary>Whether the overlay is drawn right now.</summary>
	public static bool ShouldShow()
	{
		if (!QolGate.Tables || !TablesSettings.SameAxisOn || !TablesSettings.AxisOverlayOn)
		{
			return false;
		}
		if (TestForceVisible.HasValue)
		{
			return TestForceVisible.Value;
		}
		return GameInfo.CurrentScene == SceneType.Kitchen && GameInfo.IsPreparationTime;
	}

	private void Awake()
	{
		if (_instance == null)
		{
			_instance = this;
		}
	}

	private void OnDestroy()
	{
		Clear();
		if (_material != null)
		{
			Destroy(_material);
		}
		if (_instance == this)
		{
			_instance = null;
		}
	}

	private void Update()
	{
		LastUpdateFrame = Time.frameCount;
		try
		{
			if (!ShouldShow())
			{
				if (_marks.Count > 0)
				{
					Clear();
				}
				return;
			}
			if (Time.unscaledTime >= _nextScan || TestForceVisible.HasValue)
			{
				_nextScan = Time.unscaledTime + 0.25f;
				Scan();
			}
			Place();
		}
		catch (Exception ex)
		{
			TablesModule.Warn("axis overlay failed: " + ex.Message);
			Clear();
			_nextScan = Time.unscaledTime + 5f;
		}
	}

	/// <summary>Views with a mark right now (self-test).</summary>
	internal int MarkCount => _marks.Count;

	/// <summary>The drawn line of a view: centre and direction (self-test), or false.</summary>
	internal bool TryGetLine(ApplianceView view, out Vector3 a, out Vector3 b)
	{
		a = b = Vector3.zero;
		if (view == null || !_marks.TryGetValue(view, out Mark m) || m.Line == null || !m.Go.activeSelf)
		{
			return false;
		}
		a = m.Line.GetPosition(0);
		b = m.Line.GetPosition(1);
		return true;
	}

	internal static int ApplianceIdOf(ApplianceView view)
	{
		if (_viewDataFailed || view == null)
		{
			return 0;
		}
		try
		{
			_viewData ??= AccessTools.FieldRefAccess<ApplianceView, ApplianceView.ViewData>("Data");
			return _viewData(view).ApplianceID;
		}
		catch (Exception ex)
		{
			_viewDataFailed = true;
			TablesModule.Warn("ApplianceView data not readable, no axis overlay: " + ex.Message);
			return 0;
		}
	}

	private void Scan()
	{
		HashSet<ApplianceView> live = new HashSet<ApplianceView>();
		foreach (ApplianceView view in FindObjectsOfType<ApplianceView>())
		{
			if (view == null || view.IsBeingDestroyed || !TablesGame.IsJoinableKind(ApplianceIdOf(view)))
			{
				continue;
			}
			live.Add(view);
			if (_marks.TryGetValue(view, out Mark known))
			{
				known.Renderers = view.GetComponentsInChildren<Renderer>(); // the prefab may load after the view appears
			}
			else
			{
				_marks[view] = Create(view);
			}
		}
		List<ApplianceView> gone = new List<ApplianceView>();
		foreach (KeyValuePair<ApplianceView, Mark> kv in _marks)
		{
			if (kv.Key == null || !live.Contains(kv.Key))
			{
				gone.Add(kv.Key);
			}
		}
		foreach (ApplianceView v in gone)
		{
			if (_marks.TryGetValue(v, out Mark m) && m.Go != null)
			{
				Destroy(m.Go);
			}
			_marks.Remove(v);
		}
	}

	private Mark Create(ApplianceView view)
	{
		if (_material == null)
		{
			Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
			_material = new Material(shader)
			{
				name = "QoL table axis",
				hideFlags = HideFlags.HideAndDontSave,
				renderQueue = 3100
			};
		}
		GameObject go = new GameObject("QoL table axis");
		go.transform.SetParent(transform, worldPositionStays: false);
		LineRenderer line = go.AddComponent<LineRenderer>();
		line.useWorldSpace = true;
		line.positionCount = 2;
		line.widthMultiplier = LineWidth;
		line.numCapVertices = 2;
		line.material = _material;
		line.startColor = LineColour;
		line.endColor = LineColour;
		line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		line.receiveShadows = false;
		return new Mark
		{
			Go = go,
			Line = line,
			Renderers = view.GetComponentsInChildren<Renderer>(),
			Top = TopOf(view, view.GetComponentsInChildren<Renderer>())
		};
	}

	/// <summary>Height of the table top (highest renderer bound of the view; 0.8 when it has none yet).</summary>
	private static float TopOf(ApplianceView view, Renderer[] renderers)
	{
		// Only renderers whose top is table-like count: one far above (a label, an effect) used to throw the whole value
		// away for the 0.8 fallback, which can sit inside a higher table top (batch test: no line visible on a dropped table).
		float baseY = view.transform.position.y;
		float top = float.MinValue;
		foreach (Renderer r in renderers ?? Array.Empty<Renderer>())
		{
			if (r != null && r.enabled && !(r is ParticleSystemRenderer))
			{
				float y = r.bounds.max.y;
				if (y > baseY + 0.1f && y < baseY + 3f)
				{
					top = Mathf.Max(top, y);
				}
			}
		}
		return top > float.MinValue ? top : baseY + 0.8f;
	}

	private void Place()
	{
		foreach (KeyValuePair<ApplianceView, Mark> kv in _marks)
		{
			ApplianceView view = kv.Key;
			Mark m = kv.Value;
			if (view == null || m.Go == null)
			{
				continue;
			}
			Vector3 fwd = view.transform.rotation * Vector3.forward;
			TableAxis axis = TablesAxisRules.AxisOfForward(fwd.x, fwd.z);
			Vector3 dir = axis == TableAxis.EastWest ? Vector3.right : Vector3.forward;
			Vector3 centre = view.transform.position;
			bool hidden = centre.y < -100f;
			if (m.Go.activeSelf == hidden)
			{
				m.Go.SetActive(!hidden);
			}
			if (hidden)
			{
				continue;
			}
			// Measured every frame: a scan's value (4×/s) taken while a dropped table was still settling left the line
			// inside the table top (round 3: line at 0.47, round metal table top at 0.58).
			m.Top = TopOf(view, m.Renderers);
			centre.y = m.Top + 0.03f;
			m.Line.SetPosition(0, centre - dir * (LineLength / 2f));
			m.Line.SetPosition(1, centre + dir * (LineLength / 2f));
		}
	}

	private void Clear()
	{
		foreach (Mark m in _marks.Values)
		{
			if (m.Go != null)
			{
				Destroy(m.Go);
			}
		}
		_marks.Clear();
	}
}
