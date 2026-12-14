using System;
using System.Collections.Generic;
using PlateUpQoL.Picker.Logic;
using KitchenData;
using UnityEngine;
using UnityEngine.UI;
using Font = UnityEngine.Font;

namespace PlateUpQoL.Picker;

/// <summary>
/// "Blueprint spawned" notifications in the top-right corner. A toast appears at full opacity at once (no fade-in),
/// stays for <see cref="ToastTiming.Lifetime" /> seconds in total and fades out at the end. They form a list under
/// each other, oldest on top: a new toast joins at the bottom, and when the top one is gone the rest scroll up into
/// the free space. Every toast stays at least one slot below the one above it, so they never overlap. At most
/// <see cref="MaxVisible" /> are on screen: more wait in a queue while the oldest ones start fading early, so none is
/// skipped. Unscaled time, so it works while paused and in the HQ; a long frame (loading stutter) does not count, so a
/// toast is never used up unseen. Its own canvas has no raycaster and every graphic ignores raycasts: it never takes
/// input or blocks a click.
/// </summary>
public class SpawnToast : MonoBehaviour
{
	internal sealed class Toast
	{
		public GameObject Root;

		public RectTransform Rect;

		public CanvasGroup Group;

		public Text Label;

		public float Born;

		public float Y;
	}

	public const float Width = 380f;

	public const float Height = 38f;

	public const float Gap = 6f;

	public const float Margin = 16f;

	public const int MaxVisible = 8;

	private const float Step = Height + Gap;

	/// <summary>Longest frame that counts towards a toast's age; the rest of a stall is not counted.</summary>
	private const float MaxFrame = 0.25f;

	private static SpawnToast _instance;

	private static Font _font;

	private readonly List<Toast> _toasts = new List<Toast>();

	private readonly List<(float at, string text)> _later = new List<(float at, string text)>();

	private readonly Queue<string> _waiting = new Queue<string>();

	private Canvas _canvas;

	private RectTransform _area;

	/// <summary>Toasts on screen (self-test).</summary>
	internal static IReadOnlyList<Toast> Active => (_instance == null) ? (IReadOnlyList<Toast>)Array.Empty<Toast>() : _instance._toasts;

	internal static Canvas Canvas => (_instance == null) ? null : _instance._canvas;

	/// <summary>Toasts shown or queued to be shown since start (self-test).</summary>
	internal static int Shown { get; private set; }

	/// <summary>Texts of the last toasts shown or queued, oldest first (self-test).</summary>
	internal static readonly List<string> History = new List<string>();

	/// <summary>Toasts waiting for a free slot (self-test).</summary>
	internal static int Waiting => (_instance == null) ? 0 : _instance._waiting.Count;

