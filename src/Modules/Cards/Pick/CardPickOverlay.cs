using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using Kitchen.Modules;
using KitchenData;
using PlateUpQoL.Core;
using PlateUpQoL.Core.L10n;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PlateUpQoL.Cards.Pick;

/// <summary>
/// Lives on the game's UnlockSelectPopupView (one per card choice screen, on every player's machine). With the Cards module on:
/// moves the two cards apart, adds a grey "Reroll" card between them (a real UnlockCardElement, so it looks like a card),
/// turns mouse clicks on the cards / vanilla reroll / skip buttons into the keyboard player's vanilla menu presses
/// (<see cref="CardPickInputPatch" />) and sends reroll requests. With the module off it puts the layout back and does nothing.
/// </summary>
internal sealed class CardPickOverlay : MonoBehaviour
{
	internal const int Left = 0;

	internal const int Middle = 1;

	internal const int Right = 2;

	internal const int VanillaReroll = 3;

	internal const int VanillaSkip = 4;

	/// <summary>Size of the grey card relative to a normal one.</summary>
	internal const float MiddleScale = 0.78f;

	/// <summary>Space between the grey card and each normal card (view units).</summary>
	internal const float Gap = 0.3f;

	internal const float HoverScale = 1.05f;

	private static readonly Color Grey = new Color(0.58f, 0.58f, 0.6f);

	private static readonly Color GreyDisabled = new Color(0.3f, 0.3f, 0.32f);

	private static readonly FieldInfo FCard1 = AccessTools.Field(typeof(UnlockSelectPopupView), "Card1");

	private static readonly FieldInfo FCard2 = AccessTools.Field(typeof(UnlockSelectPopupView), "Card2");

	private static readonly FieldInfo FConsent1 = AccessTools.Field(typeof(UnlockSelectPopupView), "Consent1");

	private static readonly FieldInfo FConsent2 = AccessTools.Field(typeof(UnlockSelectPopupView), "Consent2");

	private static readonly FieldInfo FBonus1 = AccessTools.Field(typeof(UnlockSelectPopupView), "BonusSetModule1");

	private static readonly FieldInfo FBonus2 = AccessTools.Field(typeof(UnlockSelectPopupView), "BonusSetModule2");

	private static readonly FieldInfo FRecipe1 = AccessTools.Field(typeof(UnlockSelectPopupView), "Recipe1");

	private static readonly FieldInfo FRecipe2 = AccessTools.Field(typeof(UnlockSelectPopupView), "Recipe2");

	private static readonly FieldInfo FReroll = AccessTools.Field(typeof(UnlockSelectPopupView), "Reroll");

	private static readonly FieldInfo FSkip = AccessTools.Field(typeof(UnlockSelectPopupView), "Skip");

	private static readonly FieldInfo FIsUpdated = AccessTools.Field(typeof(UnlockSelectPopupView), "IsUpdated");

	private static readonly FieldInfo FSingle = AccessTools.Field(typeof(UnlockSelectPopupView), "IsSingleCardMode");

	private UnlockSelectPopupView _view;

	private UnlockCardElement _card1;

	private UnlockCardElement _card2;

	private UnlockCardElement _middle;

	private ConsentElement _consent1;

	private ConsentElement _consent2;

	/// <summary>Elements moved apart and how far (x, view units); undone when the gate closes.</summary>
	private readonly List<(Transform t, float dx)> _moved = new List<(Transform, float)>();

	private readonly Dictionary<Transform, Vector3> _baseScale = new Dictionary<Transform, Vector3>();

	private bool _laidOut;

	/// <summary>Cards the view showed when last seen (null = not shown yet).</summary>
	private string _shownKey;

	private bool _waiting;

	private float _waitUntil;

	private string _flash;

	private float _flashUntil;

	private string _shownText;

	private int _hover = -1;

	/// <summary>Clicks handled (self-test).</summary>
	internal int Clicks { get; private set; }

	internal int LastClicked { get; private set; } = -1;

	internal bool Shown => _view != null && _view.isActiveAndEnabled && Updated;

	private bool Updated => _view != null && FIsUpdated != null && (bool)FIsUpdated.GetValue(_view);

	internal bool SingleCard => _view != null && FSingle != null && (bool)FSingle.GetValue(_view);

	internal bool LaidOut => _laidOut;

