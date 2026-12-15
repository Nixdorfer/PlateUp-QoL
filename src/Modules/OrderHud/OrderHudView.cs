using System;
using System.Collections.Generic;
using Kitchen;
using KitchenData;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Core.UI;
using UnityEngine;

namespace PlateUpQoL.OrderHud;

/// <summary>
/// Every player's order bar (WP13, design §2 G2 / takeout-orderhud §3.2): listens to the host push <c>orders.hud</c>, extrapolates the
/// patience between pushes and draws one row of cells at the top centre with IMGUI (<see cref="OrderHudLayout"/>): background = patience
/// bar (green / yellow / red), the dish icon (vanilla food snapshot, cached per item + components), takeout / extra tags, "+N" when
/// there are more. Shown only in a restaurant during the day, with F1 orderHud.enabled on (per player) and no QoL window open.
/// Nothing is sent, saved or patched.
/// </summary>
public sealed class OrderHudView : MonoBehaviour
{
	public const string KeeperName = "order bar";

	/// <summary>Most icons kept (oldest unused ones are destroyed).</summary>
	public const int IconCacheSize = 64;

	/// <summary>New icons rendered per frame (a food snapshot instantiates the prefab).</summary>
	public const int IconsPerFrame = 2;

	private static OrderHudView _instance;

	/// <summary>What the host last pushed (every player, host included).</summary>
	public static readonly OrderHudClientState State = new OrderHudClientState();

	public static OrderHudView Instance => _instance;

	public static int LastUpdateFrame { get; private set; } = -1;

	/// <summary>Frames the bar was drawn (OnGUI repaint with cells; self-test).</summary>
	public static int DrawnFrames { get; private set; }

	/// <summary>OnGUI repaint calls and why the last one drew nothing (self-test diagnostics).</summary>
	internal static int Repaints { get; private set; }

	internal static string LastSkip = "";

	/// <summary>Pushes that failed to decode (self-test).</summary>
	public static int BadPushes { get; private set; }

	/// <summary>Self-test: forced visibility (null = normal rule).</summary>
	internal static bool? TestForceVisible;

	private sealed class Icon
	{
		public Texture2D Texture;

		/// <summary>Made by us (food snapshot): destroyed on eviction; false = the game's cached item snapshot.</summary>
		public bool Owned;

		public bool Failed;

		public int LastUsed;
	}

	private static readonly Dictionary<string, Icon> Icons = new Dictionary<string, Icon>(StringComparer.Ordinal);

	private static readonly List<(string key, int item, int[] comps)> Pending = new List<(string, int, int[])>();

	private static Texture2D _white;

	private GUIStyle _text;

	private SceneType _lastScene;

	public static void Keep()
	{
		QolKeeper.Keep(KeeperName, () => _instance, () => LastUpdateFrame, delegate
		{
			_instance = null;
			GameObject host = new GameObject("PlateUpQoL.OrderHud");
			DontDestroyOnLoad(host);
			_instance = host.AddComponent<OrderHudView>();
		});
	}

	/// <summary>QolNet listener of <c>orders.hud</c>.</summary>
	internal static void OnPush(string payload)
	{
		OrderHudSnapshot snap = OrderHudCodec.Decode(payload);
		if (snap == null)
		{
			BadPushes++;
			OrderHudModule.WarnOnce("decode", "an orders.hud push did not decode (other mod version?)");
			return;
		}
		State.Apply(snap, Time.realtimeSinceStartup);
	}

	/// <summary>The F1 switch (per player).</summary>
	public static bool Enabled
	{
		get
		{
			try
			{
				return GeneralSettings.OrderHud == null || GeneralSettings.OrderHud.Value;
			}
			catch (Exception)
			{
				return true;
			}
		}
	}

	public static int MaxCells
	{
		get
		{
			try
			{
				return GeneralSettings.OrderHudMaxCells?.Value ?? 12;
			}
			catch (Exception)
			{
				return 12;
			}
		}
	}

