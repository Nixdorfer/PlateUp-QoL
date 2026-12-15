using System;
using System.Collections.Generic;
using Kitchen;
using PlateUpQoL.Builder;
using PlateUpQoL.Core.Models;
using PlateUpQoL.Takeout.Gdo;
using PlateUpQoL.Takeout.Logic;
using UnityEngine;

namespace PlateUpQoL.Takeout.View;

/// <summary>
/// On every shelf view (every player): hides the outer wall segment behind the shelf (renderers only, the wall keeps its collider; put
/// back when the shelf goes), and shows a rider per open order at the model's <c>rider0..3</c> anchors from the last
/// <c>takeout.state</c> push: it drives in from outside when the order appears and turns and drives off when it is delivered or
/// cancelled. Pure presentation: nothing here touches the game state.
/// </summary>
public class TakeoutShelfView : MonoBehaviour
{
	private sealed class Rider
	{
		public GameObject Go;

		public Transform Anchor;

		public string OrderId;

		public float ArrivedAt;

		public float LeftAt = -1f;
	}

	/// <summary>Every live shelf view (bubbles, self-test).</summary>
	public static readonly List<TakeoutShelfView> All = new List<TakeoutShelfView>();

	/// <summary>Wall renderers hidden by shelves → how many shelves hide them.</summary>
	private static readonly Dictionary<Renderer, int> HiddenBy = new Dictionary<Renderer, int>();

	private static LayoutView _layout;

	/// <summary>The attached shelf model (set by the prefab builder; null = vanilla Countertop look).</summary>
	public GameObject Model;

	private readonly List<Renderer> _hidden = new List<Renderer>();

	private readonly Rider[] _riders = new Rider[TakeoutRules.SlotsPerShelf];

	private int _wallBuilds = -1;

	private Vector3 _wallTile = new Vector3(float.NaN, 0f, 0f);

	private TakeoutSide _wallSide;

	private float _nextWallCheck;

	/// <summary>Wall segments hidden by this shelf (their colliders stay on).</summary>
	private readonly List<Wall> _hiddenWalls = new List<Wall>();

	/// <summary>0 = not checked yet, 1 = placement preview (ghost container), 2 = a real shelf.</summary>
	private int _ghost;

	/// <summary>Tile and outside of this shelf while it stands (not carried).</summary>
	public bool Standing { get; private set; }

	public int TileX { get; private set; }

	public int TileZ { get; private set; }

	public TakeoutSide Outside { get; private set; }

	public int HiddenWallRenderers => _hidden.Count;

	/// <summary>Midpoints (x, z) of the hidden wall segments (self-test: the segment behind the shelf).</summary>
	public List<Vector2> HiddenWallPoints
	{
		get
		{
			List<Vector2> list = new List<Vector2>(_hiddenWalls.Count);
			foreach (Wall w in _hiddenWalls)
			{
				if (w.Collider != null)
				{
					Vector3 p = w.Collider.transform.position;
					list.Add(new Vector2(p.x, p.z));
				}
			}
			return list;
		}
	}

	/// <summary>Every hidden wall segment still blocks (collider present and enabled): hidden, never walk-through.</summary>
	public bool HiddenWallsSolid
	{
		get
		{
			foreach (Wall w in _hiddenWalls)
			{
				if (w.Collider == null || !w.Collider.enabled || !w.Collider.gameObject.activeInHierarchy)
				{
					return false;
				}
			}
			return true;
		}
	}

	public int ShownRiders
	{
		get
		{
			int n = 0;
			foreach (Rider r in _riders)
			{
				if (r?.Go != null && r.Go.activeSelf)
				{
					n++;
				}
			}
			return n;
		}
	}

	/// <summary>World position of the order bubble (model anchor, else 1.6 above the wall line).</summary>
	public Vector3 BubblePoint
	{
		get
		{
			Transform a = Model != null ? Model.transform.Find("orderBubble") : null;
			return a != null ? a.position : transform.TransformPoint(new Vector3(0f, 1.6f, 0.5f));
		}
	}

	private void OnEnable()
	{
		if (!All.Contains(this))
		{
			All.Add(this);
		}
		WallsPatch.WallsBuilt += OnWallsBuilt;
	}

	private void OnDisable()
	{
		All.Remove(this);
		WallsPatch.WallsBuilt -= OnWallsBuilt;
		RestoreWall();
		foreach (Rider r in _riders)
		{
			if (r?.Go != null)
			{
				r.Go.SetActive(false);
				r.OrderId = null;
			}
		}
	}

	private void OnWallsBuilt(LayoutBuilder builder)
	{
		_nextWallCheck = 0f;
		_wallBuilds = -1;
	}

	private void Update()
	{
		try
		{
			UpdatePlace();
			UpdateWall();
			UpdateRiders();
		}
		catch (Exception ex)
		{
			TakeoutModule.Warn("shelf view: " + ex.Message);
		}
	}

	private void UpdatePlace()
	{
		Vector3 p = transform.position;
		Vector3 f = transform.forward;
		TakeoutSide? side = TakeoutRules.SideOf(f.x, f.z);
		bool onGrid = Mathf.Abs(p.x - Mathf.Round(p.x)) < 0.05f && Mathf.Abs(p.z - Mathf.Round(p.z)) < 0.05f && Mathf.Abs(p.y) < 0.3f;
		bool axis = Mathf.Abs(Mathf.Abs(f.x) - 1f) < 0.05f || Mathf.Abs(Mathf.Abs(f.z) - 1f) < 0.05f;
		if (_ghost == 0)
		{
			// The placement preview instantiates the whole shelf prefab: it never hides walls or shows riders.
			_ghost = GetComponentInParent<ApplianceGhostView>() != null ? 1 : 2;
		}
		Standing = _ghost == 2 && onGrid && axis && side.HasValue;
		if (Standing)
		{
			TileX = Mathf.RoundToInt(p.x);
			TileZ = Mathf.RoundToInt(p.z);
			Outside = side.Value;
		}
	}