	internal UnlockCardElement MiddleCard => _middle;

	internal UnlockSelectPopupView View => _view;

	internal int LeftId => IdOf(_card1);

	internal int RightId => IdOf(_card2);

	internal bool RerollEnabled => !_waiting && CardPickScreen.RerollReason == null;

	internal string MiddleText => _shownText;

	private static int IdOf(UnlockCardElement card)
	{
		return (card != null && card.CurrentCard is Unlock u) ? u.ID : 0;
	}

	private void Awake()
	{
		_view = GetComponent<UnlockSelectPopupView>();
		_card1 = FCard1?.GetValue(_view) as UnlockCardElement;
		_card2 = FCard2?.GetValue(_view) as UnlockCardElement;
		_consent1 = FConsent1?.GetValue(_view) as ConsentElement;
		_consent2 = FConsent2?.GetValue(_view) as ConsentElement;
	}

	private void OnEnable()
	{
		CardPickScreen.Current = this;
		CardsModule.LogInfo("Card choice screen shown (view #" + GetInstanceID() + ")");
	}

	private void OnDisable()
	{
		// A view object can be hidden and shown again for another popup: start from the vanilla layout next time.
		Undo();
		_shownKey = null;
		if (CardPickScreen.Current == this)
		{
			CardPickScreen.Current = null;
		}
	}

	private void OnDestroy()
	{
		if (CardPickScreen.Current == this)
		{
			CardPickScreen.Current = null;
		}
	}

	private void Update()
	{
		CardPickWaiter.Poll();
		if (CardPickScreen.Current == null && isActiveAndEnabled)
		{
			CardPickScreen.Current = this;
		}
		if (!Updated)
		{
			if (!QolGate.Cards)
			{
				Undo();
			}
			return;
		}
		string key = LeftId + "/" + RightId + "/" + SingleCard;
		if (key != _shownKey)
		{
			// New cards on this view (first show, or the view object reused for the next popup).
			if (_shownKey != null)
			{
				Undo();
			}
			_shownKey = key;
			_waiting = false;
			_flash = null;
			CardPickScreen.Shows++;
		}
		if (!QolGate.Cards)
		{
			Undo();
			return;
		}
		if (!_laidOut && !SingleCard && _card1 != null && _card2 != null)
		{
			Layout();
		}
		RefreshMiddle();
		Pointer();
	}

	// ---------------------------------------------------------------- layout

	private void Layout()
	{
		_laidOut = true;
		try
		{
			float width = Mathf.Max(0.5f, _card1.BoundingBox.size.x);
			float half = Mathf.Abs(_card1.transform.localPosition.x);
			float wanted = width * MiddleScale / 2f + Gap + width / 2f;
			float dx = Mathf.Max(0f, wanted - half);
			Move(_card1.transform, -dx);
			Move(_card2.transform, dx);
			Move((FBonus1?.GetValue(_view) as Component)?.transform, -dx);
			Move((FBonus2?.GetValue(_view) as Component)?.transform, dx);
			Move((FRecipe1?.GetValue(_view) as Component)?.transform, -dx);
			Move((FRecipe2?.GetValue(_view) as Component)?.transform, dx);
			_consent1?.Attach(_card1, 0.5f);
			_consent2?.Attach(_card2, 0.5f);
			_middle = ModuleDirectory.Add<UnlockCardElement>(_view.transform);
			_middle.name = "QoL Reroll Card";
			Vector3 p = _card1.transform.localPosition;
			_middle.transform.localPosition = new Vector3(0f, p.y, p.z);
			_middle.transform.localRotation = _card1.transform.localRotation;
			_middle.transform.localScale = _card1.transform.localScale * MiddleScale;
			_baseScale[_middle.transform] = _middle.transform.localScale;
			_shownText = null;
			CardsModule.LogInfo("Card choice screen: cards moved apart by " + dx.ToString("0.00") + " (card width " + width.ToString("0.00") + "), reroll card added");
		}
		catch (Exception ex)
		{
			CardsModule.LogWarning("Card choice layout failed: " + ex);
		}
	}

	private void Move(Transform t, float dx)
	{
		if (t == null || dx == 0f)
		{
			return;
		}
		t.localPosition += new Vector3(dx, 0f, 0f);
		_moved.Add((t, dx));
	}

