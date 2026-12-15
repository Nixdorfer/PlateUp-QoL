using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Font = UnityEngine.Font;

namespace PlateUpQoL.Core.UI;

/// <summary>
/// uGUI building blocks shared by every QoL window (extracted from Picker ApplianceGUI's helpers and
/// Cards CardsModal): top-left anchored boxes in reference pixels (1280×720 canvas), legacy Text with an
/// OS font that covers Latin + CJK (no boxes for Chinese), buttons, scroll views, sliders, search field.
/// </summary>
public static class QolUi
{
	public static readonly Color Panel = new Color(0.11f, 0.10f, 0.20f, 0.98f);

	public static readonly Color Dark = new Color(0.07f, 0.06f, 0.15f, 1f);

	public static readonly Color Row = new Color(1f, 1f, 1f, 0.05f);

	public static readonly Color Accent = new Color(0.62f, 0.85f, 0.25f, 1f);

	public static readonly Color Danger = new Color(0.78f, 0.22f, 0.25f, 1f);

	public static readonly Color Button = new Color(0.25f, 0.23f, 0.42f, 1f);

	public static readonly Color Muted = new Color(1f, 1f, 1f, 0.6f);

	public static readonly Color OnColour = new Color(0.30f, 0.62f, 0.30f, 1f);

	public static readonly Color OffColour = new Color(0.35f, 0.33f, 0.45f, 1f);

	private static Font _font;

	private static bool _fontHant;

	/// <summary>OS font covering Latin and CJK (QolLocale.OsFontNames: Traditional glyph shapes first in zh-Hant), Arial as the last resort.</summary>
	public static Font Font
	{
		get
		{
			bool hant = L10n.QolLocale.IsHant;
			if (_font != null && hant != _fontHant)
			{
				_font = null;
			}
			if (_font == null)
			{
				_fontHant = hant;
				try
				{
					_font = Font.CreateDynamicFontFromOSFont(L10n.QolLocale.OsFontNames(), 16);
				}
				catch (Exception ex)
				{
					Debug.LogWarning("[QoL/Core] OS font unavailable: " + ex.Message);
				}
				if (_font == null)
				{
					_font = Resources.GetBuiltinResource<Font>("Arial.ttf");
				}
			}
			return _font;
		}
	}

	public static void EnsureEventSystem()
	{
		if (EventSystem.current == null)
		{
			GameObject go = new GameObject("PlateUpQoLEvents", typeof(EventSystem), typeof(StandaloneInputModule));
			go.GetComponent<EventSystem>().sendNavigationEvents = false;
			UnityEngine.Object.DontDestroyOnLoad(go);
		}
	}

	public static GameObject Box(Transform parent, string name, Color colour)
	{
		GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
		go.transform.SetParent(parent, worldPositionStays: false);
		go.GetComponent<Image>().color = colour;
		return go;
	}

	/// <summary>Top-left anchored rect at (x, y) with size (w, h), y downwards.</summary>
	public static GameObject Place(GameObject go, float x, float y, float w, float h)
	{
		RectTransform rect = go.GetComponent<RectTransform>();
		rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
		rect.pivot = new Vector2(0f, 1f);
		rect.anchoredPosition = new Vector2(x, -y);
		rect.sizeDelta = new Vector2(w, h);
		return go;
	}

	public static void Stretch(RectTransform rect)
	{
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;
	}

	public static Text Label(Transform parent, string name, float x, float y, float w, float h, int size, TextAnchor anchor)
	{
		GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
		go.transform.SetParent(parent, worldPositionStays: false);
		Place(go, x, y, w, h);
		Text t = go.GetComponent<Text>();
		t.font = Font;
		t.fontSize = size;
		t.alignment = anchor;
		t.color = Color.white;
		t.horizontalOverflow = HorizontalWrapMode.Wrap;
		t.verticalOverflow = VerticalWrapMode.Truncate;
		t.raycastTarget = false;
		// Long translations shrink instead of being cut (every value must fit, merge-plan §3.6).
		t.resizeTextForBestFit = true;
		t.resizeTextMinSize = Math.Max(9, size - 6);
		t.resizeTextMaxSize = size;
		return t;
	}

