using System;
using System.Collections.Generic;
using System.Diagnostics;
using KitchenData;
using PlateUpQoL.Core.Input;
using PlateUpQoL.Core.UI;
using PlateUpQoL.Desks.Logic;
using PlateUpQoL.Desks.Net;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Font = UnityEngine.Font;

namespace PlateUpQoL.Desks.UI;

/// <summary>
/// F5 window (uGUI built in code, same style as the Picker's ApplianceGUI). Left: Upgrade · Research · Discount ·
/// Copying · (Enchanting, only when the restaurant has an enchanting desk). Right: a grid of cabinet cells.
/// Upgrade page: current blueprint left, chosen result right ("?" = random); click opens the result picker.
/// Desk pages: drag a cell to change the priority, click to grey it out (0 = ignored; it keeps its place).
/// Cabinets a page can't use are not shown. Copy page: full = red, original-is-a-copy = yellow.
/// Every edit goes through <see cref="DeskNet.Request" /> (host-authoritative).
/// </summary>
public sealed class DeskWindow : MonoBehaviour
{
	private const int UpgradePage = 4;

	private const float Width = 1160f;

	private const float Height = 660f;

	private const float CellWidth = 212f;

	private const float CellHeight = 112f;

	private static readonly Color Panel = new Color(0.11f, 0.09f, 0.2f, 0.98f);

	private static readonly Color Dark = new Color(0.06f, 0.05f, 0.12f, 1f);

	private static readonly Color Accent = new Color(0.62f, 0.85f, 0.2f, 1f);

	private static readonly Color CardColour = new Color(0.18f, 0.15f, 0.32f, 1f);

	private static readonly Color GreyColour = new Color(0.22f, 0.22f, 0.24f, 1f);

	private static readonly Color RedColour = new Color(0.58f, 0.14f, 0.17f, 1f);

	private static readonly Color YellowColour = new Color(0.62f, 0.52f, 0.1f, 1f);

	private static readonly Color ButtonColour = new Color(0.25f, 0.22f, 0.45f, 1f);

	private static readonly Color Danger = new Color(0.55f, 0.16f, 0.2f, 1f);

	internal sealed class Cell
	{
		public int CabId;

		public RectTransform Rect;

		public string Tooltip;
	}

	private static DeskWindow _instance;

	public static bool IsOpen { get; private set; }

	private GameObject _root;

	private Font _font;

	private Locale _builtFor;

	private RectTransform _gridContent;

	private ScrollRect _gridScroll;

	private Text _banner;

	private Text _status;

	private Text _hint;

	private readonly Button[] _side = new Button[5];

	private GameObject _actions;

	private GameObject _popup;

	private RectTransform _marker;

	private int _page = UpgradePage;

	private int _shownVersion = int.MinValue;

	private DeskModel _shownModel;

	private bool _dirty = true;

	private readonly List<Cell> _cells = new List<Cell>();

	private readonly Dictionary<int, Texture2D> _icons = new Dictionary<int, Texture2D>();

	private readonly Queue<KeyValuePair<RawImage, int>> _iconQueue = new Queue<KeyValuePair<RawImage, int>>();

	private Cell _dragging;

	private int _dropIndex = -1;

	private string _message;

	private float _messageUntil;

	private bool _savedCursorVisible;

	private CursorLockMode _savedCursorLock;

	/// <summary>Frame of the last Update (F5 is read there); -1 = never ticked.</summary>
	public static int LastUpdateFrame { get; private set; } = -1;

	public static DeskWindow Instance => _instance;

	public const string KeeperName = "desk window (F5)";

	/// <summary>
	/// Hands the window object to <see cref="QolKeeper"/>: created once the title screen exists and recreated
	/// whenever it is gone (made during mod activation, the boot sequence destroyed it and F5 never worked).
	/// </summary>
	public static void Keep()
	{
		QolKeeper.Keep(KeeperName, () => _instance, () => LastUpdateFrame, delegate
		{
			_instance = null;
			EnsureInstance();
		});
	}

	public static DeskWindow EnsureInstance()
	{
		if (_instance == null)
		{
			GameObject host = new GameObject("PlateUpQoL.DeskWindow");
			DontDestroyOnLoad(host);
			_instance = host.AddComponent<DeskWindow>();
		}
		return _instance;
	}