	/// <summary>Module switched off while the screen is up: back to the vanilla layout.</summary>
	private void Undo()
	{
		SetHover(-1);
		if (!_laidOut)
		{
			return;
		}
		_laidOut = false;
		foreach ((Transform t, float dx) in _moved)
		{
			if (t != null)
			{
				t.localPosition -= new Vector3(dx, 0f, 0f);
			}
		}
		_moved.Clear();
		_consent1?.Attach(_card1, 0.5f);
		_consent2?.Attach(_card2, 0.5f);
		if (_middle != null)
		{
			Destroy(_middle.gameObject);
			_middle = null;
		}
	}

	private void RefreshMiddle()
	{
		if (_middle == null)
		{
			return;
		}
		if (_waiting && Time.realtimeSinceStartup > _waitUntil)
		{
			_waiting = false;
		}
		string reason = _waiting ? null : CardPickScreen.RerollReason;
		if (!_waiting && _flash != null && Time.realtimeSinceStartup < _flashUntil)
		{
			reason = _flash;
		}
		int cost = CardPickScreen.RerollCost;
		string main = QolText.F("pick.reroll.cost", cost) + "\n\n" + QolText.T("pick.reroll.desc");
		string sub = _waiting ? QolText.T("pick.reroll.wait") : (reason != null ? QolText.T(reason) : "");
		bool enabled = !_waiting && reason == null;
		string key = main + "|" + sub + "|" + enabled;
		if (key == _shownText)
		{
			return;
		}
		_shownText = key;
		try
		{
			_middle.SetText("", QolText.T("pick.reroll.title"), main, sub, enabled ? Grey : GreyDisabled);
		}
		catch (Exception ex)
		{
			CardsModule.LogWarning("Reroll card text failed: " + ex.Message);
		}
	}

	// ---------------------------------------------------------------- mouse

	private void Pointer()
	{
		if (QolWindowOver())
		{
			SetHover(-1);
			return;
		}
		Vector2 mouse = MousePosition();
		int over = HitTest(mouse);
		SetHover(over);
		if (over < 0 || !LeftPressed())
		{
			return;
		}
		Click(over);
	}

	internal void Click(int target)
	{
		Clicks++;
		LastClicked = target;
		switch (target)
		{
		case Left:
			Press(PickPress.Left);
			break;
		case Right:
			Press(PickPress.Right);
			break;
		case VanillaReroll:
			Press(PickPress.Up);
			break;
		case VanillaSkip:
			Press(PickPress.Down);
			break;
		case Middle:
			ClickReroll();
			break;
		}
	}

	private static void Press(PickPress press)
	{
		CardPickScreen.Pending = press;
		CardPickScreen.PendingSince = Time.realtimeSinceStartup;
	}

	private void ClickReroll()
	{
		string reason = CardPickScreen.RerollReason;
		if (_waiting)
		{
			return;
		}
		if (reason != null)
		{
			Flash(reason);
			return;
		}
		int a = LeftId;
		int b = RightId;
		_waiting = true;
		_waitUntil = Time.realtimeSinceStartup + 5f;
		CardPickScreen.RequestReroll(a, b, (ok, why) =>
		{
			if (this == null)
			{
				return;
			}
			if (!ok)
			{
				_waiting = false;
				Flash(why ?? CardPickRules.ReasonBusy);
			}
		});
	}

	private void Flash(string reason)
	{
		_flash = reason;
		_flashUntil = Time.realtimeSinceStartup + 2.5f;
	}

	private static bool QolWindowOver()
	{
		try
		{
			return global::PlateUpQoL.Core.UI.QolWindowStack.AnyOpen || global::PlateUpQoL.Core.UI.QolInputBlocker.IsBlocking || CardsModal.IsOpen;
		}
		catch
		{
			return false;
		}
	}

	private static Vector2 MousePosition()
	{
		try
		{
			Mouse mouse = Mouse.current;
			if (mouse != null)
			{
				return mouse.position.ReadValue();
			}
		}
		catch (Exception)
		{
		}
		return Input.mousePosition;
	}

	private static bool LeftPressed()
	{
		try
		{
			Mouse mouse = Mouse.current;
			if (mouse != null && mouse.leftButton.wasPressedThisFrame)
			{
				return true;
			}
		}
		catch (Exception)
		{
		}
		return Input.GetMouseButtonDown(0);
	}

