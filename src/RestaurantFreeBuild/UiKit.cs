using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace RestaurantFreeBuild;

/// <summary>Small uGUI toolkit: design tokens, fonts, rounded sprites and widget factories.</summary>
public static class UiKit
{
	public static readonly Color Panel = new Color(0.078f, 0.071f, 0.122f, 0.9f);

	public static readonly Color Surface = new Color(0.133f, 0.118f, 0.2f, 1f);

	public static readonly Color SurfaceHover = new Color(0.18f, 0.161f, 0.27f, 1f);

	public static readonly Color SurfaceSelected = new Color(0.227f, 0.2f, 0.345f, 1f);

	public static readonly Color Text = new Color(0.949f, 0.941f, 0.902f);

	public static readonly Color TextDim = new Color(0.64f, 0.62f, 0.72f);

	public static readonly Color Lime = new Color(0.53f, 0.87f, 0.05f);

	public static readonly Color Danger = new Color(0.898f, 0.282f, 0.302f);

	public static readonly Color Dark = new Color(0.078f, 0.071f, 0.122f);

	private static Sprite RoundedSprite;

	private static Font OSFont;

	public static Font Font { get; private set; }

	/// <summary>Picks a font for the current language (Alphakind when it has the glyphs, CJK fallback).</summary>
	public static void LoadFont()
	{
		Font[] all = Resources.FindObjectsOfTypeAll<Font>();
		Func<Font, bool> covers = (Font f) => f != null && f.HasCharacter('С') && f.HasCharacter('ä') && f.HasCharacter('ß');
		Font font = all.FirstOrDefault((Font f) => f != null && f.name.IndexOf("Alphakind", StringComparison.OrdinalIgnoreCase) >= 0 && covers(f)) ?? all.FirstOrDefault(covers);
		if (L10n.IsChinese)
		{
			font = all.FirstOrDefault((Font f) => f != null && !f.dynamic && f.HasCharacter('厨') && f.HasCharacter('С')) ?? OsFont() ?? font;
		}
		Font = font ?? OsFont() ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
	}

	private static Font OsFont()
	{
		if (OSFont == null)
		{
			try
			{
				OSFont = Font.CreateDynamicFontFromOSFont(new string[7] { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "SimHei", "Segoe UI", "Arial" }, 16);
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[FreeBuild] OS font unavailable: " + ex.Message);
			}
		}
		return OSFont;
	}

	/// <summary>9-sliced rounded rectangle generated at runtime (built-in UI sprites are not loadable).</summary>
	public static Sprite Rounded
	{
		get
		{
			if (RoundedSprite == null)
			{
				const int size = 32;
				const float radius = 9f;
				Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false);
				tex.wrapMode = TextureWrapMode.Clamp;
				tex.filterMode = FilterMode.Bilinear;
				for (int y = 0; y < size; y++)
				{
					for (int x = 0; x < size; x++)
					{
						float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
						float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
						float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
						float a = Mathf.Clamp01(radius - d + 0.5f);
						tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
					}
				}
				tex.Apply();
				tex.hideFlags = HideFlags.HideAndDontSave;
				RoundedSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect, new Vector4(12f, 12f, 12f, 12f));
				RoundedSprite.hideFlags = HideFlags.HideAndDontSave;
			}
			return RoundedSprite;
		}
	}

	public static RectTransform Rect(GameObject go)
	{
		return go.GetComponent<RectTransform>() ?? go.AddComponent<RectTransform>();
	}

	/// <summary>Places a rect relative to an anchor point of its parent.</summary>
	public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
	{
		rt.anchorMin = anchor;
		rt.anchorMax = anchor;
		rt.pivot = pivot;
		rt.anchoredPosition = position;
		rt.sizeDelta = size;
		return rt;
	}

	public static void Stretch(RectTransform rt, float inset = 0f)
	{
		rt.anchorMin = Vector2.zero;
		rt.anchorMax = Vector2.one;
		rt.pivot = new Vector2(0.5f, 0.5f);
		rt.offsetMin = new Vector2(inset, inset);
		rt.offsetMax = new Vector2(0f - inset, 0f - inset);
	}

	public static Image Box(Transform parent, string name, Color colour, bool rounded = true, bool raycast = false)
	{
		GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
		go.transform.SetParent(parent, worldPositionStays: false);
		Image img = go.GetComponent<Image>();
		img.color = colour;
		img.raycastTarget = raycast;
		if (rounded)
		{
			img.sprite = Rounded;
			img.type = Image.Type.Sliced;
		}
		return img;
	}

	public static Text Label(Transform parent, string text, int size, TextAnchor align = TextAnchor.MiddleCenter, Color? colour = null, bool bold = true)
	{
		GameObject go = new GameObject("Label", typeof(RectTransform), typeof(Text));
		go.transform.SetParent(parent, worldPositionStays: false);
		Text t = go.GetComponent<Text>();
		t.font = Font;
		t.text = text;
		t.fontSize = size;
		t.resizeTextForBestFit = true;
		t.resizeTextMinSize = Math.Max(9, size - 6);
		t.resizeTextMaxSize = size;
		t.color = colour ?? Text;
		t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
		t.alignment = align;
		t.raycastTarget = false;
		t.horizontalOverflow = HorizontalWrapMode.Wrap;
		t.verticalOverflow = VerticalWrapMode.Truncate;
		Outline o = go.AddComponent<Outline>();
		o.effectColor = new Color(0f, 0f, 0f, 0.6f);
		o.effectDistance = new Vector2(1f, -1f);
		return t;
	}

	public static Button Button(Transform parent, string name, Color colour, UnityAction action)
	{
		Image img = Box(parent, name, colour, rounded: true, raycast: true);
		Button b = img.gameObject.AddComponent<Button>();
		b.targetGraphic = img;
		ColorBlock c = b.colors;
		c.normalColor = Color.white;
		c.highlightedColor = new Color(1.25f, 1.25f, 1.35f, 1f);
		c.pressedColor = new Color(0.8f, 0.8f, 0.85f, 1f);
		c.selectedColor = Color.white;
		c.disabledColor = new Color(1f, 1f, 1f, 0.4f);
		c.colorMultiplier = 1.2f;
		c.fadeDuration = 0.06f;
		b.colors = c;
		Navigation n = b.navigation;
		n.mode = Navigation.Mode.None;
		b.navigation = n;
		if (action != null)
		{
			b.onClick.AddListener(action);
		}
		return b;
	}

	public static void EnsureEventSystem()
	{
		if (EventSystem.current == null)
		{
			GameObject go = new GameObject("FreeBuild Events", typeof(EventSystem), typeof(StandaloneInputModule));
			go.GetComponent<EventSystem>().sendNavigationEvents = false;
			UnityEngine.Object.DontDestroyOnLoad(go);
		}
	}
}
