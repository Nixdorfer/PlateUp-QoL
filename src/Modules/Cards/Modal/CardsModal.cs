using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Kitchen;
using PlateUpQoL.Cards.Helpers;
using PlateUpQoL.Cards.Net;
using KitchenData;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Font = UnityEngine.Font;

namespace PlateUpQoL.Cards;

/// <summary>
/// The cards window (F7, the settings menu button, or the pause menu's "Active Cards").
/// Header: mode switch (Vanilla / Blacklist / Whitelist), search, batch enable / disable for the
/// cards currently shown, close. Left: categories. Right: a grid of cards with picture, name and
/// state badges. Click a card to enable / disable it; the star or right-click marks a favourite;
/// "Auto" toggles auto-add; "+ Run" / "- Run" add or remove the card in the current restaurant.
/// Hovering a card shows its details. In multiplayer every player edits the host's settings and
/// restaurant through the request channel (<see cref="CardsNet" />).
/// </summary>
public class CardsModal : MonoBehaviour
{
	private sealed class Cell
	{
		public CardEntry Entry;

		public GameObject Root;

		public Image Background;

		public Image Swatch;

		public Color SwatchColour;

		/// <summary>The card's kind colour (frame around icon pictures, outline of a disabled card's name).</summary>
		public Color KindColour;

		public Image Frame;

		public Outline NameOutline;

		/// <summary>The picture in colour and, once made, its greyscale copy for the disabled state.</summary>
		public Texture2D ColourTexture;

		public Texture2D GreyTexture;

		public bool GreyQueued;

		public bool ShowsGrey;

		public Text SwatchText;

		public RawImage Picture;

		public RectTransform PictureRect;

		public bool IsCardFace;

		public Text Name;

		public Image StateBg;

		public Text StateText;

		public Text Star;

		public GameObject RunRibbon;

		public Image AutoBg;

		public Text AutoText;

		public Button RunButton;

		public Image RunBg;

		public Text RunText;

		public bool PictureDone;

		public bool Visible;
	}

	private sealed class Category
	{
		public string Key;

		public string Label;

		public bool Heading;

		public bool AlwaysVisible;

		public Func<CardEntry, bool> Match;

		public Button Button;

		public Image Background;

		public Text Text;

		public int Count;
	}

	/// <summary>Forwards pointer events of a card cell (hover for details, right-click for favourite).</summary>
	private sealed class CellPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
	{
		public Action Enter;

		public Action Exit;

		public Action RightClick;

		public void OnPointerEnter(PointerEventData eventData)
		{
			Enter?.Invoke();
		}

		public void OnPointerExit(PointerEventData eventData)
		{
			Exit?.Invoke();
		}

		public void OnPointerClick(PointerEventData eventData)
		{
			if (eventData.button == PointerEventData.InputButton.Right)
			{
				RightClick?.Invoke();
			}
		}
	}

	internal const string CategoryEnabled = CardsModalKeys.Enabled;

	internal const string CategoryAll = "all";

	internal const string CategoryFavourites = CardsModalKeys.Favourites;

	internal const string CategoryRun = "run";

	internal const string CategoryAutoAdd = CardsModalKeys.AutoAdd;

	internal const string CategoryDisabled = CardsModalKeys.Disabled;

	private const float Width = 1200f;

	private const float Height = 680f;

	private const float GridX = 232f;

	private const float ContentY = 100f;

	private const float ContentHeight = 540f;

	private const float TooltipWidth = 340f;

	private const float PictureX = 8f;

	private const float PictureY = 8f;

	private const float PictureWidth = 130f;

	private const float PictureHeight = 138f;

	private const float FrameWidth = 3f;

	private const int HoverCard = 0;

	private const int HoverAuto = 1;

	private const int HoverRun = 2;

	private static readonly Color Panel = new Color(0.1f, 0.08f, 0.2f, 0.98f);

	private static readonly Color Dark = new Color(0.05f, 0.04f, 0.11f, 0.98f);

	private static readonly Color CellEnabled = new Color(0.12f, 0.3f, 0.58f, 1f);

	private static readonly Color CellDisabled = new Color(0.22f, 0.2f, 0.26f, 1f);

	private static readonly Color SideColour = new Color(0.12f, 0.3f, 0.58f, 1f);

	private static readonly Color Lime = new Color(0.55f, 0.75f, 0.18f, 1f);

	private static readonly Color Green = new Color(0.25f, 0.65f, 0.3f, 1f);

	private static readonly Color Red = new Color(0.72f, 0.2f, 0.22f, 1f);

	private static readonly Color Yellow = new Color(0.85f, 0.7f, 0.15f, 1f);

	private static readonly Color Orange = new Color(0.86f, 0.5f, 0.16f, 1f);

	private static readonly Color RunBlue = new Color(0.15f, 0.5f, 0.85f, 1f);

	private static readonly Color Gold = new Color(1f, 0.82f, 0.25f, 1f);

	private static readonly Color Muted = new Color(1f, 1f, 1f, 0.4f);

	private static readonly Color DisabledName = new Color(0.82f, 0.82f, 0.82f, 1f);

	private static readonly Color ButtonGrey = new Color(0.3f, 0.3f, 0.38f, 1f);

	private static CardsModal _instance;

	private Font _font;

	private GameObject _root;

	private RectTransform _window;

	private InputField _search;

	private readonly Button[] _modeButtons = new Button[3];

	private readonly Image[] _modeBackgrounds = new Image[3];

	private readonly Text[] _modeTexts = new Text[3];

	private Text _enableAllText;

	private Text _disableAllText;

	private Text _info;

	private Text _status;

	private ScrollRect _gridScroll;

	private RectTransform _gridContent;

	private RectTransform _sideContent;

	private GameObject _tooltip;

	private RectTransform _tooltipRect;

	private RectTransform _tooltipEdge;

	private Text _tooltipText;

	private Cell _hovered;

	private readonly List<Cell> _cells = new List<Cell>();

	private readonly Dictionary<int, Cell> _cellById = new Dictionary<int, Cell>();

	private readonly List<Category> _categories = new List<Category>();

	private readonly Queue<Cell> _pictureQueue = new Queue<Cell>();

	/// <summary>Disabled cells waiting for their greyscale picture (made a few per frame).</summary>
	private readonly List<Cell> _greyQueue = new List<Cell>();

	/// <summary>Cards listed by the selected state category (Enabled, Disabled, ★, Auto-add) since it was entered.</summary>
	private readonly CategorySnapshot _snapshot = new CategorySnapshot();

	private HashSet<int> _active = new HashSet<int>();

	private string _selected = CategoryAll;

	private string _query = "";

	private int _visibleCount;

	private Locale _builtLocale;

	private int _builtCatalogRevision = -1;

	private string _builtCatalogSignature = "";

	private int _badgeRevision = -1;

	private int _operationRevision = -1;

	private float _nextActiveRead;

	private bool? _batchArmed;

	private float _batchArmedUntil;

	private string _notice = "";

	private bool _noticeFailure;

	private float _noticeUntil;

	private bool _savedCursorVisible;

	private CursorLockMode _savedCursorLock;

	private bool _capturing;

	private int _hoverPart;

	private int _hoverMode = -1;

	private string _autoOnLabel = "";

	private string _autoOffLabel = "";

	private int _shownMode = -1;

	private int _shownRole = -1;

	private string _shownWarning;

	private int _statusVisible = -1;

	private int _statusTotal = -1;

	private string _statusQuery;

	private string _statusNotice;

	private bool _statusNoticeShown;

	/// <summary>This player's undo / redo stacks (Ctrl+Z, Ctrl+Y / Ctrl+Shift+Z).</summary>
	private readonly UndoHistory _history = new UndoHistory();

	/// <summary>"+ Run" / "- Run" of this window still being applied by the restaurant, by card id.</summary>
	private readonly Dictionary<int, RunStep> _runSteps = new Dictionary<int, RunStep>();

	/// <summary>
	/// This window's operations (clicks, undo, redo) still waiting for their result, with the time they
	/// started. Ctrl+Z / Ctrl+Y wait for them, so the stacks always hold what the player has seen happen.
	/// </summary>
	private readonly Dictionary<UndoEntry, float> _inFlight = new Dictionary<UndoEntry, float>();

	/// <summary>An operation older than this no longer holds the keys (its result may never come).</summary>
	private const float InFlightLimit = CardsNet.ReplyTimeout + 15f;

	private bool _undoScopeKnown;

	private bool _undoShared;

	private SceneType _undoScene;

	private bool _undoInKitchen;

	/// <summary>
	/// True while the cards window is open. Other mods can read this (for example to ignore the
	/// mouse wheel for camera zoom while the window is scrolling).
	/// </summary>
	public static bool IsOpen { get; private set; }

	internal static CardsModal Instance => _instance;

	/// <summary>Frame of the window object's last Update (the F7 hotkey is read there).</summary>
	internal static int LastUpdateFrame { get; private set; } = -1;

	/// <summary>How many times the window object had to be (re)created by the self-heal hook.</summary>
	internal static int HealCount { get; private set; }

	private static bool _healHooked;

	private static float _nextHeal;

	private static int _createdFrame;

	internal static void EnsureCreated()
	{
		if (_instance == null)
		{
			GameObject gameObject = new GameObject("Cards Manager Window");
			UnityEngine.Object.DontDestroyOnLoad(gameObject);
			_createdFrame = Time.frameCount;
			_instance = gameObject.AddComponent<CardsModal>();
			OperationLog.Initialise();
		}
	}

	/// <summary>
	/// A MonoBehaviour created during mod activation is destroyed by the game's boot sequence (or never
	/// ticks), which would leave F7 dead until the window is opened from a menu. So the window object is
	/// created lazily from a per-frame render callback once the boot is over, and recreated whenever it
	/// disappears or stops updating.
	/// </summary>
	internal static void HookSelfHeal()
	{
		if (!_healHooked)
		{
			_healHooked = true;
			Application.onBeforeRender += Heal;
		}
	}

	private static void Heal()
	{
		try
		{
			bool alive = _instance != null;
			if (alive && Time.frameCount - Math.Max(LastUpdateFrame, _createdFrame) < 60)
			{
				return;
			}
			if (Time.realtimeSinceStartup < _nextHeal)
			{
				return;
			}
			_nextHeal = Time.realtimeSinceStartup + 1f;
			// Objects created while the game is still booting are destroyed by it; wait for the title screen.
			if (GameInfo.CurrentScene == SceneType.Null && UnityEngine.Object.FindObjectOfType<MainMenuView>() == null)
			{
				return;
			}
			if (alive)
			{
				CardsModule.LogWarning("Cards window object stopped updating; recreating it.");
				UnityEngine.Object.Destroy(_instance.gameObject);
				_instance = null;
			}
			EnsureCreated();
			HealCount++;
		}
		catch (Exception ex)
		{
			CardsModule.LogError("Cards window self-heal: " + ex.Message);
		}
	}

	/// <summary>Opens the window, optionally on a category (e.g. <see cref="CategoryRun" />).</summary>
	internal static void Open(string category)
	{
		EnsureCreated();
		_instance.OpenWindow(category);
	}

	internal static void Close()
	{
		if (_instance != null)
		{
			_instance.CloseWindow();
		}
	}

	internal static void Toggle()
	{
		if (IsOpen)
		{
			Close();
		}
		else
		{
			Open(null);
		}
	}

	private void Awake()
	{
		CardsManagerController.OperationCompleted += OnOperationCompleted;
	}

	private void OnDestroy()
	{
		CardsManagerController.OperationCompleted -= OnOperationCompleted;
		if (IsOpen)
		{
			IsOpen = false;
			CardsInputBlocker.NotifyClosed();
		}
	}