	private void SetHover(int target)
	{
		if (target == _hover)
		{
			return;
		}
		Scale(_hover, 1f);
		_hover = target;
		Scale(_hover, HoverScale);
	}

	private void Scale(int target, float factor)
	{
		Transform t = TargetTransform(target);
		if (t == null)
		{
			return;
		}
		if (!_baseScale.TryGetValue(t, out Vector3 baseScale))
		{
			baseScale = t.localScale;
			_baseScale[t] = baseScale;
		}
		t.localScale = baseScale * factor;
	}

	private Transform TargetTransform(int target)
	{
		switch (target)
		{
		case Left:
			return _card1 != null ? _card1.transform : null;
		case Right:
			return (_card2 != null && !SingleCard) ? _card2.transform : null;
		case Middle:
			return _middle != null ? _middle.transform : null;
		case VanillaReroll:
			return (FReroll?.GetValue(_view) as Component)?.transform;
		case VanillaSkip:
			return (FSkip?.GetValue(_view) as Component)?.transform;
		default:
			return null;
		}
	}

	/// <summary>Which target is under <paramref name="screen" /> (-1 none). The grey card is tested first (it sits between the others).</summary>
	internal int HitTest(Vector2 screen)
	{
		int[] order = new int[5] { Middle, Left, Right, VanillaReroll, VanillaSkip };
		foreach (int target in order)
		{
			if (TryScreenRect(target, out Rect r) && r.Contains(screen))
			{
				return target;
			}
		}
		return -1;
	}

	/// <summary>Screen rectangle (pixels, origin bottom left like the mouse) of a target, from its renderers' bounds as its camera sees them.</summary>
	internal bool TryScreenRect(int target, out Rect rect)
	{
		rect = default(Rect);
		Transform t = TargetTransform(target);
		if (t == null || !t.gameObject.activeInHierarchy)
		{
			return false;
		}
		Renderer main = null;
		if (target == Left || target == Right || target == Middle)
		{
			main = t.GetComponent<UnlockCardElement>()?.Card;
		}
		Bounds bounds;
		if (main != null)
		{
			bounds = main.bounds;
		}
		else
		{
			bool any = false;
			bounds = default(Bounds);
			foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
			{
				if (!r.enabled || !r.gameObject.activeInHierarchy)
				{
					continue;
				}
				if (!any)
				{
					bounds = r.bounds;
					any = true;
				}
				else
				{
					bounds.Encapsulate(r.bounds);
				}
			}
			if (!any)
			{
				return false;
			}
			main = t.GetComponentInChildren<Renderer>();
		}
		Camera cam = CameraFor(main != null ? main.gameObject.layer : t.gameObject.layer, bounds.center);
		if (cam == null)
		{
			return false;
		}
		Vector3 min = bounds.min;
		Vector3 max = bounds.max;
		float x0 = float.MaxValue;
		float y0 = float.MaxValue;
		float x1 = float.MinValue;
		float y1 = float.MinValue;
		for (int i = 0; i < 8; i++)
		{
			Vector3 corner = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
			Vector3 s = cam.WorldToScreenPoint(corner);
			if (s.z <= 0f)
			{
				return false;
			}
			x0 = Mathf.Min(x0, s.x);
			y0 = Mathf.Min(y0, s.y);
			x1 = Mathf.Max(x1, s.x);
			y1 = Mathf.Max(y1, s.y);
		}
		rect = Rect.MinMaxRect(x0, y0, x1, y1);
		return rect.width > 1f && rect.height > 1f;
	}

	/// <summary>The enabled camera with the highest depth that renders <paramref name="layer" /> and sees <paramref name="point" />.</summary>
	internal static Camera CameraFor(int layer, Vector3 point)
	{
		Camera best = null;
		foreach (Camera c in Camera.allCameras)
		{
			if (c == null || !c.enabled || c.targetTexture != null || (c.cullingMask & (1 << layer)) == 0)
			{
				continue;
			}
			Vector3 v = c.WorldToViewportPoint(point);
			if (v.z <= 0f || v.x < -0.1f || v.x > 1.1f || v.y < -0.1f || v.y > 1.1f)
			{
				continue;
			}
			if (best == null || c.depth > best.depth)
			{
				best = c;
			}
		}
		return best;
	}
}