	public static float UiScale
	{
		get
		{
			try
			{
				return GeneralSettings.UiScale?.Value ?? 1f;
			}
			catch (Exception)
			{
				return 1f;
			}
		}
	}

	/// <summary>Where the bar may appear: switch on, in a restaurant, daytime, no QoL window open (not looking at the cells).</summary>
	public static bool Allowed()
	{
		if (!Enabled)
		{
			return false;
		}
		if (TestForceVisible.HasValue)
		{
			return TestForceVisible.Value;
		}
		return GameInfo.CurrentScene == SceneType.Kitchen && !GameInfo.IsPreparationTime && !QolWindowStack.AnyOpen;
	}

	/// <summary>The bar is drawn right now: allowed and at least one open order.</summary>
	public static bool ShouldShow() => Allowed() && State.Total(Time.realtimeSinceStartup) > 0;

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
	}

	private void Update()
	{
		LastUpdateFrame = Time.frameCount;
		try
		{
			SceneType scene = GameInfo.CurrentScene;
			if (scene != _lastScene)
			{
				// A new scene never shows the last restaurant's orders.
				_lastScene = scene;
				State.Clear();
			}
			RenderPendingIcons();
		}
		catch (Exception ex)
		{
			OrderHudModule.WarnOnce("update", "update failed: " + ex);
		}
	}

	private void OnGUI()
	{
		if (Event.current == null || Event.current.type != UnityEngine.EventType.Repaint)
		{
			return;
		}
		Repaints++;
		try
		{
			if (!Allowed())
			{
				LastSkip = "not allowed";
				return;
			}
			float now = Time.realtimeSinceStartup;
			int total = State.Total(now);
			if (total == 0)
			{
				LastSkip = "no orders";
				return;
			}
			List<OrderHudEntry> entries = State.Current(now);
			List<HudOp> ops = OrderHudLayout.Paint(entries, total, Screen.width, Screen.height, UiScale, MaxCells, TakeoutTag, ExtraTag, out _, out _, out _);
			if (ops.Count == 0)
			{
				LastSkip = "no ops (" + entries.Count + " entries, screen " + Screen.width + "x" + Screen.height + ", max " + MaxCells + ")";
				return;
			}
			LastSkip = "";
			GUI.depth = -1000;
			Color old = GUI.color;
			foreach (HudOp op in ops)
			{
				DrawGui(op);
			}
			GUI.color = old;
			DrawnFrames++;
		}
		catch (Exception ex)
		{
			OrderHudModule.WarnOnce("draw", "drawing failed: " + ex);
		}
	}

	internal static string TakeoutTag => QolText.T("hud.orders.takeout");

	internal static string ExtraTag => QolText.T("hud.orders.extra");

	private static Texture2D White
	{
		get
		{
			if (_white == null)
			{
				_white = new Texture2D(1, 1, TextureFormat.RGBA32, mipChain: false);
				_white.SetPixel(0, 0, Color.white);
				_white.Apply();
				_white.hideFlags = HideFlags.HideAndDontSave;
			}
			return _white;
		}
	}

	private static Color ToColor(HudColour c) => new Color(c.R, c.G, c.B, c.A);

	private static Rect ToRect(HudRect r) => new Rect(r.X, r.Y, r.W, r.H);

	private void DrawGui(HudOp op)
	{
		switch (op.Kind)
		{
			case HudOpKind.Fill:
				GUI.color = ToColor(op.Colour);
				GUI.DrawTexture(ToRect(op.Rect), White);
				break;
			case HudOpKind.Icon:
			{
				Texture2D tex = IconFor(op.IconKey, op.ItemId, op.Components, out bool failed);
				if (tex != null)
				{
					GUI.color = Color.white;
					GUI.DrawTexture(ToRect(op.Rect), tex, ScaleMode.ScaleToFit, alphaBlend: true);
				}
				else
				{
					Label(op.Rect, failed ? "?" : "…", op.FontPx);
				}
				break;
			}
			case HudOpKind.Text:
				Label(op.Rect, op.Text, op.FontPx);
				break;
		}
	}

	private void Label(HudRect r, string text, int px)
	{
		if (_text == null)
		{
			_text = new GUIStyle(GUI.skin.label)
			{
				alignment = TextAnchor.MiddleCenter,
				fontStyle = FontStyle.Bold,
				clipping = TextClipping.Overflow,
				wordWrap = false
			};
		}
		_text.font = QolUi.Font;
		_text.fontSize = Math.Max(8, px);
		Rect rect = ToRect(r);
		GUI.color = new Color(0f, 0f, 0f, 0.85f);
		_text.normal.textColor = Color.white;
		GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, _text);
		GUI.color = Color.white;
		GUI.Label(rect, text, _text);
	}

	// ---------------------------------------------------------------- icons

	/// <summary>The cached icon, or null (then queued for rendering; <paramref name="failed"/> = it cannot be rendered).</summary>
	internal static Texture2D IconFor(string key, int itemId, int[] components, out bool failed)
	{
		failed = false;
		if (Icons.TryGetValue(key, out Icon icon))
		{
			icon.LastUsed = Time.frameCount;
			failed = icon.Failed;
			if (icon.Texture != null || icon.Failed)
			{
				return icon.Texture;
			}
			Icons.Remove(key);
		}
		foreach ((string k, int _, int[] _) in Pending)
		{
			if (k == key)
			{
				return null;
			}
		}
		Pending.Add((key, itemId, components ?? OrderHudEntry.NoComponents));
		return null;
	}

	/// <summary>Icons ready / failed (self-test).</summary>
	internal static int IconCount => Icons.Count;

	internal static bool IconReady(string key) => Icons.TryGetValue(key, out Icon i) && i.Texture != null;

	private static void RenderPendingIcons()
	{
		int budget = IconsPerFrame;
		while (Pending.Count > 0 && budget-- > 0)
		{
			(string key, int item, int[] comps) = Pending[0];
			Pending.RemoveAt(0);
			Icons[key] = Render(item, comps);
			Icons[key].LastUsed = Time.frameCount;
		}
		if (Icons.Count > IconCacheSize)
		{
			Evict();
		}
	}

	private static GameObject _itemViewPrefab;

	/// <summary>The game's generic item view prefab (AssetDirectory.ViewPrefabs[ViewType.Item]), or null.</summary>
	private static GameObject ItemViewPrefab()
	{
		if (_itemViewPrefab != null)
		{
			return _itemViewPrefab;
		}
		foreach (AssetDirectory dir in Resources.FindObjectsOfTypeAll<AssetDirectory>())
		{
			if (dir != null && dir.ViewPrefabs != null && dir.ViewPrefabs.TryGetValue(ViewType.Item, out GameObject go) && go != null && go.GetComponent<ItemView>() != null)
			{
				_itemViewPrefab = go;
				break;
			}
		}
		return _itemViewPrefab;
	}

	private static Icon Render(int itemId, int[] comps)
	{
		if (GameData.Main == null || !GameData.Main.TryGet<Item>(itemId, out Item item, warn_if_fail: false) || item.Prefab == null)
		{
			return new Icon { Failed = true };
		}
		try
		{
			ItemView.ViewData data = new ItemView.ViewData
			{
				ItemID = itemId,
				Components = new ItemList(new List<int>(comps ?? OrderHudEntry.NoComponents))
			};
			// GetFoodSnapshot wants the generic item view prefab (ItemView, which instantiates the item's prefab and feeds the
			// components to its IItemSpecificView), as vanilla TwitchOptionsView passes it. item.Prefab has no ItemView: NRE, and
			// the plain snapshot of an item group (Sundae) is empty (batch test b4r1: icon area 0 %).
			GameObject itemView = ItemViewPrefab();
			if (itemView == null)
			{
				throw new InvalidOperationException("no item view prefab");
			}
			Texture2D tex = PrefabSnapshot.GetFoodSnapshot(itemView, data);
			if (tex != null)
			{
				return new Icon { Texture = tex, Owned = true };
			}
		}
		catch (Exception ex)
		{
			OrderHudModule.WarnOnce("icon:" + itemId, "food snapshot of item " + itemId + " failed, using the plain item snapshot: " + ex.Message);
		}
		try
		{
			Texture2D plain = PrefabSnapshot.GetItemSnapshot(item.Prefab);
			if (plain != null)
			{
				return new Icon { Texture = plain, Owned = false };
			}
		}
		catch (Exception ex)
		{
			OrderHudModule.WarnOnce("icon2:" + itemId, "item snapshot of item " + itemId + " failed: " + ex.Message);
		}
		return new Icon { Failed = true };
	}

	private static void Evict()
	{
		List<KeyValuePair<string, Icon>> all = new List<KeyValuePair<string, Icon>>(Icons);
		all.Sort((a, b) => a.Value.LastUsed.CompareTo(b.Value.LastUsed));
		for (int i = 0; i < all.Count && Icons.Count > IconCacheSize; i++)
		{
			Icon icon = all[i].Value;
			if (icon.Owned && icon.Texture != null)
			{
				Destroy(icon.Texture);
			}
			Icons.Remove(all[i].Key);
		}
	}

	// ---------------------------------------------------------------- offscreen picture (self-test)

	/// <summary>
	/// Draws the bar for <paramref name="entries"/> over <paramref name="background"/> (or grey) into a new texture of w × h, with the same
	/// layout as the screen (texts are left out: GL has no font). Texture rows are bottom-up (y_texture = h − 1 − y_gui).
	/// </summary>
	internal static Texture2D Picture(int w, int h, IList<OrderHudEntry> entries, int total, int maxCells, Texture background, out List<HudRect> cells)
	{
		List<HudOp> ops = OrderHudLayout.Paint(entries, total, w, h, UiScale, maxCells, TakeoutTag, ExtraTag, out _, out _, out cells);
		RenderTexture rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
		RenderTexture previous = RenderTexture.active;
		Texture2D result = null;
		try
		{
			RenderTexture.active = rt;
			GL.PushMatrix();
			GL.LoadPixelMatrix(0f, w, h, 0f);
			GL.Clear(clearDepth: true, clearColor: true, new Color(0.35f, 0.35f, 0.38f, 1f));
			if (background != null)
			{
				Graphics.DrawTexture(new Rect(0f, 0f, w, h), background);
			}
			foreach (HudOp op in ops)
			{
				switch (op.Kind)
				{
					case HudOpKind.Fill:
					{
						// Graphics.DrawTexture: colour (0.5, 0.5, 0.5, 0.5) is neutral. The vertex colour is not gamma-converted
						// (IMGUI's GUI.color is), so in a linear-space project pass the linear value or the picture comes out
						// lighter than the bar on screen (batch test: red 0.24 → 0.53).
						Color src = ToColor(op.Colour);
						Color c = (QualitySettings.activeColorSpace == ColorSpace.Linear ? src.linear : src) * 0.5f;
						Graphics.DrawTexture(ToRect(op.Rect), White, new Rect(0f, 0f, 1f, 1f), 0, 0, 0, 0, c);
						break;
					}
					case HudOpKind.Icon:
					{
						Texture2D tex = IconFor(op.IconKey, op.ItemId, op.Components, out _);
						if (tex != null)
						{
							Graphics.DrawTexture(ToRect(op.Rect), tex);
						}
						break;
					}
				}
			}
			GL.PopMatrix();
			result = new Texture2D(w, h, TextureFormat.RGB24, mipChain: false);
			result.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
			result.Apply();
		}
		finally
		{
			RenderTexture.active = previous;
			RenderTexture.ReleaseTemporary(rt);
		}
		return result;
	}
}