	private void Update()
	{
		LastUpdateFrame = Time.frameCount;
		try
		{
			CardsNet.Tick();
			CardsInputBlocker.Ensure();
			TrackUndoScope();
			FitWindow();
			bool keys = global::PlateUpQoL.Core.UI.QolUiHost.ExternalKeysFree;
			if (keys && global::PlateUpQoL.Core.Input.QolKeys.KeyDown(global::PlateUpQoL.Core.Input.QolKeys.CodeOf(global::PlateUpQoL.Core.Input.QolAction.Cards)) && !OtherTextFieldFocused() && (IsOpen || (global::PlateUpQoL.Core.Settings.Registry.CardsSettings.Window?.On ?? true)))
			{
				Toggle();
			}
			else if (keys && IsOpen && Input.GetKeyDown(KeyCode.Escape))
			{
				CloseWindow();
			}
			if (!IsOpen)
			{
				return;
			}
			if (!_capturing)
			{
				Cursor.visible = true;
				Cursor.lockState = CursorLockMode.None;
			}
			HandleUndoKeys();
			if (_builtLocale != Localisation.CurrentLocale)
			{
				RebuildForLanguage();
			}
			SyncCatalog(force: false);
			if (Time.unscaledTime >= _nextActiveRead)
			{
				_nextActiveRead = Time.unscaledTime + 0.5f;
				ReadActive();
				// Host / client status can change while the window is open.
				RefreshMode();
			}
			if (_badgeRevision != CardsModule.SettingsRevision || _operationRevision != OperationLog.Revision)
			{
				RefreshState();
			}
			if (_batchArmed.HasValue && Time.unscaledTime > _batchArmedUntil)
			{
				_batchArmed = null;
				UpdateBatchLabels();
			}
			RenderPictures();
			UpdateStatus();
		}
		catch (Exception ex)
		{
			CardsModule.LogError("Cards window: " + ex);
		}
	}

	private static bool OtherTextFieldFocused()
	{
		GameObject selected = EventSystem.current?.currentSelectedGameObject;
		if (selected == null)
		{
			return false;
		}
		InputField field = selected.GetComponent<InputField>();
		if (field != null && field.isFocused)
		{
			return _instance == null || _instance._root == null || !selected.transform.IsChildOf(_instance._root.transform);
		}
		return false;
	}

	private void OpenWindow(string category)
	{
		if (_root != null && _builtLocale != Localisation.CurrentLocale)
		{
			DestroyWindow();
		}
		if (_root == null)
		{
			BuildWindow();
		}
		SyncCatalog(force: false);
		EnsureEventSystem();
		CardPictures.Prepare();
		if (!IsOpen)
		{
			_savedCursorVisible = Cursor.visible;
			_savedCursorLock = Cursor.lockState;
		}
		Input.imeCompositionMode = IMECompositionMode.On;
		IsOpen = true;
		CardsInputBlocker.MoveToFront();
		_root.SetActive(value: true);
		Canvas.ForceUpdateCanvases();
		FitWindow();
		if (!string.IsNullOrEmpty(category))
		{
			_search.text = "";
			_selected = category;
		}
		ReadActive();
		RefreshMode();
		RefreshState();
		Refresh(resetScroll: true, reenter: true);
		_search.ActivateInputField();
		EventSystem.current?.SetSelectedGameObject(_search.gameObject);
	}

	private void CloseWindow()
	{
		bool wasOpen = IsOpen || (_root != null && _root.activeSelf);
		IsOpen = false;
		if (!wasOpen)
		{
			return;
		}
		CardsInputBlocker.NotifyClosed();
		HideTooltip();
		_batchArmed = null;
		if (_root != null)
		{
			GameObject selected = EventSystem.current?.currentSelectedGameObject;
			if (selected != null && selected.transform.IsChildOf(_root.transform))
			{
				EventSystem.current.SetSelectedGameObject(null);
			}
			_root.SetActive(value: false);
		}
		Input.imeCompositionMode = IMECompositionMode.Auto;
		Cursor.visible = _savedCursorVisible;
		Cursor.lockState = _savedCursorLock;
	}

	private void DestroyWindow()
	{
		if (_root != null)
		{
			UnityEngine.Object.Destroy(_root);
		}
		_root = null;
		_cells.Clear();
		_cellById.Clear();
		_categories.Clear();
		_pictureQueue.Clear();
		_greyQueue.Clear();
		_snapshot.Invalidate();
		_hovered = null;
		_builtCatalogRevision = -1;
		_builtCatalogSignature = "";
	}

	private void RebuildForLanguage()
	{
		string query = ((_search != null) ? _search.text : "");
		DestroyWindow();
		BuildWindow();
		SyncCatalog(force: true);
		_root.SetActive(IsOpen);
		_search.text = query;
		RefreshMode();
		RefreshState();
		Refresh(resetScroll: true, reenter: true);
	}

	/// <summary>
	/// The window has a fixed layout of <see cref="Width" /> x <see cref="Height" /> canvas units. On
	/// screens that are not 16:9 (ultra-wide, 4:3) the canvas is smaller than that in one direction, so
	/// the window is scaled down uniformly to fit.
	/// </summary>
	private void FitWindow()
	{
		if (_window == null || _root == null)
		{
			return;
		}
		Vector2 size = ((RectTransform)_root.transform).rect.size;
		float scale = CardRules.FitScale(size.x, size.y, Width, Height, 8f);
		if (Mathf.Abs(_window.localScale.x - scale) > 0.001f)
		{
			_window.localScale = new Vector3(scale, scale, 1f);
		}
	}

	private static void EnsureEventSystem()
	{
		if (EventSystem.current == null)
		{
			GameObject gameObject = new GameObject("Cards Manager Events", typeof(EventSystem), typeof(StandaloneInputModule));
			gameObject.GetComponent<EventSystem>().sendNavigationEvents = false;
			UnityEngine.Object.DontDestroyOnLoad(gameObject);
		}
	}

	/// <summary>An OS font that covers both Latin and CJK text, so card names never show as boxes.</summary>
	private static Font LoadFont()
	{
		try
		{
			Font font = Font.CreateDynamicFontFromOSFont(new string[8] { "Microsoft YaHei UI", "Microsoft YaHei", "Microsoft JhengHei UI", "PingFang SC", "Noto Sans CJK SC", "Source Han Sans SC", "SimHei", "Arial" }, 16);
			if (font != null)
			{
				return font;
			}
		}
		catch (Exception ex)
		{
			CardsModule.LogWarning("OS font unavailable: " + ex.Message);
		}
		return Resources.GetBuiltinResource<Font>("Arial.ttf");
	}

	private void BuildWindow()
	{
		_builtLocale = Localisation.CurrentLocale;
		if (_font == null)
		{
			_font = LoadFont();
		}
		_autoOffLabel = CMText.Get("btn.autoadd");
		_autoOnLabel = "√ " + _autoOffLabel;
		_shownMode = -1;
		_statusVisible = -1;
		HideTooltip();
		_root = new GameObject("Cards Manager Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
		_root.transform.SetParent(base.transform, worldPositionStays: false);
		Canvas canvas = _root.GetComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = 32001;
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
		_window = window.GetComponent<RectTransform>();
		_window.anchorMin = (_window.anchorMax = new Vector2(0.5f, 0.5f));
		_window.pivot = new Vector2(0.5f, 0.5f);
		_window.sizeDelta = new Vector2(Width, Height);
		_window.anchoredPosition = Vector2.zero;
		Transform w = window.transform;
		Place(Box(w, "Header", Dark), 0f, 0f, Width, 64f);
		for (int i = 0; i < 3; i++)
		{
			int mode = i;
			_modeButtons[i] = MakeButton(w, "Mode " + i, 16f + (float)i * 100f, 10f, 96f, 44f, ButtonGrey, out _modeTexts[i], 16);
			_modeBackgrounds[i] = _modeButtons[i].GetComponent<Image>();
			_modeTexts[i].text = CMText.Get(ModeKey(i));
			_modeTexts[i].resizeTextForBestFit = true;
			_modeTexts[i].resizeTextMinSize = 10;
			_modeTexts[i].resizeTextMaxSize = 16;
			_modeButtons[i].onClick.AddListener(delegate
			{
				SetMode(mode);
			});
			CellPointer modePointer = _modeButtons[i].gameObject.AddComponent<CellPointer>();
			modePointer.Enter = delegate
			{
				ShowModeTooltip(mode);
			};
			modePointer.Exit = delegate
			{
				if (_hoverMode == mode)
				{
					HideTooltip();
				}
			};
		}
		_search = MakeSearchField(w, 330f, 10f, 420f, 44f);
		_search.onValueChanged.AddListener(delegate
		{
			HideTooltip();
			Refresh(resetScroll: true);
		});
		Button enableAll = MakeButton(w, "Enable all", 766f, 10f, 172f, 44f, Green, out _enableAllText, 15);
		enableAll.onClick.AddListener(delegate
		{
			Batch(value: true);
		});
		Button disableAll = MakeButton(w, "Disable all", 946f, 10f, 172f, 44f, Red, out _disableAllText, 15);
		disableAll.onClick.AddListener(delegate
		{
			Batch(value: false);
		});
		foreach (Text text in new Text[2] { _enableAllText, _disableAllText })
		{
			text.resizeTextForBestFit = true;
			text.resizeTextMinSize = 10;
			text.resizeTextMaxSize = 15;
		}
		UpdateBatchLabels();
		Text closeText;
		Button close = MakeButton(w, "Close", Width - 60f, 10f, 44f, 44f, new Color(0.55f, 0.16f, 0.2f, 1f), out closeText, 24);
		closeText.text = "×";
		close.onClick.AddListener(CloseWindow);
		Place(Box(w, "HeaderLine", Lime), 0f, 64f, Width, 3f);
		_info = MakeText(w, "Info", 20f, 70f, Width - 40f, 26f, 14, TextAnchor.MiddleLeft);
		_info.color = new Color(1f, 1f, 1f, 0.75f);
		ScrollRect sideScroll = MakeScroll(w, "Sidebar", 16f, ContentY, 204f, ContentHeight, out _sideContent);
		sideScroll.GetComponent<Image>().color = Dark;
		VerticalLayoutGroup list = _sideContent.gameObject.AddComponent<VerticalLayoutGroup>();
		list.spacing = 4f;
		list.padding = new RectOffset(4, 4, 4, 4);
		list.childControlHeight = true;
		list.childControlWidth = true;
		list.childForceExpandHeight = false;
		list.childForceExpandWidth = true;
		_sideContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		_gridScroll = MakeScroll(w, "Grid", GridX, ContentY, Width - GridX - 16f, ContentHeight, out _gridContent);
		_gridScroll.GetComponent<Image>().color = new Color(0.07f, 0.06f, 0.15f, 1f);
		_gridScroll.onValueChanged.AddListener(delegate
		{
			HideTooltip();
		});
		GridLayoutGroup grid = _gridContent.gameObject.AddComponent<GridLayoutGroup>();
		grid.cellSize = new Vector2(146f, 236f);
		grid.spacing = new Vector2(10f, 10f);
		grid.padding = new RectOffset(10, 10, 10, 10);
		grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		grid.constraintCount = 6;
		_gridContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		_status = MakeText(w, "Status", 20f, 646f, Width - 40f, 28f, 14, TextAnchor.MiddleLeft);
		_tooltip = Box(w, "Tooltip", new Color(0.03f, 0.03f, 0.07f, 0.97f));
		_tooltip.GetComponent<Image>().raycastTarget = false;
		_tooltipRect = Place(_tooltip, 0f, 0f, TooltipWidth, 100f).GetComponent<RectTransform>();
		GameObject edge = Place(Box(_tooltip.transform, "Edge", Lime), 0f, 0f, 3f, 100f);
		edge.GetComponent<Image>().raycastTarget = false;
		_tooltipEdge = edge.GetComponent<RectTransform>();
		_tooltipText = MakeText(_tooltip.transform, "Text", 12f, 8f, TooltipWidth - 22f, 84f, 14, TextAnchor.UpperLeft);
		_tooltipText.verticalOverflow = VerticalWrapMode.Overflow;
		_tooltip.SetActive(value: false);
		_root.SetActive(value: false);
	}

	/// <summary>Builds the card cells and sidebar when the set of cards (or registered pages / mods) changed.</summary>
	private void SyncCatalog(bool force)
	{
		if (_root == null || GameData.Main == null)
		{
			return;
		}
		int revision = UnlockHelpers.CatalogRevision;
		if (!force && revision == _builtCatalogRevision && _cells.Count > 0)
		{
			return;
		}
		_builtCatalogRevision = revision;
		List<CardEntry> entries = CardCatalog.Build();
		string signature = string.Join(",", entries.Select((CardEntry e) => e.Id + ":" + (e.ModName ?? "") + ":" + string.Join("|", e.Pages)));
		if (!force && signature == _builtCatalogSignature && _cells.Count == entries.Count)
		{
			return;
		}
		_builtCatalogSignature = signature;
		HideTooltip();
		foreach (Cell cell in _cells)
		{
			UnityEngine.Object.Destroy(cell.Root);
		}
		_cells.Clear();
		_cellById.Clear();
		_pictureQueue.Clear();
		_greyQueue.Clear();
		foreach (CardEntry entry in entries)
		{
			Cell cell2 = MakeCell(entry);
			_cells.Add(cell2);
			_cellById[entry.Id] = cell2;
		}
		BuildCategories(entries);
		RefreshState();
		Refresh(resetScroll: false);
	}

	private void BuildCategories(List<CardEntry> entries)
	{
		foreach (Category category in _categories)
		{
			if (category.Button != null)
			{
				UnityEngine.Object.Destroy(category.Button.gameObject);
			}
			else if (category.Text != null)
			{
				UnityEngine.Object.Destroy(category.Text.gameObject);
			}
		}
		_categories.Clear();
		AddCategory(CategoryEnabled, CMText.Get("cat.enabled"), (CardEntry e) => UnlockHelpers.GetEnabledState(e.Unlock), always: true);
		AddCategory(CategoryAll, CMText.Get("cat.all"), (CardEntry e) => true, always: true);
		AddCategory(CategoryFavourites, CMText.Get("cat.fav"), (CardEntry e) => CardCatalog.IsFavourite(e.Id), always: true);
		AddCategory(CategoryRun, CMText.Get("cat.run"), (CardEntry e) => _active.Contains(e.Id), always: false);
		AddCategory(CategoryAutoAdd, CMText.Get("cat.autoadd"), (CardEntry e) => UnlockHelpers.GetAutoAddState(e.Unlock), always: false);
		AddCategory(CategoryDisabled, CMText.Get("cat.disabled"), (CardEntry e) => !UnlockHelpers.GetEnabledState(e.Unlock), always: false);
		AddHeading("h:dishes", CMText.Get("cat.head.dishes"));
		foreach (CardKind kind in new CardKind[6]
		{
			CardKind.Main,
			CardKind.Side,
			CardKind.Starter,
			CardKind.Dessert,
			CardKind.Extra,
			CardKind.OtherDish
		})
		{
			CardKind k = kind;
			AddCategory("kind:" + kind, CardCatalog.KindLabel(kind), (CardEntry e) => e.Kind == k, always: false);
		}
		AddHeading("h:cards", CMText.Get("cat.head.cards"));
		foreach (CardKind kind2 in new CardKind[8]
		{
			CardKind.Customers,
			CardKind.Effects,
			CardKind.Themes,
			CardKind.Franchise,
			CardKind.HeatChill,
			CardKind.Halloween,
			CardKind.Settings,
			CardKind.Other
		})
		{
			CardKind k2 = kind2;
			AddCategory("kind:" + kind2, CardCatalog.KindLabel(kind2), (CardEntry e) => e.Kind == k2, always: false);
		}
		AddHeading("h:mods", CMText.Get("cat.head.mods"));
		foreach (string mod in (from e in entries
			where e.ModName != null
			select e.ModName).Distinct().OrderBy((string n) => n, StringComparer.OrdinalIgnoreCase))
		{
			string m = mod;
			AddCategory("mod:" + mod, mod, (CardEntry e) => e.ModName == m, always: false);
		}
		foreach (string page in (from e in entries
			from p in e.Pages
			select p).Distinct().OrderBy((string n) => n, StringComparer.OrdinalIgnoreCase))
		{
			string p2 = page;
			AddCategory("page:" + page, "· " + page, (CardEntry e) => e.Pages.Contains(p2), always: false);
		}
	}

	private void AddCategory(string key, string label, Func<CardEntry, bool> match, bool always)
	{
		GameObject gameObject = Box(_sideContent, "Category " + key, SideColour);
		gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;
		Button button = gameObject.AddComponent<Button>();
		ColorBlock colors = button.colors;
		colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
		colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.45f);
		button.colors = colors;
		Category category = new Category
		{
			Key = key,
			Label = label,
			AlwaysVisible = always,
			Match = match,
			Button = button,
			Background = gameObject.GetComponent<Image>(),
			Text = MakeText(gameObject.transform, "Label", 10f, 0f, 180f, 34f, 15, TextAnchor.MiddleLeft)
		};
		category.Text.resizeTextForBestFit = true;
		category.Text.resizeTextMinSize = 10;
		category.Text.resizeTextMaxSize = 15;
		button.onClick.AddListener(delegate
		{
			SelectCategory(category.Key);
		});
		_categories.Add(category);
	}