	private void Awake()
	{
		if (_instance == null)
		{
			_instance = this;
		}
		DeskNet.Changed += OnChanged;
		DeskNet.EditLost += OnEditLost;
	}

	private void OnEditLost()
	{
		ShowMessage(DeskText.T("The host did not confirm the change; it was undone"));
		_dirty = true;
	}

	private void OnDestroy()
	{
		DeskNet.Changed -= OnChanged;
		DeskNet.EditLost -= OnEditLost;
		// The canvas is its own DontDestroyOnLoad root and IsOpen is static: when the keeper replaces a lost host
		// while the window is open, close it here (cursor, input blocker) and drop the canvas, or it would stay on
		// screen blocking input with nothing left to close it.
		try
		{
			if (_instance == this || _instance == null)
			{
				if (IsOpen)
				{
					Close();
				}
				IsOpen = false;
			}
			DestroyWindow();
		}
		catch (Exception ex)
		{
			DesksModule.Warn("window cleanup: " + ex.Message);
		}
		if (_instance == this)
		{
			_instance = null;
		}
	}

	private void OnChanged()
	{
		_dirty = true;
	}

	private void Update()
	{
		if (_instance == this)
		{
			LastUpdateFrame = Time.frameCount;
		}
		try
		{
			QolInputBlocker.Ensure();
			if (!DesksModule.Active)
			{
				if (IsOpen)
				{
					Close();
				}
				return;
			}
			// F1 (a QolWindow) sits on top: then neither F5 nor Esc is ours (Esc closes only the top window).
			bool keys = QolUiHost.ExternalKeysFree;
			if (keys && QolKeys.KeyDown(DesksSettings.Hotkey) && !QolKeys.TextBlocks(DesksSettings.Hotkey))
			{
				if (IsOpen)
				{
					Close();
				}
				else
				{
					Open();
				}
			}
			else if (keys && IsOpen && QolKeys.KeyDown(KeyCode.Escape))
			{
				if (_popup != null)
				{
					ClosePopup();
				}
				else
				{
					Close();
				}
			}
			if (!IsOpen)
			{
				return;
			}
			if (_builtFor != Localisation.CurrentLocale)
			{
				DestroyWindow();
				Build();
				_root.SetActive(true);
				_dirty = true;
			}
			Cursor.visible = true;
			Cursor.lockState = CursorLockMode.None;
			DeskModel model = DeskNet.View;
			if (_dragging == null && (_dirty || model != _shownModel || (model != null && model.Version != _shownVersion)))
			{
				Refresh();
			}
			RenderIcons();
			_status.text = (_message != null && Time.unscaledTime < _messageUntil) ? _message : "";
		}
		catch (Exception ex)
		{
			DesksModule.Warn("window: " + ex);
		}
	}

	// ------------------------------------------------------------------ open / close / build

	private void Open()
	{
		EnsureEventSystem();
		if (_root == null)
		{
			Build();
		}
		_savedCursorVisible = Cursor.visible;
		_savedCursorLock = Cursor.lockState;
		_root.SetActive(true);
		IsOpen = true;
		_dirty = true;
		QolInputBlocker.MoveToFront();
	}

	private void Close()
	{
		ClosePopup();
		_dragging = null;
		if (_root != null)
		{
			_root.SetActive(false);
		}
		if (IsOpen)
		{
			Cursor.visible = _savedCursorVisible;
			Cursor.lockState = _savedCursorLock;
		}
		IsOpen = false;
		QolInputBlocker.NotifyClosed();
	}

	private void DestroyWindow()
	{
		if (_root != null)
		{
			Destroy(_root);
		}
		_root = null;
		_popup = null;
		_cells.Clear();
		_iconQueue.Clear();
	}

	private static void EnsureEventSystem()
	{
		if (EventSystem.current == null)
		{
			GameObject events = new GameObject("PlateUpQoL.Events", typeof(EventSystem), typeof(StandaloneInputModule));
			events.GetComponent<EventSystem>().sendNavigationEvents = false;
			DontDestroyOnLoad(events);
		}
	}

	private static Font LoadFont()
	{
		try
		{
			Font font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Source Han Sans SC", "SimHei", "Segoe UI", "Arial" }, 16);
			if (font != null)
			{
				return font;
			}
		}
		catch (Exception ex)
		{
			DesksModule.Warn("OS font unavailable: " + ex.Message);
		}
		return Resources.GetBuiltinResource<Font>("Arial.ttf");
	}

