using System;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings.Registry;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PlateUpQoL.Core.UI;

/// <summary>
/// Base of every QoL window (F1 now; F5 / F6 / F7 when WP-4b/4c/7 port them). The canvas part is the
/// common core of Picker ApplianceGUI.BuildWindow and Cards CardsModal: ScreenSpaceOverlay canvas,
/// CanvasScaler ScaleWithScreenSize 1280×720 match 0.5 (divided by the general.ui.scale multiplier), a
/// dark shade over the game and a centred panel of <see cref="Width"/>×<see cref="Height"/> reference
/// pixels. Built lazily on first open and again after a game language change. Cursor and IME state are
/// saved on open and restored on close. Opening / closing goes through <see cref="QolWindowStack"/>.
/// </summary>
public abstract class QolWindow
{
	public const float ReferenceWidth = 1280f;

	public const float ReferenceHeight = 720f;

	private bool _savedCursorVisible;

	private CursorLockMode _savedCursorLock;

	private float _builtScale;

	protected GameObject Root { get; private set; }

	protected Canvas Canvas { get; private set; }

	/// <summary>Self-test access to the window object and its canvas (null until built).</summary>
	internal GameObject RootObject => Root;

	internal Canvas WindowCanvas => Canvas;

	protected CanvasScaler Scaler { get; private set; }

	/// <summary>The panel; children are placed with QolUi.Place in reference pixels from its top-left.</summary>
	protected Transform Panel { get; private set; }

	public bool IsOpen { get; private set; }

	/// <summary>Stable id ("settings", "desks").</summary>
	public abstract string Id { get; }

	/// <summary>
	/// One of the F-key windows of which only one is open at a time: true when its id is registered with
	/// <see cref="QolExclusiveWindows"/>, so a dialog that opens over another window never closes it.
	/// </summary>
	public virtual bool Exclusive => QolExclusiveWindows.IsRegistered(Id);

	/// <summary>Panel size in reference pixels (default 90 % × 88 % of 1280×720, merge-plan §3.6).</summary>
	public virtual float Width => 1152f;

	public virtual float Height => 634f;

	/// <summary>Draws the window's content into <see cref="Panel"/>.</summary>
	protected abstract void Build();

	/// <summary>After the window became visible (refresh values, focus the search field).</summary>
	protected virtual void OnShown()
	{
	}

	/// <summary>After the window was hidden.</summary>
	protected virtual void OnHidden()
	{
	}

	/// <summary>Every frame while the window is in the stack.</summary>
	public virtual void Tick()
	{
	}

	/// <summary>Esc reached this window first: true = handled (e.g. cancelled a key capture), false = close the window.</summary>
	public virtual bool OnEscape() => false;

	/// <summary>Ctrl+Z / Ctrl+Y, only for the top window.</summary>
	public virtual void OnUndo()
	{
	}

	public virtual void OnRedo()
	{
	}

	public void Open() => QolWindowStack.Push(this);

	public void Close() => QolWindowStack.Remove(this);

	public void Toggle()
	{
		if (QolWindowStack.Top == this)
		{
			Close();
		}
		else
		{
			Open();
		}
	}

	/// <summary>Destroys and rebuilds (language change, ui scale change). An open window keeps its stack sorting order (else the new
	/// canvas sat at order 0 under the game's menus and no click reached it).</summary>
	public void Rebuild()
	{
		bool open = IsOpen;
		int order = Canvas != null ? Canvas.sortingOrder : 0;
		Destroy();
		if (open)
		{
			EnsureBuilt();
			Canvas.sortingOrder = order;
			Root.SetActive(true);
			OnShown();
		}
	}

	internal void Show(int sortingOrder)
	{
		EnsureBuilt();
		Canvas.sortingOrder = sortingOrder;
		if (!IsOpen)
		{
			_savedCursorVisible = Cursor.visible;
			_savedCursorLock = Cursor.lockState;
		}
		IsOpen = true;
		Cursor.visible = true;
		Cursor.lockState = CursorLockMode.None;
		UnityEngine.Input.imeCompositionMode = IMECompositionMode.On;
		QolUi.EnsureEventSystem();
		Root.SetActive(true);
		OnShown();
	}

	internal void Hide()
	{
		if (!IsOpen)
		{
			return;
		}
		IsOpen = false;
		if (Root != null)
		{
			GameObject selected = EventSystem.current?.currentSelectedGameObject;
			if (selected != null && selected.transform.IsChildOf(Root.transform))
			{
				EventSystem.current.SetSelectedGameObject(null);
			}
			Root.SetActive(false);
		}
		UnityEngine.Input.imeCompositionMode = IMECompositionMode.Auto;
		Cursor.visible = _savedCursorVisible;
		Cursor.lockState = _savedCursorLock;
		OnHidden();
	}

	/// <summary>Sorting order changes while open (another window pushed / removed).</summary>
	internal void SetOrder(int sortingOrder)
	{
		if (Canvas != null)
		{
			Canvas.sortingOrder = sortingOrder;
		}
	}

	internal void CheckScale()
	{
		if (Root != null && Math.Abs(_builtScale - Scale) > 0.001f)
		{
			ApplyScale();
		}
	}

	private static float Scale
	{
		get
		{
			float s = GeneralSettings.UiScale?.Value ?? 1f;
			return s <= 0f ? 1f : s;
		}
	}

	private void ApplyScale()
	{
		_builtScale = Scale;
		Scaler.referenceResolution = new Vector2(ReferenceWidth / _builtScale, ReferenceHeight / _builtScale);
	}

	private void EnsureBuilt()
	{
		if (Root != null)
		{
			return;
		}
		Root = new GameObject("PlateUpQoL." + Id, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
		UnityEngine.Object.DontDestroyOnLoad(Root);
		Canvas = Root.GetComponent<Canvas>();
		Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		Scaler = Root.GetComponent<CanvasScaler>();
		Scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		Scaler.matchWidthOrHeight = 0.5f;
		ApplyScale();
		RectTransform shade = QolUi.Box(Root.transform, "Shade", new Color(0f, 0f, 0f, 0.55f)).GetComponent<RectTransform>();
		QolUi.Stretch(shade);
		GameObject window = QolUi.Box(Root.transform, "Window", QolUi.Panel);
		RectTransform rect = window.GetComponent<RectTransform>();
		rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
		rect.pivot = new Vector2(0.5f, 0.5f);
		rect.sizeDelta = new Vector2(Width, Height);
		rect.anchoredPosition = Vector2.zero;
		Panel = window.transform;
		try
		{
			Build();
		}
		catch (Exception ex)
		{
			Debug.LogError("[QoL/Core] Window " + Id + " build failed: " + ex);
		}
		Root.SetActive(false);
	}

	private void Destroy()
	{
		if (Root != null)
		{
			UnityEngine.Object.Destroy(Root);
		}
		Root = null;
		Canvas = null;
		Scaler = null;
		Panel = null;
		OnDestroyed();
	}

	/// <summary>The window's objects are gone: drop references to them.</summary>
	protected virtual void OnDestroyed()
	{
	}

	protected static string T(string key) => QolText.T(key);
}