	private void AddHeading(string key, string label)
	{
		Text text = MakeText(_sideContent, "Heading " + key, 0f, 0f, 190f, 24f, 13, TextAnchor.LowerLeft);
		text.gameObject.AddComponent<LayoutElement>().preferredHeight = 24f;
		text.text = "  " + label;
		text.color = Lime;
		text.fontStyle = FontStyle.Bold;
		_categories.Add(new Category
		{
			Key = key,
			Label = label,
			Heading = true,
			Text = text
		});
	}

	private Cell MakeCell(CardEntry entry)
	{
		GameObject gameObject = Box(_gridContent, "Card " + entry.Id, CellEnabled);
		Button button = gameObject.AddComponent<Button>();
		ColorBlock colors = button.colors;
		colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
		colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
		button.colors = colors;
		Cell cell = new Cell
		{
			Entry = entry,
			Root = gameObject,
			Background = gameObject.GetComponent<Image>()
		};
		Color swatch = new Color(0.35f, 0.35f, 0.45f, 1f);
		try
		{
			swatch = entry.Unlock.Colour;
			swatch.a = 1f;
		}
		catch (Exception)
		{
		}
		cell.KindColour = swatch;
		cell.SwatchColour = Color.Lerp(swatch, new Color(0.1f, 0.1f, 0.15f, 1f), 0.35f);
		// Kind-coloured frame around icon pictures; stays in colour when the card is disabled.
		cell.Frame = Place(Box(gameObject.transform, "Frame", swatch), PictureX - FrameWidth, PictureY - FrameWidth, PictureWidth + FrameWidth * 2f, PictureHeight + FrameWidth * 2f).GetComponent<Image>();
		cell.Frame.raycastTarget = false;
		cell.Swatch = Place(Box(gameObject.transform, "Swatch", cell.SwatchColour), PictureX, PictureY, PictureWidth, PictureHeight).GetComponent<Image>();
		cell.Swatch.raycastTarget = false;
		cell.SwatchText = MakeText(gameObject.transform, "Kind", PictureX + 4f, PictureY, PictureWidth - 8f, PictureHeight, 15, TextAnchor.MiddleCenter);
		cell.SwatchText.text = CardCatalog.KindLabel(entry.Kind);
		cell.SwatchText.color = new Color(1f, 1f, 1f, 0.8f);
		GameObject picture = new GameObject("Picture", typeof(RectTransform), typeof(RawImage));
		picture.transform.SetParent(gameObject.transform, worldPositionStays: false);
		Place(picture, PictureX, PictureY, PictureWidth, PictureHeight);
		cell.Picture = picture.GetComponent<RawImage>();
		cell.Picture.raycastTarget = false;
		cell.Picture.color = new Color(1f, 1f, 1f, 0f);
		cell.PictureRect = picture.GetComponent<RectTransform>();
		// Below the picture, so it never hides part of a card face.
		cell.RunRibbon = Place(Box(gameObject.transform, "Run", RunBlue), PictureX, PictureY + PictureHeight + 2f, PictureWidth, 18f);
		cell.RunRibbon.GetComponent<Image>().raycastTarget = false;
		Text ribbonText = MakeText(cell.RunRibbon.transform, "Label", 0f, 0f, PictureWidth, 18f, 12, TextAnchor.MiddleCenter);
		ribbonText.text = CMText.Get("badge.run");
		cell.StateBg = Place(Box(gameObject.transform, "State", Green), 3f, 3f, 22f, 22f).GetComponent<Image>();
		cell.StateBg.raycastTarget = false;
		cell.StateText = MakeText(cell.StateBg.transform, "Label", 0f, 0f, 22f, 22f, 16, TextAnchor.MiddleCenter);
		Text starText;
		Button star = MakeButton(gameObject.transform, "Favourite", 120f, 3f, 23f, 23f, new Color(0f, 0f, 0f, 0.45f), out starText, 16);
		cell.Star = starText;
		star.onClick.AddListener(delegate
		{
			ToggleFavourite(cell);
		});
		cell.Name = MakeText(gameObject.transform, "Name", 4f, 166f, 138f, 38f, 15, TextAnchor.MiddleCenter);
		cell.Name.text = entry.Name;
		cell.Name.resizeTextForBestFit = true;
		cell.Name.resizeTextMinSize = 10;
		cell.Name.resizeTextMaxSize = 15;
		cell.NameOutline = cell.Name.gameObject.AddComponent<Outline>();
		cell.NameOutline.effectColor = swatch;
		cell.NameOutline.effectDistance = new Vector2(1.5f, -1.5f);
		cell.NameOutline.enabled = false;
		Text autoText;
		Button auto = MakeButton(gameObject.transform, "AutoAdd", 6f, 208f, 64f, 22f, ButtonGrey, out autoText, 13);
		cell.AutoBg = auto.GetComponent<Image>();
		cell.AutoText = autoText;
		autoText.text = _autoOffLabel;
		autoText.resizeTextForBestFit = true;
		autoText.resizeTextMinSize = 9;
		autoText.resizeTextMaxSize = 13;
		auto.onClick.AddListener(delegate
		{
			ToggleAutoAdd(cell);
		});
		Text runText;
		cell.RunButton = MakeButton(gameObject.transform, "RunChange", 76f, 208f, 64f, 22f, RunBlue, out runText, 13);
		cell.RunBg = cell.RunButton.GetComponent<Image>();
		cell.RunText = runText;
		cell.RunButton.onClick.AddListener(delegate
		{
			ChangeRun(cell);
		});
		AddPartTooltip(auto.gameObject, cell, HoverAuto);
		AddPartTooltip(cell.RunButton.gameObject, cell, HoverRun);
		button.onClick.AddListener(delegate
		{
			ToggleEnabled(cell);
		});
		CellPointer pointer = gameObject.AddComponent<CellPointer>();
		pointer.Enter = delegate
		{
			ShowTooltip(cell);
		};
		pointer.Exit = delegate
		{
			if (_hovered == cell)
			{
				HideTooltip();
			}
		};
		pointer.RightClick = delegate
		{
			ToggleFavourite(cell);
		};
		return cell;
	}

	// ----- state -----

	private void ReadActive()
	{
		HashSet<int> ids;
		try
		{
			ids = CardCatalog.ReadActiveIds();
		}
		catch (Exception ex)
		{
			CardsModule.LogWarning("Could not read the current cards: " + ex.Message);
			ids = new HashSet<int>();
		}
		if (!ids.SetEquals(_active))
		{
			_active = ids;
			RefreshState();
			if (_selected == CategoryRun)
			{
				Refresh(resetScroll: false);
			}
		}
	}

