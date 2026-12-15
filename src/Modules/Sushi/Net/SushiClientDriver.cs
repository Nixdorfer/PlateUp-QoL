using System;
using System.Collections.Generic;
using Kitchen;
using PlateUpQoL.Builder;
using PlateUpQoL.Core;
using PlateUpQoL.Core.UI;
using PlateUpQoL.Sushi.Editor;
using PlateUpQoL.Sushi.Geometry;
using PlateUpQoL.Sushi.Runtime;
using UnityEngine;

namespace PlateUpQoL.Sushi.Net;

/// <summary>
/// Per-player frame driver of the WP16 parts that live outside the ECS (every player, host included; kept alive by
/// <see cref="QolKeeper"/>): moves a client's mirrored loops, forgets the host's belt when a client leaves the restaurant,
/// refreshes a remote belt editor's site every <see cref="SiteRefresh"/> s, and hides the hatch walls a lane runs through
/// (<see cref="SushiHatches"/>).
/// </summary>
public class SushiClientDriver : MonoBehaviour
{
	private const string KeeperName = "PlateUpQoL.SushiClientDriver";

	public const float SiteRefresh = 2f;

	private static SushiClientDriver _instance;

	private SceneType _scene;

	private float _nextSite;

	public static int LastUpdateFrame { get; private set; } = -1;

	public static void Keep()
	{
		QolKeeper.Keep(KeeperName, () => _instance, () => LastUpdateFrame, delegate
		{
			_instance = null;
			GameObject host = new GameObject(KeeperName);
			DontDestroyOnLoad(host);
			_instance = host.AddComponent<SushiClientDriver>();
		});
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
		if (_instance == this)
		{
			_instance = null;
		}
		SushiHatches.RestoreAll();
	}

	private void Update()
	{
		LastUpdateFrame = Time.frameCount;
		try
		{
			SceneType scene = GameInfo.CurrentScene;
			if (scene != _scene)
			{
				_scene = scene;
				if (scene != SceneType.Kitchen)
				{
					SushiNet.ClearMirror();
				}
			}
			SushiNet.ClientTick(Time.deltaTime);
			if (SushiEditorDocument.Instance.IsOpen && SushiNet.Remote && QolGate.Sushi && Time.unscaledTime >= _nextSite)
			{
				_nextSite = Time.unscaledTime + SiteRefresh;
				SushiNet.RequestSite();
			}
		}
		catch (Exception ex)
		{
			SushiModule.WarnOnce("client driver", ex);
		}
		try
		{
			SushiHatches.Update(_scene == SceneType.Kitchen);
		}
		catch (Exception ex)
		{
			SushiModule.WarnOnce("hatch walls", ex);
		}
	}
}

/// <summary>
/// Hatch walls a lane runs through (WP16): the belt itself is the half wall there, so the hatch model is hidden (its collider
/// stays as it is: nobody walks across a belt tile anyway). Shown again when the belt changes, the module is off, the belt
/// editor is open or the walls are rebuilt (<see cref="WallsPatch.WallsBuilt"/>).
/// </summary>
public static class SushiHatches
{
	private static readonly List<Renderer> Hidden = new List<Renderer>();

	private static int _version = -1;

	private static int _wallBuilds = -1;

	private static bool _active;

	private static float _nextCheck;

	/// <summary>Wall segments currently hidden (self-test).</summary>
	public static int HiddenWalls { get; private set; }

	/// <summary>Renderers currently hidden (self-test).</summary>
	public static IReadOnlyList<Renderer> HiddenRenderers => Hidden;

	public static void Update(bool inKitchen)
	{
		bool active = inKitchen && QolGate.Sushi && !SushiHost.EditorOpen && SushiHost.Track.Count > 0;
		bool stale = false;
		foreach (Renderer r in Hidden)
		{
			if (r == null || r.enabled)
			{
				stale = true;
				break;
			}
		}
		if (active == _active && !stale && _version == SushiHost.Version && _wallBuilds == WallsPatch.Builds && Time.unscaledTime < _nextCheck)
		{
			return;
		}
		_nextCheck = Time.unscaledTime + 2f;
		RestoreAll();
		_active = active;
		_version = SushiHost.Version;
		_wallBuilds = WallsPatch.Builds;
		if (!active)
		{
			return;
		}
		HashSet<SushiEdge> crossed = SushiDoors.Crossed;
		if (crossed.Count == 0)
		{
			return;
		}
		foreach (LayoutView view in UnityEngine.Object.FindObjectsOfType<LayoutView>())
		{
			List<Wall> walls = view?.Builder?.Walls;
			if (walls == null)
			{
				continue;
			}
			foreach (Wall w in walls)
			{
				if (w.Collider == null || w.IsExternal)
				{
					continue;
				}
				SushiEdge e = new SushiEdge(new SushiTile(Mathf.RoundToInt(w.Tile1.x), Mathf.RoundToInt(w.Tile1.y)), new SushiTile(Mathf.RoundToInt(w.Tile2.x), Mathf.RoundToInt(w.Tile2.y)));
				if (SushiTile.Manhattan(e.A, e.B) != 1 || !crossed.Contains(e))
				{
					continue;
				}
				HiddenWalls++;
				foreach (Renderer r in w.Collider.gameObject.GetComponentsInChildren<Renderer>(true))
				{
					if (r.enabled)
					{
						r.enabled = false;
						Hidden.Add(r);
					}
				}
			}
		}
	}

	/// <summary>Shows every hatch renderer this hid.</summary>
	public static void RestoreAll()
	{
		foreach (Renderer r in Hidden)
		{
			if (r != null)
			{
				r.enabled = true;
			}
		}
		Hidden.Clear();
		HiddenWalls = 0;
		_active = false;
	}
}