	public static UnityEngine.UI.Button MakeButton(Transform parent, string name, float x, float y, float w, float h, Color colour, out Text label, int size, Action onClick)
	{
		GameObject go = Place(Box(parent, name, colour), x, y, w, h);
		UnityEngine.UI.Button b = go.AddComponent<UnityEngine.UI.Button>();
		ColorBlock colors = b.colors;
		colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
		colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.6f);
		b.colors = colors;
		label = Label(go.transform, "Label", 4f, 0f, w - 8f, h, size, TextAnchor.MiddleCenter);
		if (onClick != null)
		{
			b.onClick.AddListener(() => onClick());
		}
		return b;
	}

	public static ScrollRect MakeScroll(Transform parent, string name, float x, float y, float w, float h, out RectTransform content)
	{
		GameObject go = Place(Box(parent, name, Color.clear), x, y, w, h);
		go.AddComponent<RectMask2D>();
		ScrollRect scroll = go.AddComponent<ScrollRect>();
		GameObject c = new GameObject("Content", typeof(RectTransform));
		c.transform.SetParent(go.transform, worldPositionStays: false);
		content = c.GetComponent<RectTransform>();
		content.anchorMin = new Vector2(0f, 1f);
		content.anchorMax = new Vector2(1f, 1f);
		content.pivot = new Vector2(0.5f, 1f);
		content.anchoredPosition = Vector2.zero;
		content.sizeDelta = Vector2.zero;
		scroll.content = content;
		scroll.viewport = go.GetComponent<RectTransform>();
		scroll.horizontal = false;
		scroll.vertical = true;
		scroll.movementType = ScrollRect.MovementType.Clamped;
		scroll.scrollSensitivity = 40f;
		return scroll;
	}

	/// <summary>Vertical list layout on a scroll content (children control their own height via LayoutElement).</summary>
	public static void VerticalList(RectTransform content, float spacing, int padding)
	{
		VerticalLayoutGroup list = content.gameObject.AddComponent<VerticalLayoutGroup>();
		list.spacing = spacing;
		list.padding = new RectOffset(padding, padding, padding, padding);
		list.childControlHeight = true;
		list.childControlWidth = true;
		list.childForceExpandHeight = false;
		list.childForceExpandWidth = true;
		content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
	}

	/// <summary>A child of a vertical list with a fixed height; its own children are placed top-left.</summary>
	public static GameObject ListItem(Transform list, string name, float height, Color colour)
	{
		GameObject go = Box(list, name, colour);
		LayoutElement le = go.AddComponent<LayoutElement>();
		le.preferredHeight = height;
		le.minHeight = height;
		return go;
	}

	public static InputField MakeSearchField(Transform parent, float x, float y, float w, float h, string placeholder)
	{
		GameObject go = Place(Box(parent, "Search", new Color(1f, 1f, 1f, 0.95f)), x, y, w, h);
		Text text = Label(go.transform, "Text", 12f, 0f, w - 24f, h, 18, TextAnchor.MiddleLeft);
		text.color = new Color(0.08f, 0.07f, 0.16f, 1f);
		text.supportRichText = false;
		text.resizeTextForBestFit = false;
		text.horizontalOverflow = HorizontalWrapMode.Overflow;
		Text ph = Label(go.transform, "Placeholder", 12f, 0f, w - 24f, h, 16, TextAnchor.MiddleLeft);
		ph.text = placeholder;
		ph.color = new Color(0.3f, 0.3f, 0.4f, 0.75f);
		ph.fontStyle = FontStyle.Italic;
		InputField field = go.AddComponent<InputField>();
		field.textComponent = text;
		field.placeholder = ph;
		field.lineType = InputField.LineType.SingleLine;
		field.caretColor = text.color;
		field.customCaretColor = true;
		field.caretWidth = 2;
		return field;
	}

	/// <summary>Horizontal slider over 0..<paramref name="steps"/> whole steps (value = index).</summary>
	public static Slider MakeSlider(Transform parent, float x, float y, float w, float h, int steps)
	{
		GameObject go = Place(new GameObject("Slider", typeof(RectTransform)), x, y, w, h);
		go.transform.SetParent(parent, worldPositionStays: false);
		Place(go, x, y, w, h);
		GameObject track = Box(go.transform, "Track", OffColour);
		RectTransform tr = track.GetComponent<RectTransform>();
		tr.anchorMin = new Vector2(0f, 0.4f);
		tr.anchorMax = new Vector2(1f, 0.6f);
		tr.offsetMin = tr.offsetMax = Vector2.zero;
		GameObject fillArea = new GameObject("Fill Area", typeof(RectTransform));
		fillArea.transform.SetParent(go.transform, worldPositionStays: false);
		RectTransform fa = fillArea.GetComponent<RectTransform>();
		fa.anchorMin = new Vector2(0f, 0.4f);
		fa.anchorMax = new Vector2(1f, 0.6f);
		fa.offsetMin = fa.offsetMax = Vector2.zero;
		GameObject fill = Box(fillArea.transform, "Fill", Accent);
		RectTransform fr = fill.GetComponent<RectTransform>();
		fr.anchorMin = Vector2.zero;
		fr.anchorMax = new Vector2(0f, 1f);
		fr.offsetMin = fr.offsetMax = Vector2.zero;
		GameObject handleArea = new GameObject("Handle Area", typeof(RectTransform));
		handleArea.transform.SetParent(go.transform, worldPositionStays: false);
		RectTransform ha = handleArea.GetComponent<RectTransform>();
		ha.anchorMin = Vector2.zero;
		ha.anchorMax = Vector2.one;
		ha.offsetMin = new Vector2(8f, 0f);
		ha.offsetMax = new Vector2(-8f, 0f);
		GameObject handle = Box(handleArea.transform, "Handle", Color.white);
		RectTransform hr = handle.GetComponent<RectTransform>();
		hr.sizeDelta = new Vector2(16f, 0f);
		hr.anchorMin = new Vector2(0f, 0f);
		hr.anchorMax = new Vector2(0f, 1f);
		Slider s = go.AddComponent<Slider>();
		s.fillRect = fr;
		s.handleRect = hr;
		s.targetGraphic = handle.GetComponent<Image>();
		s.direction = Slider.Direction.LeftToRight;
		s.minValue = 0f;
		s.maxValue = Math.Max(1, steps);
		s.wholeNumbers = true;
		return s;
	}
}