	private void Build()
	{
		_builtFor = Localisation.CurrentLocale;
		if (_font == null)
		{
			_font = LoadFont();
		}
		_root = new GameObject("PlateUpQoL.DeskWindow.Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
		DontDestroyOnLoad(_root);
		Canvas canvas = _root.GetComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = 32000;
		CanvasScaler scaler = _root.GetComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1280f, 720f);
		scaler.matchWidthOrHeight = 0.5f;
		RectTransform shade = Box(_root.transform, "Shade", new Color(0f, 0f, 0f, 0.55f)).GetComponent<RectTransform>();
		shade.anchorMin = Vector2.zero;
		shade.anchorMax = Vector2.one;
		shade.offsetMin = Vector2.zero;
		shade.offsetMax = Vector2.zero;
		GameObject window = Box(_root.transform, "Window", Panel);
		RectTransform windowRect = window.GetComponent<RectTransform>();
		windowRect.anchorMin = windowRect.anchorMax = new Vector2(0.5f, 0.5f);
		windowRect.pivot = new Vector2(0.5f, 0.5f);
		windowRect.sizeDelta = new Vector2(Width, Height);
		Transform w = window.transform;
		Place(Box(w, "Header", Dark), 0f, 0f, Width, 60f);
		Text title = MakeText(w, "Title", 20f, 0f, 400f, 60f, 22, TextAnchor.MiddleLeft);
		title.text = DeskText.T("Desks & blueprint cabinets");
		_actions = new GameObject("Actions", typeof(RectTransform));
		_actions.transform.SetParent(w, false);
		Place(_actions, Width - 580f, 8f, 500f, 44f);
		MakeButton(_actions.transform, "EnableAll", 0f, 0f, 150f, 44f, ButtonColour, DeskText.T("Enable all"), 15).onClick.AddListener(delegate
		{
			Edit((DeskKind k) => DeskOp.SetAll(k, true));
		});
		MakeButton(_actions.transform, "DisableAll", 160f, 0f, 150f, 44f, ButtonColour, DeskText.T("Disable all"), 15).onClick.AddListener(delegate
		{
			Edit((DeskKind k) => DeskOp.SetAll(k, false));
		});
		MakeButton(_actions.transform, "Reset", 320f, 0f, 170f, 44f, ButtonColour, DeskText.T("Reset order"), 15).onClick.AddListener(delegate
		{
			Edit(DeskOp.Reset);
		});
		MakeButton(w, "Close", Width - 60f, 8f, 44f, 44f, Danger, "×", 24).onClick.AddListener(Close);
		Place(Box(w, "HeaderLine", Accent), 0f, 60f, Width, 3f);
		GameObject side = Place(Box(w, "Sidebar", Dark), 16f, 76f, 200f, 530f);
		string[] labels = { "Research Desk", "Discount Desk", "Copying Desk", "Enchanting Desk", "Upgrade" };
		int[] order = { UpgradePage, 0, 1, 2, 3 };
		for (int i = 0; i < order.Length; i++)
		{
			int page = order[i];
			Button button = MakeButton(side.transform, "Side" + page, 6f, 6f + i * 52f, 188f, 46f, ButtonColour, DeskText.T(labels[page]), 17);
			button.onClick.AddListener(delegate
			{
				ClosePopup();
				_page = page;
				_dirty = true;
			});
			_side[page] = button;
		}
		_banner = MakeText(w, "Banner", 232f, 70f, Width - 248f, 30f, 15, TextAnchor.MiddleLeft);
		_banner.color = new Color(1f, 0.85f, 0.35f, 1f);
		_gridScroll = MakeScroll(w, "Grid", 228f, 104f, Width - 244f, 502f, out _gridContent);
		_gridScroll.GetComponent<Image>().color = new Color(0.07f, 0.06f, 0.15f, 1f);
		GridLayoutGroup grid = _gridContent.gameObject.AddComponent<GridLayoutGroup>();
		grid.cellSize = new Vector2(CellWidth, CellHeight);
		grid.spacing = new Vector2(10f, 10f);
		grid.padding = new RectOffset(10, 10, 10, 10);
		grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		grid.constraintCount = 4;
		_gridContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		_hint = MakeText(w, "Hint", 20f, 612f, 640f, 40f, 14, TextAnchor.MiddleLeft);
		_hint.color = new Color(1f, 1f, 1f, 0.7f);
		_status = MakeText(w, "Status", 670f, 612f, Width - 690f, 40f, 14, TextAnchor.MiddleRight);
		GameObject marker = Box(_root.transform, "DropMarker", Accent);
		marker.GetComponent<Image>().raycastTarget = false;
		_marker = marker.GetComponent<RectTransform>();
		_marker.sizeDelta = new Vector2(5f, CellHeight);
		marker.SetActive(false);
		_root.SetActive(false);
	}