	/// <summary>Updates every cell's badges and the sidebar counts after a preference or run change.</summary>
	private void RefreshState()
	{
		_badgeRevision = CardsModule.SettingsRevision;
		_operationRevision = OperationLog.Revision;
		bool inKitchen = CardsNet.InKitchen;
		bool canChangeRun = CardsNet.CanChangeRun;
		foreach (Cell cell in _cells)
		{
			UpdateCell(cell, inKitchen, canChangeRun);
		}
		UpdateSidebar();
		RefreshMode();
		if (_tooltip != null && _tooltip.activeSelf)
		{
			if (_hovered != null)
			{
				ShowTooltip(_hovered, _hoverPart);
			}
			else if (_hoverMode >= 0)
			{
				ShowModeTooltip(_hoverMode);
			}
		}
	}

	private void UpdateCell(Cell cell, bool inKitchen, bool canChangeRun)
	{
		Unlock unlock = cell.Entry.Unlock;
		bool enabled = UnlockHelpers.GetEnabledState(unlock);
		cell.Background.color = (enabled ? CellEnabled : CellDisabled);
		cell.StateBg.color = (enabled ? Green : Red);
		cell.StateText.text = (enabled ? "√" : "×");
		// Disabled: grey picture and grey name, but the kind colour stays (card-face frame and title
		// outline, the frame around icon pictures, the outline of the name).
		cell.Name.color = (enabled ? Color.white : DisabledName);
		cell.NameOutline.enabled = !enabled;
		bool hasPicture = cell.PictureDone && cell.ColourTexture != null;
		bool grey = false;
		if (hasPicture)
		{
			if (!enabled && cell.GreyTexture == null && !cell.GreyQueued)
			{
				cell.GreyQueued = true;
				_greyQueue.Add(cell);
			}
			grey = !enabled && cell.GreyTexture != null;
			cell.Picture.texture = (grey ? cell.GreyTexture : cell.ColourTexture);
		}
		cell.ShowsGrey = grey;
		// Until its greyscale copy is ready a disabled picture is shown faded, as before.
		cell.Picture.color = new Color(1f, 1f, 1f, (!hasPicture) ? 0f : ((enabled || grey) ? 1f : 0.4f));
		bool faceShown = hasPicture && cell.IsCardFace;
		Color swatch = (enabled ? cell.SwatchColour : GreyOf(cell.SwatchColour));
		swatch.a = (faceShown ? 0f : 1f);
		cell.Swatch.color = swatch;
		cell.Frame.color = cell.KindColour;
		cell.Frame.gameObject.SetActive(!faceShown);
		bool favourite = CardCatalog.IsFavourite(cell.Entry.Id);
		cell.Star.text = (favourite ? "★" : "☆");
		cell.Star.color = (favourite ? Gold : Color.white);
		bool inRun = _active.Contains(cell.Entry.Id);
		cell.RunRibbon.SetActive(inRun);
		switch (AutoAddPresentation.GetState(unlock))
		{
		case AutoAddIndicatorState.Ready:
			cell.AutoBg.color = Green;
			break;
		case AutoAddIndicatorState.MissingRequirement:
			cell.AutoBg.color = Yellow;
			break;
		case AutoAddIndicatorState.Blocked:
			cell.AutoBg.color = Red;
			break;
		default:
			cell.AutoBg.color = ButtonGrey;
			break;
		}
		bool autoOn = UnlockHelpers.GetAutoAddState(unlock);
		// The label itself says whether auto-add is on; the colour says whether it can work.
		cell.AutoText.text = (autoOn ? _autoOnLabel : _autoOffLabel);
		cell.AutoText.color = (autoOn ? Color.white : new Color(1f, 1f, 1f, 0.6f));
		cell.RunButton.gameObject.SetActive(inKitchen);
		if (inKitchen)
		{
			bool pending = CardsNet.IsPending(cell.Entry.Id);
			cell.RunText.text = (pending ? "…" : CMText.Get(inRun ? "btn.run.remove" : "btn.run.add"));
			cell.RunButton.interactable = canChangeRun && !pending;
			cell.RunBg.color = (inRun ? Orange : RunBlue);
		}
	}

	private void UpdateSidebar()
	{
		bool searching = _query.Length > 0;
		bool inKitchen = CardsNet.InKitchen;
		foreach (Category category in _categories)
		{
			if (category.Heading)
			{
				continue;
			}
			int count = 0;
			foreach (Cell cell in _cells)
			{
				if (category.Match(cell.Entry))
				{
					count++;
				}
			}
			category.Count = count;
			category.Text.text = category.Label + "  (" + count + ")";
			category.Button.interactable = !searching || category.Key == CategoryAll;
			category.Background.color = ((category.Key == _selected) ? Lime : SideColour);
			category.Text.color = (category.Button.interactable ? Color.white : Muted);
			bool visible = category.AlwaysVisible || count > 0 || category.Key == _selected || (category.Key == CategoryRun && inKitchen);
			category.Button.gameObject.SetActive(visible);
		}
		// A heading is shown when any category below it (up to the next heading) is shown.
		for (int i = 0; i < _categories.Count; i++)
		{
			if (!_categories[i].Heading)
			{
				continue;
			}
			bool any = false;
			for (int j = i + 1; j < _categories.Count && !_categories[j].Heading; j++)
			{
				any |= _categories[j].Button.gameObject.activeSelf;
			}
			_categories[i].Text.gameObject.SetActive(any);
		}
	}

	private Category FindCategory(string key)
	{
		foreach (Category category in _categories)
		{
			if (!category.Heading && category.Key == key)
			{
				return category;
			}
		}
		return null;
	}

	private void Refresh(bool resetScroll, bool reenter = false)
	{
		if (_search == null)
		{
			return;
		}
		_query = _search.text.Trim();
		if (_query.Length > 0)
		{
			_selected = CategoryAll;
		}
		Category selected = FindCategory(_selected);
		if (selected == null && _categories.Count > 0)
		{
			_selected = CategoryAll;
			selected = FindCategory(_selected);
		}
		bool snapshot = selected != null && CategorySnapshot.IsStateCategory(selected.Key);
		if (!snapshot)
		{
			_snapshot.Invalidate();
		}
		else if (_snapshot.NeedsRetake(selected.Key, _query, reenter))
		{
			_snapshot.Take(selected.Key, _query, from c in _cells
				where selected.Match(c.Entry)
				select c.Entry.Id);
		}
		_pictureQueue.Clear();
		_visibleCount = 0;
		foreach (Cell cell in _cells)
		{
			bool member = selected == null || (snapshot ? _snapshot.Contains(cell.Entry.Id) : selected.Match(cell.Entry));
			bool visible = CardRules.MatchesSearch(_query, cell.Entry.SearchFields, cell.Entry.Id) && member;
			cell.Visible = visible;
			cell.Root.SetActive(visible);
			if (visible)
			{
				_visibleCount++;
				if (!cell.PictureDone)
				{
					_pictureQueue.Enqueue(cell);
				}
			}
		}
		foreach (Cell cell2 in _cells)
		{
			if (!cell2.PictureDone && !cell2.Visible)
			{
				_pictureQueue.Enqueue(cell2);
			}
		}
		_batchArmed = null;
		UpdateBatchLabels();
		UpdateSidebar();
		if (resetScroll)
		{
			Canvas.ForceUpdateCanvases();
			_gridScroll.verticalNormalizedPosition = 1f;
		}
	}

	private void SelectCategory(string key)
	{
		if (_query.Length > 0 && key != CategoryAll)
		{
			return;
		}
		_selected = key;
		HideTooltip();
		// Entering a category (again) takes a fresh list of its cards.
		Refresh(resetScroll: true, reenter: true);
	}

	// ----- actions -----

	/// <summary>Client that just joined: edits wait for the host's state instead of changing this computer's settings.</summary>
	private bool WaitingForHost()
	{
		if (!CardsNet.Connecting)
		{
			return false;
		}
		ShowNotice(CMText.Get("net.connecting"), failure: true);
		return true;
	}

	// ----- operations (each is an UndoEntry, applied the same way for a click, Ctrl+Z and Ctrl+Y) -----

	private void ToggleEnabled(Cell cell)
	{
		if (WaitingForHost())
		{
			return;
		}
		UndoEntry entry = _history.Create(UndoKind.Enable);
		entry.Ids.Add(cell.Entry.Id);
		entry.Value = !UnlockHelpers.GetEnabledState(cell.Entry.Unlock);
		Apply(entry, UndoStep.Do);
	}

	private void ToggleAutoAdd(Cell cell)
	{
		if (WaitingForHost())
		{
			return;
		}
		UndoEntry entry = _history.Create(UndoKind.AutoAdd);
		entry.Ids.Add(cell.Entry.Id);
		entry.Value = !UnlockHelpers.GetAutoAddState(cell.Entry.Unlock);
		Apply(entry, UndoStep.Do);
	}

	private void ToggleFavourite(Cell cell)
	{
		UndoEntry entry = _history.Create(UndoKind.Favourite);
		entry.Ids.Add(cell.Entry.Id);
		entry.Value = !CardCatalog.IsFavourite(cell.Entry.Id);
		Apply(entry, UndoStep.Do);
	}

	private void ChangeRun(Cell cell)
	{
		if (WaitingForHost())
		{
			return;
		}
		UndoEntry entry = _history.Create(UndoKind.Run);
		entry.Ids.Add(cell.Entry.Id);
		entry.Value = !_active.Contains(cell.Entry.Id);
		Apply(entry, UndoStep.Do);
	}

	private void Batch(bool value)
	{
		List<Unlock> visible = (from c in _cells
			where c.Visible
			select c.Entry.Unlock).ToList();
		if (visible.Count == 0)
		{
			return;
		}
		if (_batchArmed != value || Time.unscaledTime > _batchArmedUntil)
		{
			// First click arms the action; a second click within 3 seconds applies it.
			_batchArmed = value;
			_batchArmedUntil = Time.unscaledTime + 3f;
			UpdateBatchLabels();
			return;
		}
		_batchArmed = null;
		UpdateBatchLabels();
		if (WaitingForHost())
		{
			return;
		}
		// Only the cards that actually change are recorded (and sent), so undo restores exactly those.
		UndoEntry entry = _history.Create(UndoKind.Enable);
		entry.Value = value;
		entry.Batch = true;
		entry.Ids.AddRange(UndoEntry.Changing(visible.Select((Unlock u) => new KeyValuePair<int, bool>(u.ID, UnlockHelpers.GetEnabledState(u))), value));
		if (entry.IsEmpty)
		{
			ShowNotice(CMText.Get("batch.done", CMText.Get(value ? "batch.enable" : "batch.disable"), 0), failure: false);
			return;
		}
		Apply(entry, UndoStep.Do);
	}

	private void SetMode(int mode)
	{
		if (WaitingForHost())
		{
			return;
		}
		UndoEntry entry = _history.Create(UndoKind.Mode);
		entry.PreviousMode = CardsModule.CardMode;
		entry.Mode = mode;
		Apply(entry, UndoStep.Do);
	}

	// ----- undo / redo -----