	// ---------------------------------------------------------------- wall behind the shelf

	private void UpdateWall()
	{
		if (!Standing)
		{
			RestoreWall();
			return;
		}
		Vector3 tile = new Vector3(TileX, 0f, TileZ);
		bool moved = tile != _wallTile || Outside != _wallSide;
		bool stale = false;
		foreach (Renderer r in _hidden)
		{
			if (r == null || r.enabled)
			{
				stale = true;
				break;
			}
		}
		if (!moved && !stale && _wallBuilds == WallsPatch.Builds && Time.unscaledTime < _nextWallCheck)
		{
			return;
		}
		_nextWallCheck = Time.unscaledTime + 2f;
		if (!moved && !stale && _wallBuilds == WallsPatch.Builds && _hidden.Count > 0)
		{
			return;
		}
		RestoreWall();
		_wallTile = tile;
		_wallSide = Outside;
		_wallBuilds = WallsPatch.Builds;
		HideWall(TileX, TileZ, Outside);
	}

	private void HideWall(int x, int z, TakeoutSide outside)
	{
		if (_layout == null)
		{
			_layout = FindObjectOfType<LayoutView>();
		}
		List<Wall> walls = _layout?.Builder?.Walls;
		if (walls == null)
		{
			return;
		}
		foreach (Wall w in walls)
		{
			if (w.Collider == null)
			{
				continue;
			}
			Vector3 mid = w.Collider.transform.position;
			if (!TakeoutRules.IsShelfWall(x, z, outside, mid.x, mid.z))
			{
				continue;
			}
			_hiddenWalls.Add(w);
			foreach (Renderer r in w.Collider.gameObject.GetComponentsInChildren<Renderer>(true))
			{
				HiddenBy.TryGetValue(r, out int n);
				HiddenBy[r] = n + 1;
				r.enabled = false;
				_hidden.Add(r);
			}
		}
	}

	private void RestoreWall()
	{
		foreach (Renderer r in _hidden)
		{
			if (r == null)
			{
				HiddenBy.Remove(r);
				continue;
			}
			HiddenBy.TryGetValue(r, out int n);
			if (n <= 1)
			{
				HiddenBy.Remove(r);
				r.enabled = true;
			}
			else
			{
				HiddenBy[r] = n - 1;
			}
		}
		_hidden.Clear();
		_hiddenWalls.Clear();
		_wallTile = new Vector3(float.NaN, 0f, 0f);
	}

	// ---------------------------------------------------------------- riders

	private void UpdateRiders()
	{
		if (Model == null)
		{
			return;
		}
		float now = Time.realtimeSinceStartup;
		List<TakeoutOrderState> orders = Standing && PlateUpQoL.Core.QolGate.Takeout && GameInfo.CurrentScene == SceneType.Kitchen ? TakeoutClient.State.For(TileX, TileZ, now) : new List<TakeoutOrderState>();
		for (int slot = 0; slot < _riders.Length; slot++)
		{
			TakeoutOrderState order = null;
			foreach (TakeoutOrderState o in orders)
			{
				if (o.Slot == slot)
				{
					order = o;
					break;
				}
			}
			Rider r = _riders[slot];
			if (order != null)
			{
				if (r == null)
				{
					r = _riders[slot] = MakeRider(slot);
					if (r == null)
					{
						continue;
					}
				}
				if (r.OrderId != order.Id || r.LeftAt >= 0f)
				{
					r.OrderId = order.Id;
					r.ArrivedAt = now;
					r.LeftAt = -1f;
				}
				Place(r, TakeoutRules.RiderDistance(now - r.ArrivedAt, leaving: false), leaving: false);
				continue;
			}
			if (r?.Go == null || !r.Go.activeSelf)
			{
				continue;
			}
			if (r.LeftAt < 0f)
			{
				r.LeftAt = now;
			}
			if (TakeoutRules.RiderGone(now - r.LeftAt))
			{
				r.Go.SetActive(false);
				r.OrderId = null;
				r.LeftAt = -1f;
				continue;
			}
			Place(r, TakeoutRules.RiderDistance(now - r.LeftAt, leaving: true), leaving: true);
		}
	}

	private Rider MakeRider(int slot)
	{
		Transform anchor = Model.transform.Find("rider" + slot);
		GameObject go = QolObjLoader.Instantiate(TakeoutShelfPrefab.RiderModel, anchor != null ? anchor : Model.transform);
		if (go == null)
		{
			return null;
		}
		go.name = "takeout rider " + slot;
		go.SetActive(false);
		return new Rider { Go = go, Anchor = anchor };
	}

	/// <summary>Distance = tiles away from the waiting spot along the shelf's outside (model +Z); a leaving rider faces away.</summary>
	private static void Place(Rider r, float distance, bool leaving)
	{
		r.Go.transform.localPosition = new Vector3(0f, 0f, distance);
		r.Go.transform.localRotation = Quaternion.Euler(0f, leaving ? 180f : 0f, 0f);
		if (!r.Go.activeSelf)
		{
			r.Go.SetActive(true);
		}
	}

	private void OnDestroy()
	{
		RestoreWall();
	}
}