	// ------------------------------------------------------------------ grid

	private bool KindPage => _page != UpgradePage;

	private DeskKind Kind => (DeskKind)_page;

	private void Refresh()
	{
		_dirty = false;
		DeskModel model = DeskNet.View;
		_shownModel = model;
		_shownVersion = model?.Version ?? int.MinValue;
		_side[3].gameObject.SetActive(model != null && (DeskKinds.InMask(model.DesksPresent, DeskKind.Enchant) || _page == 3));
		for (int p = 0; p < _side.Length; p++)
		{
			_side[p].GetComponent<Image>().color = (p == _page) ? Accent * 0.75f : ButtonColour;
		}
		_actions.SetActive(KindPage && model != null);
		_hint.text = KindPage ? DeskText.T("Drag to change the priority · click to ignore / use · F5 / Esc to close") : DeskText.T("Click a cabinet to choose its result · F5 / Esc to close");
		for (int i = _gridContent.childCount - 1; i >= 0; i--)
		{
			Destroy(_gridContent.GetChild(i).gameObject);
		}
		_cells.Clear();
		_iconQueue.Clear();
		if (model == null)
		{
			_banner.text = DeskNet.IsClient ? DeskText.T("Waiting for the host…") : DeskText.T("Only available in a restaurant");
			return;
		}
		_banner.text = "";
		if (KindPage && !DeskKinds.InMask(model.DesksPresent, Kind))
		{
			_banner.text = DeskText.F("No {0} in this restaurant yet. Settings are kept and apply once one is placed.", DeskText.T(KindLabel(Kind)));
		}
		List<CabinetInfo> cabs;
		if (KindPage)
		{
			cabs = model.VisibleInOrder(Kind);
		}
		else
		{
			cabs = new List<CabinetInfo>();
			foreach (int id in model.OrderOf(DeskKind.Research))
			{
				CabinetInfo c = model.Get(id);
				if (c != null && DeskRules.UpgradePageVisible(c))
				{
					cabs.Add(c);
				}
			}
		}
		if (cabs.Count == 0 && _banner.text.Length == 0)
		{
			_banner.text = DeskText.T("No blueprint cabinet shows here");
		}
		foreach (CabinetInfo cab in cabs)
		{
			_cells.Add(MakeCell(model, cab));
		}
	}

	private static string KindLabel(DeskKind kind)
	{
		switch (kind)
		{
		case DeskKind.Research:
			return "Research Desk";
		case DeskKind.Discount:
			return "Discount Desk";
		case DeskKind.Copy:
			return "Copying Desk";
		default:
			return "Enchanting Desk";
		}
	}