	/// <summary>Shows a toast (main thread), after <paramref name="delay" /> seconds (e.g. while a new run fades in).</summary>
	public static void Show(string text, float delay = 0f)
	{
		try
		{
			SpawnToast toasts = Ensure();
			if (delay > 0f)
			{
				toasts._later.Add((Time.unscaledTime + delay, text));
			}
			else
			{
				toasts.Enter(text);
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[Dory's Appliance Picker] Toast failed: " + ex.Message);
		}
	}

	/// <summary>
	/// Toast text in the game's language: what was spawned, how many, and where it was put. <paramref name="nextTo" />:
	/// placed next to another player (null: next to this player; "": a player whose name is unknown).
	/// </summary>
	public static string Compose(string name, bool isDecor, int count, Placement place, string nextTo = null)
	{
		string what = (count > 1) ? (name + " ×" + count) : name;
		if (place == Placement.Placed)
		{
			return LoadoutText.F("Placed: {0}", what) + " " + LoadoutText.T("(in the restaurant)");
		}
		string head = isDecor ? L10n.F("Spawned: {0}", what) : L10n.F("Blueprint spawned: {0}", what);
		string where = place switch
		{
			Placement.Door => L10n.T("(at the door)"),
			Placement.Inside => L10n.T("(inside, the door area is full)"),
			Placement.Indoors => L10n.T("(inside)"),
			Placement.Outside => L10n.T("(outside, no free tile left near the door)"),
			Placement.Stacked => L10n.T("(stacked at the door, no free tile left)"),
			_ => (nextTo == null) ? L10n.T("(next to you)") : ((nextTo.Length == 0) ? L10n.T("(next to another player)") : L10n.F("(next to {0})", nextTo))
		};
		return head + " " + where;
	}

	private static SpawnToast Ensure()
	{
		if (_instance == null)
		{
			GameObject gameObject = new GameObject("DorysAppliancePickerToasts", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
			UnityEngine.Object.DontDestroyOnLoad(gameObject);
			_instance = gameObject.AddComponent<SpawnToast>();
			_instance.Build();
		}
		return _instance;
	}

	private void Build()
	{
		if (_font == null)
		{
			_font = ApplianceGUI.LoadFont();
		}
		_canvas = GetComponent<Canvas>();
		_canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		// Above the picker window (32000): toasts stay visible while spawning from it.
		_canvas.sortingOrder = 32010;
		CanvasScaler scaler = GetComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1280f, 720f);
		scaler.matchWidthOrHeight = 0.5f;
		CanvasGroup group = GetComponent<CanvasGroup>();
		group.interactable = false;
		group.blocksRaycasts = false;
		GameObject area = new GameObject("Area", typeof(RectTransform));
		area.transform.SetParent(transform, worldPositionStays: false);
		_area = area.GetComponent<RectTransform>();
		_area.anchorMin = _area.anchorMax = new Vector2(1f, 1f);
		_area.pivot = new Vector2(1f, 1f);
		_area.anchoredPosition = new Vector2(0f - Margin, 0f - Margin);
		_area.sizeDelta = new Vector2(Width, (Height + Gap) * MaxVisible);
	}

	/// <summary>Shows the toast now, or queues it while the list is full (the oldest ones then fade out early).</summary>
	private void Enter(string text)
	{
		Shown++;
		History.Add(text);
		if (History.Count > 200)
		{
			History.RemoveAt(0);
		}
		if (_toasts.Count >= MaxVisible || _waiting.Count > 0)
		{
			_waiting.Enqueue(text);
			Hurry(Time.unscaledTime);
			return;
		}
		Add(text);
	}

	/// <summary>For every waiting toast, one of the oldest starts its fade now (if it hasn't yet): a quick turnover, no skipping.</summary>
	private void Hurry(float now)
	{
		float fadeStart = ToastTiming.Lifetime - ToastTiming.Fade;
		for (int i = 0; i < _toasts.Count && i < _waiting.Count; i++)
		{
			_toasts[i].Born = Mathf.Min(_toasts[i].Born, now - fadeStart);
		}
	}

	private void Add(string text)
	{
		GameObject root = new GameObject("Toast", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
		root.transform.SetParent(_area, worldPositionStays: false);
		Image background = root.GetComponent<Image>();
		background.color = new Color(0.1f, 0.12f, 0.11f, 0.9f);
		background.raycastTarget = false;
		RectTransform rect = root.GetComponent<RectTransform>();
		rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
		rect.pivot = new Vector2(1f, 1f);
		rect.sizeDelta = new Vector2(Width, Height);
		GameObject accent = new GameObject("Accent", typeof(RectTransform), typeof(Image));
		accent.transform.SetParent(root.transform, worldPositionStays: false);
		Image accentImage = accent.GetComponent<Image>();
		accentImage.color = new Color(0.55f, 0.8f, 0.3f, 1f);
		accentImage.raycastTarget = false;
		RectTransform accentRect = accent.GetComponent<RectTransform>();
		accentRect.anchorMin = new Vector2(0f, 0f);
		accentRect.anchorMax = new Vector2(0f, 1f);
		accentRect.pivot = new Vector2(0f, 0.5f);
		accentRect.sizeDelta = new Vector2(5f, 0f);
		accentRect.anchoredPosition = Vector2.zero;
		GameObject labelObject = new GameObject("Text", typeof(RectTransform), typeof(Text));
		labelObject.transform.SetParent(root.transform, worldPositionStays: false);
		RectTransform labelRect = labelObject.GetComponent<RectTransform>();
		labelRect.anchorMin = Vector2.zero;
		labelRect.anchorMax = Vector2.one;
		labelRect.offsetMin = new Vector2(14f, 2f);
		labelRect.offsetMax = new Vector2(-10f, -2f);
		Text label = labelObject.GetComponent<Text>();
		label.font = _font;
		label.fontSize = 15;
		label.alignment = TextAnchor.MiddleLeft;
		label.color = Color.white;
		label.horizontalOverflow = HorizontalWrapMode.Wrap;
		label.verticalOverflow = VerticalWrapMode.Truncate;
		label.resizeTextForBestFit = true;
		label.resizeTextMinSize = 10;
		label.resizeTextMaxSize = 15;
		label.raycastTarget = false;
		label.text = text;
		CanvasGroup group = root.GetComponent<CanvasGroup>();
		group.alpha = 1f;
		group.interactable = false;
		group.blocksRaycasts = false;
		// Its own slot, or right below the lowest toast if that one is still scrolling up.
		float y = 0f - _toasts.Count * Step;
		if (_toasts.Count > 0)
		{
			y = Mathf.Min(y, _toasts[_toasts.Count - 1].Y - Step);
		}
		Toast toast = new Toast
		{
			Root = root,
			Rect = rect,
			Group = group,
			Label = label,
			Born = Time.unscaledTime,
			Y = y
		};
		rect.anchoredPosition = new Vector2(0f, y);
		_toasts.Add(toast);
	}

	private void Remove(Toast toast)
	{
		_toasts.Remove(toast);
		if (toast.Root != null)
		{
			UnityEngine.Object.Destroy(toast.Root);
		}
	}

	private void Update()
	{
		try
		{
			float now = Time.unscaledTime;
			float delta = Time.unscaledDeltaTime;
			if (delta > MaxFrame)
			{
				// A stall (loading, a hitch): it does not count towards any toast's 3 s or any delay.
				float skip = delta - MaxFrame;
				delta = MaxFrame;
				foreach (Toast stalled in _toasts)
				{
					stalled.Born += skip;
				}
				for (int i = 0; i < _later.Count; i++)
				{
					_later[i] = (_later[i].at + skip, _later[i].text);
				}
			}
			for (int i = 0; i < _later.Count; i++)
			{
				if (_later[i].at <= now)
				{
					string text = _later[i].text;
					_later.RemoveAt(i--);
					Enter(text);
				}
			}
			for (int i = _toasts.Count - 1; i >= 0; i--)
			{
				Toast toast = _toasts[i];
				float age = now - toast.Born;
				if (ToastTiming.Expired(age) || toast.Root == null)
				{
					Remove(toast);
					continue;
				}
				toast.Group.alpha = ToastTiming.Alpha(age);
			}
			while (_waiting.Count > 0 && _toasts.Count < MaxVisible)
			{
				Add(_waiting.Dequeue());
			}
			if (_waiting.Count > 0)
			{
				Hurry(now);
			}
			for (int i = 0; i < _toasts.Count; i++)
			{
				Toast toast = _toasts[i];
				toast.Y = ToastTiming.Approach(toast.Y, 0f - i * Step, delta);
				if (i > 0)
				{
					toast.Y = Mathf.Min(toast.Y, _toasts[i - 1].Y - Step);
				}
				toast.Rect.anchoredPosition = new Vector2(0f, toast.Y);
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[Dory's Appliance Picker] Toast update failed: " + ex.Message);
		}
	}
}