	/// <summary>
	/// Ctrl+Z / Ctrl+Y / Ctrl+Shift+Z while the window is open, also while the search box is focused (it is
	/// a plain Unity text field without an undo of its own).
	/// </summary>
	private void HandleUndoKeys()
	{
		bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
		bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
		bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) || Input.GetKey(KeyCode.AltGr);
		UndoKey key = UndoEntry.ReadKey(ctrl, shift, alt, Input.GetKeyDown(KeyCode.Z), Input.GetKeyDown(KeyCode.Y));
		if (key == UndoKey.None || UndoKeysBlocked())
		{
			return;
		}
		if (key == UndoKey.Undo)
		{
			UndoLast();
		}
		else
		{
			RedoLast();
		}
	}

	/// <summary>
	/// An IME composition is open, or a text field other than the search box is being edited: the keys
	/// belong to it. The search box (a legacy UGUI InputField: Ctrl+A / C / V / X only, no undo) lets them through.
	/// </summary>
	private bool UndoKeysBlocked()
	{
		if (!string.IsNullOrEmpty(Input.compositionString))
		{
			return true;
		}
		GameObject selected = EventSystem.current?.currentSelectedGameObject;
		InputField field = (selected != null) ? selected.GetComponent<InputField>() : null;
		return field != null && field.isFocused && field != _search;
	}

	/// <summary>An operation of this window is still waiting for its result (host reply, queued "+ Run").</summary>
	private bool OperationRunning()
	{
		if (_inFlight.Count == 0)
		{
			return false;
		}
		float now = Time.unscaledTime;
		List<UndoEntry> stale = null;
		foreach (KeyValuePair<UndoEntry, float> pair in _inFlight)
		{
			if (now - pair.Value > InFlightLimit)
			{
				(stale ?? (stale = new List<UndoEntry>())).Add(pair.Key);
			}
		}
		if (stale != null)
		{
			foreach (UndoEntry entry in stale)
			{
				_inFlight.Remove(entry);
			}
		}
		return _inFlight.Count > 0;
	}

	/// <summary>Ctrl+Z / Ctrl+Y right after a click whose result has not come back: wait for it (with a notice).</summary>
	private bool WaitingForOperation()
	{
		if (!OperationRunning())
		{
			return false;
		}
		ShowNotice(CMText.Get("undo.busy"), failure: true);
		return true;
	}

	private void UndoLast()
	{
		if (WaitingForOperation())
		{
			return;
		}
		UndoEntry top = _history.PeekUndo;
		if (top == null)
		{
			ShowNotice(CMText.Get("undo.none"), failure: false);
			return;
		}
		if (top.Kind != UndoKind.Favourite && WaitingForHost())
		{
			return;
		}
		if (_history.TryTakeUndo(out UndoEntry entry))
		{
			Apply(entry, UndoStep.Undo);
		}
	}

	private void RedoLast()
	{
		if (WaitingForOperation())
		{
			return;
		}
		UndoEntry top = _history.PeekRedo;
		if (top == null)
		{
			ShowNotice(CMText.Get("redo.none"), failure: false);
			return;
		}
		if (top.Kind != UndoKind.Favourite && WaitingForHost())
		{
			return;
		}
		if (_history.TryTakeRedo(out UndoEntry entry))
		{
			Apply(entry, UndoStep.Redo);
		}
	}

	/// <summary>
	/// The settings now belong to someone else (joined / left a game whose host shares its settings): forget
	/// everything. The restaurant changed (scene change, left the kitchen): forget "+ Run" / "- Run" only;
	/// enabled cards, auto-add, mode and favourites still apply. Runs every frame, also while closed.
	/// </summary>
	private void TrackUndoScope()
	{
		bool shared = CardsNet.Role == CardsChannelCodec.RoleShared;
		SceneType scene = GameInfo.CurrentScene;
		bool inKitchen = CardsNet.InKitchen;
		if (_undoScopeKnown)
		{
			if (shared != _undoShared)
			{
				_history.Clear();
				_runSteps.Clear();
				_inFlight.Clear();
			}
			else if (scene != _undoScene || inKitchen != _undoInKitchen)
			{
				_history.RemoveRunEntries();
				_runSteps.Clear();
				_inFlight.Clear();
			}
		}
		_undoScopeKnown = true;
		_undoShared = shared;
		_undoScene = scene;
		_undoInKitchen = inKitchen;
	}

	/// <summary>Applies <paramref name="entry" /> (Do / Redo) or its inverse (Undo).</summary>
	private void Apply(UndoEntry entry, UndoStep step)
	{
		UndoEntry op = entry.For(step);
		_inFlight[entry] = Time.unscaledTime;
		switch (op.Kind)
		{
		case UndoKind.Enable:
		case UndoKind.AutoAdd:
			ApplyPool(entry, op, step);
			break;
		case UndoKind.Favourite:
			ApplyFavourite(entry, op, step);
			break;
		case UndoKind.Mode:
			ApplyMode(entry, op, step);
			break;
		case UndoKind.Run:
			ApplyRun(entry, op, step);
			break;
		}
	}

	/// <summary>
	/// The operation of <paramref name="entry" /> finished: moves it to the right stack. A failed undo / redo
	/// goes back on its stack only when the failure is <paramref name="transient" /> (no reply, not sent,
	/// another operation on the card still running); otherwise it is dropped and the notice says so, so
	/// one entry the game keeps refusing never blocks the entries under it.
	/// </summary>
	private void Finished(UndoEntry entry, UndoStep step, bool ok, bool transient = false)
	{
		_inFlight.Remove(entry);
		if (!ok)
		{
			if (step == UndoStep.Do)
			{
				return;
			}
			if (UndoEntry.KeepAfterFailure(step, transient, CannotEverApply(entry.For(step))))
			{
				_history.Restore(entry, step);
			}
			else
			{
				ShowNotice(_notice + CMText.Get("undo.dropped"), failure: true);
			}
			return;
		}
		switch (step)
		{
		case UndoStep.Do:
			_history.Push(entry);
			break;
		case UndoStep.Undo:
			_history.CompleteUndo(entry);
			break;
		case UndoStep.Redo:
			_history.CompleteRedo(entry);
			break;
		}
	}

	/// <summary>Status notice; Ctrl+Z / Ctrl+Y results say "Undone: …" / "Cannot undo: …".</summary>
	private void Notice(UndoStep step, string message, bool failure)
	{
		switch (step)
		{
		case UndoStep.Undo:
			message = CMText.Get(failure ? "undo.failed" : "undo.done", message);
			break;
		case UndoStep.Redo:
			message = CMText.Get(failure ? "redo.failed" : "redo.done", message);
			break;
		}
		ShowNotice(message, failure);
	}

	/// <summary>
	/// Failures that waiting does not fix: the cards are gone from the game data, or undoing "+ Run" of a
	/// card the game cannot take back (rewards, extra choices, effects that cannot be reversed).
	/// </summary>
	internal static bool CannotEverApply(UndoEntry op)
	{
		if (op.Kind == UndoKind.Mode)
		{
			return false;
		}
		Unlock first = null;
		foreach (int id in op.Ids)
		{
			if (UnlockHelpers.TryGetUnlock(id, out var unlock))
			{
				first = unlock;
				break;
			}
		}
		if (first == null)
		{
			return true;
		}
		return op.Kind == UndoKind.Run && !op.Value && !CardsManagerController.CanUndoUnlock(first, out var _);
	}

	private string CardLabel(int id)
	{
		if (_cellById.TryGetValue(id, out var cell))
		{
			return cell.Entry.Name;
		}
		return UnlockHelpers.TryGetUnlock(id, out var unlock) ? unlock.Name : id.ToString(System.Globalization.CultureInfo.InvariantCulture);
	}

	private string PoolNotice(UndoEntry op, UndoStep step, int changed)
	{
		bool autoAdd = op.Kind == UndoKind.AutoAdd;
		string what = CMText.Get(autoAdd ? "autoadd" : "availability");
		string state = CMText.Get(op.Value ? "on" : "off");
		if (op.Batch || op.Ids.Count != 1)
		{
			return (step == UndoStep.Do) ? CMText.Get("batch.done", CMText.Get(op.Value ? "batch.enable" : "batch.disable"), changed) : CMText.Get("undo.cards", what, op.Ids.Count, state);
		}
		string text = what + ": " + CardLabel(op.Ids[0]) + " · " + state;
		if (autoAdd && op.Value && UnlockHelpers.TryGetUnlock(op.Ids[0], out var unlock))
		{
			text = text + " · " + UnlockHelpers.GetAutoAddStatus(unlock);
		}
		return text;
	}

	/// <summary>Enabled / auto-add: on the host's settings (through the request channel on a client).</summary>
	private void ApplyPool(UndoEntry entry, UndoEntry op, UndoStep step)
	{
		bool autoAdd = op.Kind == UndoKind.AutoAdd;
		if (UseChannel)
		{
			CardsRequest request = new CardsRequest
			{
				Op = autoAdd ? CardsRequest.OpAutoAdd : CardsRequest.OpEnable,
				Value = op.Value
			};
			request.Ids.AddRange(op.Ids);
			SendToHost(request, step, (CardsResult r) => PoolNotice(op, step, r.Changed), delegate(bool ok, bool transient)
			{
				Finished(entry, step, ok, transient);
			});
			return;
		}
		List<Unlock> cards = new List<Unlock>();
		foreach (int id in op.Ids)
		{
			if (UnlockHelpers.TryGetUnlock(id, out var unlock))
			{
				cards.Add(unlock);
			}
		}
		bool ok2 = false;
		if (cards.Count == 0)
		{
			Notice(step, CMText.Get("net.nocards"), failure: true);
		}
		else if (SetPreference(cards, autoAdd, op.Value, step, out var changed))
		{
			ok2 = true;
			Notice(step, PoolNotice(op, step, changed), failure: false);
		}
		Finished(entry, step, ok2);
		AfterStateChange();
	}

	/// <summary>Favourites are personal: always this computer's settings.</summary>
	private void ApplyFavourite(UndoEntry entry, UndoEntry op, UndoStep step)
	{
		int id = op.Ids[0];
		bool ok = false;
		try
		{
			CardCatalog.SetFavourite(id, op.Value);
			ok = true;
			Notice(step, CMText.Get(op.Value ? "notice.fav.on" : "notice.fav.off", CardLabel(id)), failure: false);
		}
		catch (Exception ex)
		{
			CardsModule.LogError(ex);
			Notice(step, CMText.Get("save.failed"), failure: true);
		}
		Finished(entry, step, ok);
		AfterStateChange();
	}

	private void ApplyMode(UndoEntry entry, UndoEntry op, UndoStep step)
	{
		int mode = op.Mode;
		string notice = CMText.Get("notice.mode", CMText.Get(ModeKey(mode)));
		if (UseChannel)
		{
			SendToHost(new CardsRequest
			{
				Op = CardsRequest.OpPref,
				Key = SharedPrefs.Mode,
				Text = mode.ToString(System.Globalization.CultureInfo.InvariantCulture)
			}, step, (CardsResult _) => notice, delegate(bool ok, bool transient)
			{
				Finished(entry, step, ok, transient);
			});
			RefreshMode();
			return;
		}
		if (CardsModule.PrefManager == null)
		{
			Notice(step, CMText.Get("net.failed"), failure: true);
			Finished(entry, step, ok: false, transient: true);
			return;
		}
		CardsModule.PrefManager.Set("Mode", mode);
		CardsModule.NotifyPreferencesChanged();
		RefreshMode();
		Notice(step, notice, failure: false);
		Finished(entry, step, ok: true);
	}

	/// <summary>
	/// "+ Run" / "- Run" (also the undo of one: undoing "+ Run" removes the card through the normal
	/// "- Run" path, undoing "- Run" adds it again). The operation is queued, so the entry only moves
	/// when it has finished (<see cref="OnOperationCompleted" />). A card that cannot be removed (rewards,
	/// extra choices, effects that cannot be reversed…) cannot be undone: the reason is shown and the
	/// entry is dropped. Appliances delivered by "+ Run" stay, as with "- Run". An undo / redo whose
	/// target is already there (another player took the card out meanwhile) simply counts as done.
	/// </summary>
	private void ApplyRun(UndoEntry entry, UndoEntry op, UndoStep step)
	{
		int id = op.Ids[0];
		bool add = op.Value;
		if (step != UndoStep.Do && UndoEntry.AlreadyApplied(op, InRunNow(id)))
		{
			Notice(step, CMText.Get(add ? "undo.run.already.in" : "undo.run.already.out", CardLabel(id)), failure: false);
			Finished(entry, step, ok: true);
			return;
		}
		if (_runSteps.ContainsKey(id) || OperationLog.PendingIds.Contains(id))
		{
			// The restaurant / host would refuse it anyway; do not lose track of the operation still waiting.
			Notice(step, CMText.Get("run.pending", CardLabel(id)), failure: true);
			Finished(entry, step, ok: false, transient: true);
			return;
		}
		if (UseChannel)
		{
			ChangeRunOnHost(id, add, entry, step);
			return;
		}
		string message;
		bool ok;
		try
		{
			ok = (add ? CardsManagerController.AddProgressionUnlock(id, out message) : CardsManagerController.RemoveProgressionUnlock(id, out message));
		}
		catch (Exception ex)
		{
			CardsModule.LogError(ex);
			ok = false;
			message = ex.Message;
		}
		if (ok)
		{
			OperationLog.PendingIds.Add(id);
			_runSteps[id] = new RunStep(entry, step, add);
		}
		OperationLog.SetResult(message, !ok);
		Notice(step, OperationLog.Summary, !ok);
		if (!ok)
		{
			Finished(entry, step, ok: false);
		}
		_nextActiveRead = 0f;
		RefreshState();
	}

	/// <summary>Is the card in the current run right now? Null when that cannot be told (no restaurant, read failed).</summary>
	private static bool? InRunNow(int id)
	{
		try
		{
			if (!CardsNet.InKitchen)
			{
				return null;
			}
			return CardCatalog.ReadActiveIds().Contains(id);
		}
		catch (Exception ex)
		{
			CardsModule.LogWarning("Could not read the current cards: " + ex.Message);
			return null;
		}
	}

	/// <summary>A "+ Run" / "- Run" (or its undo / redo) waiting for the restaurant to apply it.</summary>
	private readonly struct RunStep
	{
		internal readonly UndoEntry Entry;

		internal readonly UndoStep Step;

		internal readonly bool Add;

		internal RunStep(UndoEntry entry, UndoStep step, bool add)
		{
			Entry = entry;
			Step = step;
			Add = add;
		}
	}

	/// <summary>Edits go through the host request channel (a client of a host with this mod; self-test on the host).</summary>
	private bool UseChannel => CardsNet.ClientMode || (TestViaChannel && CardsNet.Available);

	/// <summary>Self-test: the host sends its own edits through the request channel (loop-back), like a client.</summary>
	internal bool TestViaChannel;

	/// <summary>
	/// Client: sends an edit to the host. The window shows the change at once (mirror) and a notice
	/// when the host confirms; a refusal reverts it and shows why, in this player's language.
	/// </summary>
	/// <paramref name="completed" /> gets (ok, transient): transient = no reply in time or not sent at all.
	private void SendToHost(CardsRequest request, UndoStep step, Func<CardsResult, string> successNotice, Action<bool, bool> completed)
	{
		bool sent = CardsNet.Send(request, delegate(CardsResult result)
		{
			if (this == null)
			{
				return;
			}
			if (result.Ok)
			{
				string notice = successNotice?.Invoke(result);
				if (!string.IsNullOrEmpty(notice))
				{
					Notice(step, notice, failure: false);
				}
			}
			else
			{
				Notice(step, CardsNet.Describe(result), failure: true);
			}
			completed?.Invoke(result.Ok, IsTimeout(result));
			AfterStateChange();
		});
		if (!sent)
		{
			Notice(step, CMText.Get("net.unavailable"), failure: true);
			completed?.Invoke(false, true);
		}
		AfterStateChange();
	}

	private static bool IsTimeout(CardsResult result)
	{
		return result != null && !result.Ok && result.ErrorKey == "net.timeout";
	}

	/// <summary>Client: "+ Run" / "- Run" are validated and applied by the host; the result comes back later.</summary>
	private void ChangeRunOnHost(int id, bool add, UndoEntry entry, UndoStep step)
	{
		OperationLog.PendingIds.Add(id);
		_runSteps[id] = new RunStep(entry, step, add);
		bool sent = CardsNet.Send(new CardsRequest
		{
			Op = add ? CardsRequest.OpRunAdd : CardsRequest.OpRunRemove,
			Ids = { id }
		}, delegate(CardsResult result)
		{
			string message = CardsNet.Describe(result);
			if (!result.Ok)
			{
				OperationLog.PendingIds.Remove(id);
				_runSteps.Remove(id);
			}
			OperationLog.SetResult(message, !result.Ok);
			if (this != null)
			{
				Notice(step, OperationLog.Summary, !result.Ok);
				if (!result.Ok)
				{
					Finished(entry, step, ok: false, IsTimeout(result));
				}
				_nextActiveRead = 0f;
				RefreshState();
			}
		});
		if (!sent)
		{
			OperationLog.PendingIds.Remove(id);
			_runSteps.Remove(id);
			Notice(step, CMText.Get("net.unavailable"), failure: true);
			Finished(entry, step, ok: false, transient: true);
		}
		RefreshState();
	}

	private void OnOperationCompleted(int id, bool success, string message)
	{
		OperationLog.PendingIds.Remove(id);
		bool tracked = _runSteps.TryGetValue(id, out var run);
		if (tracked)
		{
			_runSteps.Remove(id);
		}
		UndoStep step = tracked ? run.Step : UndoStep.Do;
		if (success && tracked && run.Add && UndoEntry.MentionsDelivery(message))
		{
			// "+ Run" (or its redo) posted parcels at the door: they stay if it is undone.
			run.Entry.Delivered = true;
		}
		if (IsOpen || tracked)
		{
			string text = ResultTextPager.FirstLine(message);
			if (success && tracked && run.Step == UndoStep.Undo && !run.Add && run.Entry.Delivered)
			{
				// Undoing "+ Run" takes the card out like "- Run": the appliances it delivered stay.
				text += CMText.Get("undo.run.parcels");
			}
			Notice(step, text, !success);
		}
		if (tracked)
		{
			Finished(run.Entry, run.Step, success);
		}
		_nextActiveRead = 0f;
	}

	private void UpdateBatchLabels()
	{
		if (_enableAllText == null)
		{
			return;
		}
		int count = 0;
		foreach (Cell cell in _cells)
		{
			if (cell.Visible)
			{
				count++;
			}
		}
		_enableAllText.text = ((_batchArmed == true) ? CMText.Get("batch.confirm", count) : CMText.Get("batch.enable"));
		_disableAllText.text = ((_batchArmed == false) ? CMText.Get("batch.confirm", count) : CMText.Get("batch.disable"));
	}

	private bool SetPreference(IEnumerable<Unlock> cards, bool autoAdd, bool value, UndoStep step, out int changed)
	{
		changed = 0;
		try
		{
			changed = CardPreferenceBatch.Set(cards, autoAdd, value);
			if (autoAdd)
			{
				CardsModule.BumpSettingsRevision();
			}
			return true;
		}
		catch (Exception ex)
		{
			CardsModule.LogError(ex);
			Notice(step, CMText.Get((ex is AggregateException) ? "save.failed.restore" : "save.failed"), failure: true);
			return false;
		}
	}

	private void AfterStateChange()
	{
		CardsModule.BumpSettingsRevision();
		// The state categories keep the list taken when they were entered: a card toggled there stays in
		// place (with its new badge) until the category is entered again or the search changes.
		RefreshState();
		UpdateBatchLabels();
	}

	private static string ModeKey(int mode)
	{
		return mode switch
		{
			2 => "mode.whitelist",
			1 => "mode.blacklist",
			_ => "mode.vanilla",
		};
	}

	private void RefreshMode()
	{
		if (_info == null)
		{
			return;
		}
		int mode = CardsModule.CardMode;
		// CardsChannelCodec.Role*: host / single player, client editing the host's settings, client whose host
		// lacks this mod, client still waiting for the host's state.
		int role = CardsNet.Role;
		string warning = TurboModeResolver.Warning;
		if (mode == _shownMode && role == _shownRole && (object)warning == _shownWarning)
		{
			return;
		}
		_shownMode = mode;
		_shownRole = role;
		_shownWarning = warning;
		for (int i = 0; i < 3; i++)
		{
			_modeBackgrounds[i].color = ((i == mode) ? Lime : ButtonGrey);
		}
		string text = CMText.Get("mode") + ": " + CMText.Get(ModeKey(mode)) + " — " + CMText.Get(ModeKey(mode) + ".help");
		if (role != CardsChannelCodec.RoleLocal)
		{
			text = text + "  " + CMText.Get(role switch
			{
				CardsChannelCodec.RoleShared => "status.shared",
				CardsChannelCodec.RoleConnecting => "status.connecting",
				_ => "status.client",
			});
		}
		if (!string.IsNullOrEmpty(warning))
		{
			text = text + "  " + warning;
		}
		_info.text = text;
	}

	// ----- status, tooltip -----

	private void ShowNotice(string message, bool failure)
	{
		_notice = message ?? "";
		_noticeFailure = failure;
		_noticeUntil = Time.unscaledTime + 4f;
		_statusVisible = -1;
	}

	private void UpdateStatus()
	{
		if (_status == null)
		{
			return;
		}
		bool noticeShown = Time.unscaledTime < _noticeUntil && _notice.Length > 0;
		if (_cells.Count == _statusTotal && _visibleCount == _statusVisible && (object)_query == _statusQuery && (object)_notice == _statusNotice && noticeShown == _statusNoticeShown)
		{
			// Nothing changed: do not build (and allocate) the same text again every frame.
			return;
		}
		_statusTotal = _cells.Count;
		_statusVisible = _visibleCount;
		_statusQuery = _query;
		_statusNotice = _notice;
		_statusNoticeShown = noticeShown;
		if (_cells.Count == 0)
		{
			_status.text = CMText.Get("status.loading");
			return;
		}
		string text = ((_query.Length > 0) ? CMText.Get("status.search", _visibleCount, CMText.Escape(_query)) : CMText.Get("status.count", _visibleCount, _cells.Count));
		if (noticeShown)
		{
			text = (_noticeFailure ? "<color=#ff8080>" : "<color=#a0ffb0>") + CMText.Escape(_notice) + "</color>     " + text;
		}
		else
		{
			text = text + "   ·   " + CMText.Get("status.hint");
		}
		_status.text = text;
	}

	private void ShowTooltip(Cell cell)
	{
		ShowTooltip(cell, HoverCard);
	}

	/// <summary>Shows the card details, or (for the Auto / Run buttons) what that button does for this card.</summary>
	private void ShowTooltip(Cell cell, int part)
	{
		if (_tooltip == null || cell == null || cell.Root == null || !cell.Root.activeInHierarchy)
		{
			return;
		}
		string text = ((part == HoverCard) ? BuildTooltip(cell.Entry) : BuildPartTooltip(cell, part));
		PlaceTooltip(text, cell.Root.GetComponent<RectTransform>());
		_hovered = cell;
		_hoverPart = part;
		_hoverMode = -1;
	}

	private void ShowModeTooltip(int mode)
	{
		if (_tooltip == null || mode < 0 || mode >= _modeButtons.Length || _modeButtons[mode] == null)
		{
			return;
		}
		string text = "<size=16><b>" + CMText.Get(ModeKey(mode)) + "</b></size>\n" + CMText.Get(ModeKey(mode) + ".help") + "\n\n<color=#b0c4ff>" + CMText.Get("tip.mode") + "</color>";
		PlaceTooltip(text, _modeButtons[mode].GetComponent<RectTransform>());
		_hovered = null;
		_hoverPart = HoverCard;
		_hoverMode = mode;
	}

	private void AddPartTooltip(GameObject button, Cell cell, int part)
	{
		CellPointer pointer = button.AddComponent<CellPointer>();
		pointer.Enter = delegate
		{
			ShowTooltip(cell, part);
		};
		pointer.Exit = delegate
		{
			// Back on the card itself (when the pointer leaves the card too, its own exit hides the tooltip).
			if (_hovered == cell)
			{
				ShowTooltip(cell, HoverCard);
			}
		};
	}

	private string BuildPartTooltip(Cell cell, int part)
	{
		Unlock unlock = cell.Entry.Unlock;
		StringBuilder builder = new StringBuilder();
		builder.Append("<size=16><b>").Append(CMText.Escape(cell.Entry.Name)).Append("</b></size>\n");
		if (part == HoverAuto)
		{
			bool on = UnlockHelpers.GetAutoAddState(unlock);
			builder.Append(CMText.Get("tip.autoadd.button")).Append('\n');
			builder.Append(CMText.Get("autoadd")).Append(": ").Append(on ? "<color=#80ff90>" : "<color=#c0c0c0>")
				.Append(CMText.Get(on ? "on" : "off"))
				.Append("</color>");
			if (on)
			{
				builder.Append(" · ").Append(CMText.Escape(UnlockHelpers.GetAutoAddStatus(unlock)));
			}
			builder.Append("\n<size=12><color=#9090a0>").Append(CMText.Get("tip.autoadd.colours")).Append("</color></size>");
		}
		else
		{
			builder.Append(CMText.Get(_active.Contains(cell.Entry.Id) ? "tip.run.remove" : "tip.run.add"));
			if (!CardsNet.CanChangeRun)
			{
				builder.Append("\n<color=#ff8080>").Append(CMText.Get(CardsNet.Connecting ? "net.connecting" : "host.only")).Append("</color>");
			}
		}
		return builder.ToString();
	}

	/// <summary>Sizes the tooltip to its text and puts it next to <paramref name="anchor" />, inside the window.</summary>
	private void PlaceTooltip(string text, RectTransform anchor)
	{
		_tooltipText.text = text;
		float height = Mathf.Max(40f, _tooltipText.preferredHeight + 18f);
		_tooltipText.rectTransform.sizeDelta = new Vector2(TooltipWidth - 22f, height - 16f);
		_tooltipRect.sizeDelta = new Vector2(TooltipWidth, height);
		_tooltipEdge.sizeDelta = new Vector2(3f, height);
		Vector3[] corners = new Vector3[4];
		anchor.GetWorldCorners(corners);
		Vector2 min = _window.InverseTransformPoint(corners[0]);
		Vector2 max = _window.InverseTransformPoint(corners[2]);
		float left = min.x + Width / 2f;
		float right = max.x + Width / 2f;
		float top = Height / 2f - max.y;
		float bottom = Height / 2f - min.y;
		float x;
		float y;
		if (top < ContentY)
		{
			// Header controls: below the control.
			x = Mathf.Clamp(left, 8f, Width - 8f - TooltipWidth);
			y = Mathf.Min(bottom + 6f, Height - 8f - height);
		}
		else
		{
			x = right + 8f;
			if (x + TooltipWidth > Width - 8f)
			{
				x = left - 8f - TooltipWidth;
			}
			y = Mathf.Clamp(top, ContentY, Mathf.Max(ContentY, Height - 8f - height));
		}
		_tooltipRect.anchoredPosition = new Vector2(x, 0f - y);
		_tooltip.transform.SetAsLastSibling();
		_tooltip.SetActive(value: true);
	}

	private void HideTooltip()
	{
		_hovered = null;
		_hoverPart = HoverCard;
		_hoverMode = -1;
		if (_tooltip != null)
		{
			_tooltip.SetActive(value: false);
		}
	}

	internal static string BuildTooltip(CardEntry entry)
	{
		Unlock unlock = entry.Unlock;
		StringBuilder builder = new StringBuilder();
		builder.Append("<size=18><b>").Append(CMText.Escape(entry.Name)).Append("</b></size>\n");
		builder.Append("<color=#b0c4ff>").Append(CMText.Get("tip.category")).Append(": ")
			.Append(CardCatalog.KindLabel(entry.Kind))
			.Append(" · ")
			.Append(CMText.Get("tip.source"))
			.Append(": ")
			.Append(CMText.Escape(entry.ModName ?? CMText.Get("tip.vanilla")))
			.Append(" · ID ")
			.Append(entry.Id)
			.Append("</color>\n");
		bool enabled = UnlockHelpers.GetEnabledState(unlock);
		builder.Append(CMText.Get("tip.state")).Append(": ").Append(enabled ? "<color=#80ff90>" : "<color=#ff8080>")
			.Append(CMText.Get(enabled ? "enabled" : "disabled"))
			.Append("</color>");
		if (CardCatalog.IsFavourite(entry.Id))
		{
			builder.Append(" · <color=#ffd040>★ ").Append(CMText.Get("tip.favourite")).Append("</color>");
		}
		if (_instance != null && _instance._active.Contains(entry.Id))
		{
			builder.Append(" · <color=#70b8ff>").Append(CMText.Get("current")).Append("</color>");
		}
		builder.Append('\n');
		if (!string.IsNullOrEmpty(entry.Description))
		{
			builder.Append('\n').Append(CMText.Escape(entry.Description)).Append('\n');
		}
		string flavour = "";
		try
		{
			flavour = CardRules.StripRichText(unlock.FlavourText);
		}
		catch (Exception)
		{
		}
		if (!string.IsNullOrEmpty(flavour))
		{
			builder.Append("<i><color=#c8c8d8>").Append(CMText.Escape(flavour)).Append("</color></i>\n");
		}
		AppendCards(builder, CMText.Get("requires"), unlock.Requires);
		AppendCards(builder, CMText.Get("blockedby"), unlock.BlockedBy);
		string autoAdd = UnlockHelpers.GetAutoAddStatus(unlock);
		builder.Append('\n').Append(CMText.Get("autoadd")).Append(": ").Append(CMText.Escape(autoAdd));
		if (!unlock.IsUnlockable)
		{
			builder.Append("\n<color=#ffc070>").Append(CMText.Get("tip.notunlockable")).Append("</color>");
		}
		builder.Append("\n<size=12><color=#9090a0>").Append(CMText.Get("tip.click")).Append("</color></size>");
		return builder.ToString();
	}

	private static void AppendCards(StringBuilder builder, string label, IEnumerable<Unlock> cards)
	{
		if (cards == null)
		{
			return;
		}
		List<string> names = (from c in cards
			where c != null
			select CardRules.StripRichText(UnlockHelpers.GetDisplayName(c))).ToList();
		if (names.Count != 0)
		{
			builder.Append('\n').Append(label).Append(": ")
				.Append(CMText.Escape(string.Join(", ", names)));
		}
	}

	/// <summary>Renders card pictures a few at a time (about 8 ms per frame) so opening the window never stalls.</summary>
	private void RenderPictures()
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		int budget = _pictureQueue.Count;
		while (_pictureQueue.Count > 0 && budget-- > 0 && stopwatch.ElapsedMilliseconds < 8)
		{
			Cell cell = _pictureQueue.Dequeue();
			if (cell.PictureDone || cell.Root == null)
			{
				continue;
			}
			Texture2D texture;
			bool isCardFace;
			CardPictures.Result result = CardPictures.TryGet(cell.Entry.Unlock, out texture, out isCardFace);
			if (result == CardPictures.Result.Pending)
			{
				// The card element is still being prepared: keep the order and try again next frame.
				_pictureQueue.Enqueue(cell);
				for (int i = _pictureQueue.Count - 1; i > 0; i--)
				{
					_pictureQueue.Enqueue(_pictureQueue.Dequeue());
				}
				break;
			}
			cell.PictureDone = true;
			if (result == CardPictures.Result.Ready && texture != null)
			{
				SetPicture(cell, texture, isCardFace);
			}
		}
		RenderGreyPictures(stopwatch);
	}

	private void SetPicture(Cell cell, Texture2D texture, bool isCardFace)
	{
		cell.Picture.texture = texture;
		cell.ColourTexture = texture;
		cell.IsCardFace = isCardFace;
		float maxWidth = PictureWidth;
		float maxHeight = PictureHeight;
		float aspect = (float)texture.width / Mathf.Max(1f, texture.height);
		float width = maxWidth;
		float height = width / aspect;
		if (height > maxHeight)
		{
			height = maxHeight;
			width = height * aspect;
		}
		cell.PictureRect.anchoredPosition = new Vector2(PictureX + (maxWidth - width) / 2f, 0f - (PictureY + (maxHeight - height) / 2f));
		cell.PictureRect.sizeDelta = new Vector2(width, height);
		cell.SwatchText.text = "";
		UpdateCell(cell, CardsNet.InKitchen, CardsNet.CanChangeRun);
	}

	/// <summary>Greyscale copies for disabled cells, visible ones first, within the frame's picture budget.</summary>
	private void RenderGreyPictures(Stopwatch stopwatch)
	{
		while (_greyQueue.Count > 0 && stopwatch.ElapsedMilliseconds < 8)
		{
			int index = _greyQueue.FindIndex((Cell c) => c.Visible);
			if (index < 0)
			{
				index = 0;
			}
			Cell cell = _greyQueue[index];
			_greyQueue.RemoveAt(index);
			cell.GreyQueued = false;
			if (cell.Root == null || cell.ColourTexture == null || cell.GreyTexture != null)
			{
				continue;
			}
			try
			{
				cell.GreyTexture = CardPictures.Grey(cell.Entry.Unlock, cell.ColourTexture, cell.IsCardFace, KindHue(cell.KindColour));
			}
			catch (Exception ex)
			{
				CardsModule.LogWarning("Could not make the greyscale picture for " + cell.Entry.Id + ": " + ex.Message);
			}
			if (cell.GreyTexture == null)
			{
				// Keep the faded colour picture; do not try again for this cell.
				cell.GreyQueued = true;
				continue;
			}
			UpdateCell(cell, CardsNet.InKitchen, CardsNet.CanChangeRun);
		}
	}

	/// <summary>Hue (degrees) of a clearly coloured kind colour, or -1 for greys.</summary>
	private static float KindHue(Color colour)
	{
		Color.RGBToHSV(colour, out var h, out var s, out var v);
		return (s >= 0.2f && v >= 0.15f) ? (h * 360f) : (-1f);
	}

	private static Color GreyOf(Color colour)
	{
		float l = (0.299f * colour.r + 0.587f * colour.g + 0.114f * colour.b) * 0.8f;
		return new Color(l, l, l, colour.a);
	}

	// ----- self-test access -----

	internal int CellCount => _cells.Count;

	internal int VisibleCount => _visibleCount;

	internal string SelectedCategory => _selected;

	internal int RenderedPictureCount => _cells.Count((Cell c) => c.PictureDone && c.Picture.texture != null);

	internal int CardFacePictureCount => _cells.Count((Cell c) => c.PictureDone && c.Picture.texture != null && c.IsCardFace);

	internal int PicturesQueued => _pictureQueue.Count;

	internal int GreyPicturesQueued => _greyQueue.Count((Cell c) => c.GreyTexture == null && c.ColourTexture != null);

	/// <summary>Self-test: how a cell is drawn — grey picture, frame and name outline colours.</summary>
	internal bool TestCellLook(int id, out bool pictureGrey, out bool cardFace, out Texture2D shown, out Color frame, out bool frameShown, out Color nameOutline, out bool outlineOn)
	{
		pictureGrey = false;
		cardFace = false;
		shown = null;
		frame = default(Color);
		frameShown = false;
		nameOutline = default(Color);
		outlineOn = false;
		if (!_cellById.TryGetValue(id, out var cell))
		{
			return false;
		}
		pictureGrey = cell.ShowsGrey;
		cardFace = cell.IsCardFace;
		shown = cell.Picture.texture as Texture2D;
		frame = cell.Frame.color;
		frameShown = cell.Frame.gameObject.activeSelf;
		nameOutline = cell.NameOutline.effectColor;
		outlineOn = cell.NameOutline.enabled;
		return true;
	}

	/// <summary>Self-test: the cards the selected state category lists since it was entered.</summary>
	internal bool SnapshotActive => _snapshot.Valid;

	internal bool TooltipVisible => _tooltip != null && _tooltip.activeSelf;

	internal string TooltipText => (_tooltipText != null) ? _tooltipText.text : "";

	internal string StatusText => (_status != null) ? _status.text : "";

	internal List<string> CategoryKeys()
	{
		return (from c in _categories
			where !c.Heading
			select c.Key).ToList();
	}

	internal bool IsCategoryShown(string key)
	{
		Category category = _categories.FirstOrDefault((Category c) => c.Key == key);
		if (category == null)
		{
			return false;
		}
		return category.Heading ? category.Text.gameObject.activeSelf : category.Button.gameObject.activeSelf;
	}

	internal int CategoryCount(string key)
	{
		return FindCategory(key)?.Count ?? (-1);
	}

	internal string CategoryLabel(string key)
	{
		return _categories.FirstOrDefault((Category c) => c.Key == key)?.Label;
	}

	internal void TestSelectCategory(string key)
	{
		SelectCategory(key);
	}

	internal void TestSetSearch(string text)
	{
		_search.text = text ?? "";
		Refresh(resetScroll: true);
	}

	internal List<int> VisibleIds()
	{
		return (from c in _cells
			where c.Visible
			select c.Entry.Id).ToList();
	}

	internal bool TestClick(int id)
	{
		if (!_cellById.TryGetValue(id, out var cell))
		{
			return false;
		}
		ToggleEnabled(cell);
		return true;
	}

	internal bool TestToggleFavourite(int id)
	{
		if (!_cellById.TryGetValue(id, out var cell))
		{
			return false;
		}
		ToggleFavourite(cell);
		return true;
	}

	internal bool TestHover(int id)
	{
		if (!_cellById.TryGetValue(id, out var cell))
		{
			return false;
		}
		Canvas.ForceUpdateCanvases();
		ShowTooltip(cell);
		return TooltipVisible;
	}

	internal bool TestHoverPart(int id, bool autoButton)
	{
		if (!_cellById.TryGetValue(id, out var cell))
		{
			return false;
		}
		Canvas.ForceUpdateCanvases();
		ShowTooltip(cell, autoButton ? HoverAuto : HoverRun);
		return TooltipVisible;
	}

	internal bool TestHoverMode(int mode)
	{
		Canvas.ForceUpdateCanvases();
		ShowModeTooltip(mode);
		return TooltipVisible;
	}

	internal bool TestToggleAutoAdd(int id)
	{
		if (!_cellById.TryGetValue(id, out var cell))
		{
			return false;
		}
		ToggleAutoAdd(cell);
		return true;
	}

	internal string AutoLabel(int id)
	{
		return _cellById.TryGetValue(id, out var cell) ? cell.AutoText.text : null;
	}

	/// <summary>Index of the highlighted mode button, or -1.</summary>
	internal int HighlightedMode()
	{
		for (int i = 0; i < 3; i++)
		{
			if (_modeBackgrounds[i] != null && _modeBackgrounds[i].color == Lime)
			{
				return i;
			}
		}
		return -1;
	}

	internal string InfoText => (_info != null) ? _info.text : "";

	internal float WindowScale => (_window != null) ? _window.localScale.x : 0f;

	internal Vector2 CanvasSize => (_root != null) ? ((RectTransform)_root.transform).rect.size : Vector2.zero;

	internal static Vector2 WindowSize => new Vector2(Width, Height);

	internal void TestHideTooltip()
	{
		HideTooltip();
	}

	internal void TestSetMode(int mode)
	{
		SetMode(mode);
	}

	internal int UndoCount => _history.UndoCount;

	internal int RedoCount => _history.RedoCount;

	internal string NoticeText => _notice;

	internal void TestUndo()
	{
		UndoLast();
	}

	internal void TestRedo()
	{
		RedoLast();
	}

	internal void TestClearUndo()
	{
		_history.Clear();
		_runSteps.Clear();
		_inFlight.Clear();
	}

	internal bool TestOperationRunning => OperationRunning();

	/// <summary>"Enable all" / "Disable all" for the cards shown, both clicks at once.</summary>
	internal void TestBatch(bool value)
	{
		_batchArmed = value;
		_batchArmedUntil = Time.unscaledTime + 3f;
		Batch(value);
	}

	internal bool TestChangeRun(int id)
	{
		if (!_cellById.TryGetValue(id, out var cell))
		{
			return false;
		}
		ChangeRun(cell);
		return true;
	}

	/// <summary>Focuses the search box with <paramref name="text" /> (null: takes the focus away).</summary>
	internal void TestFocusSearch(string text)
	{
		if (text == null)
		{
			_search.DeactivateInputField();
			EventSystem.current?.SetSelectedGameObject(null);
			return;
		}
		_search.text = text;
		Refresh(resetScroll: true);
		EventSystem.current?.SetSelectedGameObject(_search.gameObject);
		_search.ActivateInputField();
	}

	internal bool TestUndoKeysBlocked => UndoKeysBlocked();

	internal string CellBadges(int id)
	{
		if (!_cellById.TryGetValue(id, out var cell))
		{
			return null;
		}
		return cell.StateText.text + "|" + cell.Star.text + "|" + (cell.RunRibbon.activeSelf ? "run" : "-");
	}

	/// <summary>
	/// Renders the window offscreen (the screen may be unavailable over remote desktop): the canvas is
	/// switched to a dedicated camera that draws into a RenderTexture, then restored.
	/// </summary>
	internal IEnumerator CaptureTo(string path, Action<bool, string> done, int width = 1280, int height = 720)
	{
		if (_root == null)
		{
			done?.Invoke(arg1: false, "window not built");
			yield break;
		}
		_capturing = true;
		// Switching the canvas below re-lays out the grid, which fires the scroll event that hides the
		// tooltip; remember the hovered cell so the capture still shows it.
		Cell hovered = (_tooltip != null && _tooltip.activeSelf) ? _hovered : null;
		Canvas canvas = _root.GetComponent<Canvas>();
		GameObject cameraObject = new GameObject("Cards Manager capture camera");
		cameraObject.transform.position = new Vector3(0f, 9000f, 0f);
		Camera camera = cameraObject.AddComponent<Camera>();
		camera.enabled = false;
		camera.orthographic = true;
		camera.clearFlags = CameraClearFlags.SolidColor;
		camera.backgroundColor = new Color(0.16f, 0.16f, 0.2f, 1f);
		camera.nearClipPlane = 0.05f;
		camera.farClipPlane = 20f;
		int layer = 5;
		camera.cullingMask = 1 << layer;
		Dictionary<Transform, int> layers = new Dictionary<Transform, int>();
		foreach (Transform t in _root.GetComponentsInChildren<Transform>(includeInactive: true))
		{
			layers[t] = t.gameObject.layer;
			t.gameObject.layer = layer;
		}
		// Lay the canvas out at exactly the capture size, whatever the real screen size is.
		CanvasScaler scaler = _root.GetComponent<CanvasScaler>();
		CanvasScaler.ScaleMode scaleMode = scaler.uiScaleMode;
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
		scaler.scaleFactor = (float)width / 1280f;
		RenderTexture texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
		camera.targetTexture = texture;
		camera.aspect = (float)width / (float)height;
		canvas.renderMode = RenderMode.ScreenSpaceCamera;
		canvas.worldCamera = camera;
		canvas.planeDistance = 1f;
		bool ok = false;
		string message = "";
		yield return null;
		yield return null;
		try
		{
			FitWindow();
			Canvas.ForceUpdateCanvases();
			if (hovered != null)
			{
				ShowTooltip(hovered);
				Canvas.ForceUpdateCanvases();
			}
			camera.Render();
			RenderTexture previous = RenderTexture.active;
			RenderTexture.active = texture;
			Texture2D image = new Texture2D(width, height, TextureFormat.RGB24, mipChain: false);
			image.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
			image.Apply();
			RenderTexture.active = previous;
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllBytes(path, image.EncodeToPNG());
			UnityEngine.Object.Destroy(image);
			ok = true;
			message = path;
		}
		catch (Exception ex)
		{
			message = ex.Message;
		}
		finally
		{
			canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			canvas.worldCamera = null;
			scaler.uiScaleMode = scaleMode;
			camera.targetTexture = null;
			foreach (KeyValuePair<Transform, int> pair in layers)
			{
				if (pair.Key != null)
				{
					pair.Key.gameObject.layer = pair.Value;
				}
			}
			UnityEngine.Object.Destroy(cameraObject);
			texture.Release();
			UnityEngine.Object.Destroy(texture);
			_capturing = false;
		}
		done?.Invoke(ok, message);
	}

	// ----- UI helpers -----

	private static GameObject Box(Transform parent, string name, Color colour)
	{
		GameObject gameObject = new GameObject(name, typeof(RectTransform), typeof(Image));
		gameObject.transform.SetParent(parent, worldPositionStays: false);
		gameObject.GetComponent<Image>().color = colour;
		return gameObject;
	}

	private static GameObject Place(GameObject gameObject, float x, float y, float width, float height)
	{
		RectTransform rect = gameObject.GetComponent<RectTransform>();
		rect.anchorMin = (rect.anchorMax = new Vector2(0f, 1f));
		rect.pivot = new Vector2(0f, 1f);
		rect.anchoredPosition = new Vector2(x, 0f - y);
		rect.sizeDelta = new Vector2(width, height);
		return gameObject;
	}

	private Text MakeText(Transform parent, string name, float x, float y, float width, float height, int size, TextAnchor anchor)
	{
		GameObject gameObject = new GameObject(name, typeof(RectTransform), typeof(Text));
		gameObject.transform.SetParent(parent, worldPositionStays: false);
		Place(gameObject, x, y, width, height);
		Text text = gameObject.GetComponent<Text>();
		text.font = _font;
		text.fontSize = size;
		text.alignment = anchor;
		text.color = Color.white;
		text.horizontalOverflow = HorizontalWrapMode.Wrap;
		text.verticalOverflow = VerticalWrapMode.Truncate;
		text.raycastTarget = false;
		return text;
	}

	private Button MakeButton(Transform parent, string name, float x, float y, float width, float height, Color colour, out Text label, int size)
	{
		GameObject gameObject = Place(Box(parent, name, colour), x, y, width, height);
		Button button = gameObject.AddComponent<Button>();
		ColorBlock colors = button.colors;
		colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
		colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.5f);
		button.colors = colors;
		label = MakeText(gameObject.transform, "Label", 0f, 0f, width, height, size, TextAnchor.MiddleCenter);
		return button;
	}

	private InputField MakeSearchField(Transform parent, float x, float y, float width, float height)
	{
		GameObject gameObject = Place(Box(parent, "Search", new Color(1f, 1f, 1f, 0.95f)), x, y, width, height);
		Text text = MakeText(gameObject.transform, "Text", 14f, 0f, width - 28f, height, 18, TextAnchor.MiddleLeft);
		text.color = new Color(0.08f, 0.07f, 0.16f, 1f);
		text.supportRichText = false;
		text.horizontalOverflow = HorizontalWrapMode.Overflow;
		Text placeholder = MakeText(gameObject.transform, "Placeholder", 14f, 0f, width - 28f, height, 16, TextAnchor.MiddleLeft);
		placeholder.text = CMText.Get("search.placeholder");
		placeholder.color = new Color(0.3f, 0.3f, 0.4f, 0.75f);
		placeholder.fontStyle = FontStyle.Italic;
		InputField field = gameObject.AddComponent<InputField>();
		field.textComponent = text;
		field.placeholder = placeholder;
		field.lineType = InputField.LineType.SingleLine;
		field.caretColor = text.color;
		field.caretWidth = 2;
		field.customCaretColor = true;
		return field;
	}

	private static ScrollRect MakeScroll(Transform parent, string name, float x, float y, float width, float height, out RectTransform content)
	{
		GameObject gameObject = Place(Box(parent, name, Color.clear), x, y, width, height);
		gameObject.AddComponent<RectMask2D>();
		ScrollRect scroll = gameObject.AddComponent<ScrollRect>();
		GameObject contentObject = new GameObject("Content", typeof(RectTransform));
		contentObject.transform.SetParent(gameObject.transform, worldPositionStays: false);
		content = contentObject.GetComponent<RectTransform>();
		content.anchorMin = new Vector2(0f, 1f);
		content.anchorMax = new Vector2(1f, 1f);
		content.pivot = new Vector2(0.5f, 1f);
		content.anchoredPosition = Vector2.zero;
		content.sizeDelta = Vector2.zero;
		scroll.content = content;
		scroll.viewport = gameObject.GetComponent<RectTransform>();
		scroll.horizontal = false;
		scroll.vertical = true;
		scroll.movementType = ScrollRect.MovementType.Clamped;
		scroll.scrollSensitivity = 40f;
		return scroll;
	}
}