	private Cell MakeCell(DeskModel model, CabinetInfo cab)
	{
		GameObject go = Box(_gridContent, "Cab" + cab.Id, CardColour);
		Image bg = go.GetComponent<Image>();
		Cell cell = new Cell { CabId = cab.Id, Rect = go.GetComponent<RectTransform>() };
		List<string> tips = new List<string> { "(" + cab.PosX + ", " + cab.PosZ + ")" };
		Appliance current = Ecs.DeskClassifier.Appliance(cab.ApplianceId);
		bool enabled = !KindPage || model.IsEnabled(Kind, cab.Id);
		// Left: the blueprint in the cabinet.
		Icon(go.transform, 10f, 24f, cab.ApplianceId);
		Text leftName = MakeText(go.transform, "Name", 4f, 84f, 98f, 24f, 12, TextAnchor.MiddleCenter);
		leftName.text = NameOf(current);
		Text arrow = MakeText(go.transform, "Arrow", 82f, 34f, 48f, 40f, 22, TextAnchor.MiddleCenter);
		arrow.text = "→";
		// Right: what the desk will make of it.
		int right = cab.ApplianceId;
		string rightLabel = NameOf(current);
		bool question = false;
		if (!KindPage || Kind == DeskKind.Research || Kind == DeskKind.Enchant)
		{
			bool enchant = KindPage ? Kind == DeskKind.Enchant : (!cab.Has(CabFlags.CanUpgrade) && cab.Has(CabFlags.CanEnchant));
			int chosen = (cab.ChosenFor == cab.ApplianceId) ? (enchant ? cab.ChosenEnchant : cab.ChosenUpgrade) : 0;
			right = chosen;
			question = chosen == 0;
			rightLabel = question ? DeskText.T("Random") : NameOf(Ecs.DeskClassifier.Appliance(chosen));
			if (!KindPage && !enchant && cab.ChosenEnchant != 0 && cab.ChosenFor == cab.ApplianceId)
			{
				rightLabel += " / ✦" + NameOf(Ecs.DeskClassifier.Appliance(cab.ChosenEnchant));
			}
		}
		else if (Kind == DeskKind.Discount)
		{
			int purchase = current?.PurchaseCost ?? 0;
			rightLabel = cab.Price + " → " + DeskRules.DiscountedPrice(cab.Price, purchase, deskNerfs: false);
		}
		else
		{
			rightLabel = "×2";
		}
		if (question)
		{
			Text q = MakeText(go.transform, "Question", 120f, 24f, 60f, 60f, 40, TextAnchor.MiddleCenter);
			q.text = "?";
		}
		else
		{
			Icon(go.transform, 120f, 24f, right);
		}
		Text rightName = MakeText(go.transform, "Result", 108f, 84f, 100f, 24f, 12, TextAnchor.MiddleCenter);
		rightName.text = rightLabel;
		// Corner marks.
		if (KindPage)
		{
			Text number = MakeText(go.transform, "Number", 6f, 2f, 40f, 22f, 16, TextAnchor.MiddleLeft);
			int n = model.Number(Kind, cab.Id);
			number.text = (n == 0) ? "0" : n.ToString();
			number.color = enabled ? Accent : new Color(1f, 1f, 1f, 0.6f);
			if (!enabled)
			{
				tips.Add(DeskText.T("Ignored"));
			}
		}
		string mark = "";
		DeskKind markKind = KindPage ? Kind : DeskKind.Research;
		if (DeskRules.DoneTonight(markKind, cab) || (!KindPage && cab.Has(CabFlags.Upgraded)))
		{
			mark += "✓";
			tips.Add(DeskText.T("Done tonight"));
		}
		if (KindPage && DeskKinds.InMask(cab.TargetedBy, Kind))
		{
			mark += " ◎";
		}
		Text corner = MakeText(go.transform, "Mark", CellWidth - 66f, 2f, 60f, 22f, 15, TextAnchor.MiddleRight);
		corner.text = mark;
		// Colours: grey = ignored (stays in place), copy page red / yellow.
		if (KindPage && Kind == DeskKind.Copy)
		{
			switch (DeskRules.CopyStateOf(cab))
			{
			case CopyState.Full:
				bg.color = RedColour;
				tips.Add(DeskText.T("Full: already copied"));
				break;
			case CopyState.OriginalIsCopy:
				bg.color = YellowColour;
				tips.Add(DeskText.T("The original is itself a copy: it can't be copied"));
				break;
			}
		}
		if (!enabled)
		{
			bg.color = GreyColour;
			go.AddComponent<CanvasGroup>().alpha = 0.5f;
		}
		cell.Tooltip = string.Join(" · ", tips.ToArray());
		DeskCell handler = go.AddComponent<DeskCell>();
		handler.Window = this;
		handler.Cell = cell;
		return cell;
	}

	private void Icon(Transform parent, float x, float y, int applianceId)
	{
		GameObject go = new GameObject("Icon", typeof(RectTransform), typeof(RawImage));
		go.transform.SetParent(parent, false);
		Place(go, x, y, 60f, 60f);
		RawImage image = go.GetComponent<RawImage>();
		image.raycastTarget = false;
		image.color = new Color(1f, 1f, 1f, 0.08f);
		if (_icons.TryGetValue(applianceId, out var texture) && texture != null)
		{
			image.texture = texture;
			image.color = Color.white;
		}
		else if (applianceId != 0)
		{
			_iconQueue.Enqueue(new KeyValuePair<RawImage, int>(image, applianceId));
		}
	}

