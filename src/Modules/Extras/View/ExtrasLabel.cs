using System;
using TMPro;
using UnityEngine;

namespace PlateUpQoL.Extras.View;

/// <summary>
/// One small world-space number above a view (count, price tag): a child object with a TextMeshPro that faces the camera. Created
/// lazily, reused, hidden instead of destroyed (it dies with its view). The font is the one the game's item icons use (first seen),
/// else any loaded TextMeshPro font.
/// </summary>
public sealed class ExtrasLabel : MonoBehaviour
{
	/// <summary>Child object of a counter (supply left, bin space).</summary>
	public const string ObjectName = "PlateUpQoL count";

	/// <summary>Child object of a yard sale price tag: its own object, so the 4 Hz tag scan never touches a counter.</summary>
	public const string TagObjectName = "PlateUpQoL tag";

	private TextMeshPro _text;

	private static TMP_FontAsset _font;

	private static Material _fontMaterial;

	/// <summary>The text shown (null when hidden).</summary>
	public string Shown => _text != null && gameObject.activeSelf ? _text.text : null;

	public TextMeshPro Text => _text;

	/// <summary>Font of the game's item process icons (set by the item view postfix the first time it sees one).</summary>
	internal static void OfferFont(TextMeshPro source)
	{
		if (_font == null && source != null && source.font != null)
		{
			_font = source.font;
			_fontMaterial = source.fontSharedMaterial;
		}
	}

	private static TMP_FontAsset Font()
	{
		if (_font == null)
		{
			try
			{
				_font = TMP_Settings.defaultFontAsset;
			}
			catch (Exception)
			{
				_font = null;
			}
			if (_font == null)
			{
				TMP_FontAsset[] all = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
				_font = all.Length > 0 ? all[0] : null;
			}
		}
		return _font;
	}

	/// <summary>The label <paramref name="name"/> under <paramref name="parent"/> (made on first use when <paramref name="create"/>).</summary>
	public static ExtrasLabel For(Transform parent, bool create, string name = ObjectName)
	{
		if (parent == null)
		{
			return null;
		}
		Transform t = parent.Find(name);
		if (t != null)
		{
			return t.GetComponent<ExtrasLabel>();
		}
		if (!create)
		{
			return null;
		}
		GameObject go = new GameObject(name);
		go.transform.SetParent(parent, worldPositionStays: false);
		ExtrasLabel label = go.AddComponent<ExtrasLabel>();
		label._text = go.AddComponent<TextMeshPro>();
		TMP_FontAsset font = Font();
		if (font != null)
		{
			label._text.font = font;
			if (_fontMaterial != null && _font == font)
			{
				label._text.fontSharedMaterial = _fontMaterial;
			}
		}
		label._text.alignment = TextAlignmentOptions.Center;
		label._text.enableWordWrapping = false;
		label._text.fontSize = 3f;
		label._text.outlineWidth = 0.25f;
		label._text.outlineColor = new Color32(0, 0, 0, 255);
		label._text.rectTransform.sizeDelta = new Vector2(3f, 1f);
		go.SetActive(false);
		return label;
	}

	/// <summary>Shows <paramref name="text"/> at <paramref name="worldOffset"/> from the parent's position (hidden for null / empty).</summary>
	public void Show(string text, Vector3 worldOffset, Color colour)
	{
		if (string.IsNullOrEmpty(text) || _text == null)
		{
			Hide();
			return;
		}
		Transform parent = transform.parent;
		if (parent != null)
		{
			transform.position = parent.position + worldOffset;
		}
		if (_text.text != text)
		{
			_text.text = text;
		}
		_text.color = colour;
		if (!gameObject.activeSelf)
		{
			gameObject.SetActive(true);
		}
		Face();
	}

	public void Hide()
	{
		if (gameObject.activeSelf)
		{
			gameObject.SetActive(false);
		}
	}

	private void LateUpdate()
	{
		Face();
	}

	private void Face()
	{
		Camera cam = Camera.main;
		if (cam != null)
		{
			transform.rotation = cam.transform.rotation;
		}
		Vector3 s = transform.lossyScale;
		// Same size whatever the parent's scale: world scale 1 (font size 3 = about 0.3 tiles high).
		if (s.x > 1e-4f && Mathf.Abs(s.x - 1f) > 0.01f)
		{
			transform.localScale = transform.localScale * (1f / s.x);
		}
	}
}