	/// <summary>Renders blueprint pictures a few per frame (about 6 ms) so opening never stalls.</summary>
	private void RenderIcons()
	{
		Stopwatch watch = Stopwatch.StartNew();
		while (_iconQueue.Count > 0 && watch.ElapsedMilliseconds < 6)
		{
			KeyValuePair<RawImage, int> item = _iconQueue.Dequeue();
			if (item.Key == null)
			{
				continue;
			}
			if (!_icons.TryGetValue(item.Value, out var texture))
			{
				try
				{
					GameObject prefab = Ecs.DeskClassifier.Appliance(item.Value)?.Prefab;
					texture = (prefab != null) ? Kitchen.PrefabSnapshot.GetApplianceSnapshot(prefab) : null;
				}
				catch (Exception ex)
				{
					DesksModule.Warn("no picture for " + item.Value + ": " + ex.Message);
				}
				_icons[item.Value] = texture;
			}
			if (texture != null)
			{
				item.Key.texture = texture;
				item.Key.color = Color.white;
			}
		}
	}

	private static string NameOf(Appliance appliance)
	{
		if (appliance == null)
		{
			return "";
		}
		try
		{
			string name = appliance.Info?.Get(Localisation.CurrentLocale)?.Name;
			if (string.IsNullOrEmpty(name))
			{
				name = appliance.Info?.Get(Locale.English)?.Name;
			}
			return string.IsNullOrEmpty(name) ? appliance.name : name;
		}
		catch
		{
			return appliance.name;
		}
	}

	// ------------------------------------------------------------------ input from cells

	private bool CheckCanEdit()
	{
		if (DeskNet.CanEdit)
		{
			return true;
		}
		ShowMessage(DeskText.T("The host doesn't allow clients to edit desk settings"));
		return false;
	}

	private void Edit(Func<DeskKind, DeskOp> make)
	{
		if (KindPage && DeskNet.View != null && CheckCanEdit())
		{
			DeskNet.Request(make(Kind));
			_dirty = true;
		}
	}

	internal void OnCellClick(Cell cell)
	{
		DeskModel model = DeskNet.View;
		CabinetInfo cab = model?.Get(cell.CabId);
		if (cab == null || !CheckCanEdit())
		{
			return;
		}
		if (KindPage)
		{
			DeskNet.Request(DeskOp.Enable(Kind, cab.Id, !model.IsEnabled(Kind, cab.Id)));
			_dirty = true;
		}
		else
		{
			OpenPopup(cab);
		}
	}

	internal void OnCellHover(Cell cell, bool inside)
	{
		if (inside)
		{
			ShowMessage(cell.Tooltip);
		}
	}

	internal void OnBeginDrag(Cell cell)
	{
		if (!KindPage || !CheckCanEdit())
		{
			return;
		}
		_dragging = cell;
		_dropIndex = -1;
		CanvasGroup group = cell.Rect.GetComponent<CanvasGroup>() ?? cell.Rect.gameObject.AddComponent<CanvasGroup>();
		group.alpha = 0.35f;
		group.blocksRaycasts = false;
	}

	internal void OnDrag(Vector2 screen)
	{
		if (_dragging == null)
		{
			return;
		}
		// Nearest other cell; drop before it when the pointer is on its left half, else after it.
		Cell best = null;
		float bestDistance = float.MaxValue;
		int bestIndex = -1;
		int index = 0;
		foreach (Cell c in _cells)
		{
			if (c == _dragging)
			{
				continue;
			}
			Vector2 centre = RectTransformUtility.WorldToScreenPoint(null, c.Rect.TransformPoint(c.Rect.rect.center));
			float d = (centre - screen).sqrMagnitude;
			if (d < bestDistance)
			{
				bestDistance = d;
				best = c;
				bestIndex = index;
			}
			index++;
		}
		if (best == null)
		{
			_dropIndex = 0;
			_marker.gameObject.SetActive(false);
			return;
		}
		Vector2 bestCentre = RectTransformUtility.WorldToScreenPoint(null, best.Rect.TransformPoint(best.Rect.rect.center));
		bool after = screen.x > bestCentre.x;
		_dropIndex = bestIndex + (after ? 1 : 0);
		Vector3 edge = best.Rect.TransformPoint(new Vector3(after ? best.Rect.rect.xMax + 5f : best.Rect.rect.xMin - 5f, best.Rect.rect.center.y, 0f));
		_marker.gameObject.SetActive(true);
		_marker.SetAsLastSibling();
		_marker.position = edge;
	}

	internal void OnEndDrag()
	{
		if (_dragging == null)
		{
			return;
		}
		Cell cell = _dragging;
		_dragging = null;
		_marker.gameObject.SetActive(false);
		DeskModel model = DeskNet.View;
		if (model != null && _dropIndex >= 0)
		{
			int before = model.BeforeForVisibleIndex(Kind, cell.CabId, _dropIndex);
			DeskNet.Request(DeskOp.Move(Kind, cell.CabId, before));
		}
		_dirty = true;
	}

	// ------------------------------------------------------------------ result picker (Upgrade page)

	private void OpenPopup(CabinetInfo cab)
	{
		ClosePopup();
		Appliance current = Ecs.DeskClassifier.Appliance(cab.ApplianceId);
		if (current == null)
		{
			return;
		}
		_popup = Box(_root.transform, "Picker", new Color(0f, 0f, 0f, 0.5f));
		RectTransform full = _popup.GetComponent<RectTransform>();
		full.anchorMin = Vector2.zero;
		full.anchorMax = Vector2.one;
		full.offsetMin = Vector2.zero;
		full.offsetMax = Vector2.zero;
		_popup.AddComponent<Button>().onClick.AddListener(ClosePopup);
		GameObject panel = Box(_popup.transform, "Panel", Panel);
		RectTransform rect = panel.GetComponent<RectTransform>();
		rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
		rect.pivot = new Vector2(0.5f, 0.5f);
		rect.sizeDelta = new Vector2(720f, 460f);
		Text title = MakeText(panel.transform, "Title", 20f, 8f, 600f, 40f, 19, TextAnchor.MiddleLeft);
		title.text = NameOf(current);
		MakeButton(panel.transform, "Close", 660f, 8f, 44f, 40f, Danger, "×", 22).onClick.AddListener(ClosePopup);
		float y = 56f;
		if (current.HasUpgrades)
		{
			y = PickerSection(panel.transform, y, cab, current.Upgrades, enchant: false, DeskText.T("Upgrades"));
		}
		if (current.HasEnchantments)
		{
			PickerSection(panel.transform, y, cab, current.Enchantments, enchant: true, DeskText.T("Enchantments"));
		}
		if (current.HasUpgrades && current.HasEnchantments)
		{
			// The rule of UpgradeChoicePatch / DeskRules.LeftForOtherDesk, so the result is never a surprise.
			Text note = MakeText(panel.transform, "Rule", 20f, 404f, 680f, 50f, 12, TextAnchor.MiddleLeft);
			note.text = DeskText.T("One improvement per night: with only the upgrade chosen, enchanting desks skip this cabinet (and the other way round).");
		}
	}

	private float PickerSection(Transform panel, float y, CabinetInfo cab, List<Appliance> options, bool enchant, string heading)
	{
		Text label = MakeText(panel, "Heading", 20f, y, 600f, 26f, 15, TextAnchor.MiddleLeft);
		label.text = heading;
		y += 30f;
		int chosen = (cab.ChosenFor == cab.ApplianceId) ? (enchant ? cab.ChosenEnchant : cab.ChosenUpgrade) : 0;
		List<Appliance> all = new List<Appliance> { null };
		all.AddRange(options);
		const int perRow = 5;
		for (int i = 0; i < all.Count; i++)
		{
			Appliance option = all[i];
			int id = option?.ID ?? 0;
			float x = 20f + (i % perRow) * 136f;
			float top = y + (i / perRow) * 132f;
			Button button = MakeButton(panel, "Option" + id, x, top, 128f, 124f, (id == chosen) ? Accent * 0.7f : ButtonColour, "", 13);
			Text name = MakeText(button.transform, "Name", 4f, 92f, 120f, 30f, 12, TextAnchor.MiddleCenter);
			if (option == null)
			{
				Text q = MakeText(button.transform, "Q", 34f, 14f, 60f, 70f, 44, TextAnchor.MiddleCenter);
				q.text = "?";
				name.text = DeskText.T("Random");
			}
			else
			{
				Icon(button.transform, 32f, 18f, id);
				name.text = NameOf(option);
			}
			int cabId = cab.Id;
			button.onClick.AddListener(delegate
			{
				if (CheckCanEdit())
				{
					DeskNet.Request(DeskOp.Choose(cabId, enchant, id));
				}
				ClosePopup();
				_dirty = true;
			});
		}
		return y + ((all.Count + perRow - 1) / perRow) * 132f + 8f;
	}

	private void ClosePopup()
	{
		if (_popup != null)
		{
			Destroy(_popup);
			_popup = null;
		}
	}

	private void ShowMessage(string message)
	{
		_message = message;
		_messageUntil = Time.unscaledTime + 4f;
	}

	// ------------------------------------------------------------------ uGUI helpers (same as the Picker's)

	private static GameObject Box(Transform parent, string name, Color colour)
	{
		GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
		go.transform.SetParent(parent, false);
		go.GetComponent<Image>().color = colour;
		return go;
	}

	private static GameObject Place(GameObject go, float x, float y, float width, float height)
	{
		RectTransform rect = go.GetComponent<RectTransform>();
		rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
		rect.pivot = new Vector2(0f, 1f);
		rect.anchoredPosition = new Vector2(x, 0f - y);
		rect.sizeDelta = new Vector2(width, height);
		return go;
	}

	private Text MakeText(Transform parent, string name, float x, float y, float width, float height, int size, TextAnchor anchor)
	{
		GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
		go.transform.SetParent(parent, false);
		Place(go, x, y, width, height);
		Text text = go.GetComponent<Text>();
		text.font = _font;
		text.fontSize = size;
		text.alignment = anchor;
		text.color = Color.white;
		text.horizontalOverflow = HorizontalWrapMode.Wrap;
		text.verticalOverflow = VerticalWrapMode.Truncate;
		text.resizeTextForBestFit = true;
		text.resizeTextMinSize = Mathf.Max(8, size - 6);
		text.resizeTextMaxSize = size;
		text.raycastTarget = false;
		return text;
	}

	private Button MakeButton(Transform parent, string name, float x, float y, float width, float height, Color colour, string label, int size)
	{
		GameObject go = Place(Box(parent, name, colour), x, y, width, height);
		Button button = go.AddComponent<Button>();
		ColorBlock colours = button.colors;
		colours.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
		button.colors = colours;
		Text text = MakeText(go.transform, "Label", 0f, 0f, width, height, size, TextAnchor.MiddleCenter);
		text.text = label;
		return button;
	}

	private static ScrollRect MakeScroll(Transform parent, string name, float x, float y, float width, float height, out RectTransform content)
	{
		GameObject go = Place(Box(parent, name, Color.clear), x, y, width, height);
		go.AddComponent<RectMask2D>();
		ScrollRect scroll = go.AddComponent<ScrollRect>();
		GameObject contentObject = new GameObject("Content", typeof(RectTransform));
		contentObject.transform.SetParent(go.transform, false);
		content = contentObject.GetComponent<RectTransform>();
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
}

/// <summary>Pointer events of one grid cell (click = toggle / open the picker, drag = reorder, hover = tooltip in the status bar).</summary>
internal sealed class DeskCell : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerEnterHandler, IPointerExitHandler
{
	internal DeskWindow Window;

	internal DeskWindow.Cell Cell;

	public void OnPointerClick(PointerEventData eventData)
	{
		if (!eventData.dragging && eventData.button == PointerEventData.InputButton.Left)
		{
			Window.OnCellClick(Cell);
		}
	}

	public void OnBeginDrag(PointerEventData eventData)
	{
		Window.OnBeginDrag(Cell);
	}

	public void OnDrag(PointerEventData eventData)
	{
		Window.OnDrag(eventData.position);
	}

	public void OnEndDrag(PointerEventData eventData)
	{
		Window.OnEndDrag();
	}

	public void OnPointerEnter(PointerEventData eventData)
	{
		Window.OnCellHover(Cell, inside: true);
	}

	public void OnPointerExit(PointerEventData eventData)
	{
		Window.OnCellHover(Cell, inside: false);
	}
}
