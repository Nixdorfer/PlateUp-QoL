using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using PlateUpQoL.Picker.Logic;
using PlateUpQoL.Picker.Net;
using Kitchen;
using KitchenData;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Font = UnityEngine.Font;

namespace PlateUpQoL.Picker;

/// <summary>
/// F6 picker window (Unity UI).
/// Header: Free / Original Price toggle · search box · close.
/// Left: All, Favourites, Starting loadout and the categories (see PickerCategories). Right: a grid of blueprint
/// cards with the picture, the in-game name, in original-price mode the price, and a "+ Add to start" button
/// (in the Starting loadout category: − count + ×). Hovering a card shows the same details as the game's own
/// info card. While searching the other categories are dimmed; clicking one clears the search and opens it.
/// </summary>
public partial class ApplianceGUI : MonoBehaviour
{
	internal sealed class Card
	{
		public PickerEntry Entry;

		public GameObject Root;

		public RawImage Icon;

		public Text Placeholder;

		public Text Name;

		public Text Star;

		public GameObject PriceTag;

		public Text Price;

		public bool Rendered;

		/// <summary>"+ Add to start" (every category but Starting loadout).</summary>
		public Button AddButton;

		/// <summary>− count + × (Starting loadout category).</summary>
		public GameObject EditRow;

		public Button MinusButton;

		public Button PlusButton;

		public Button RemoveButton;

		public Text EditCount;

		/// <summary>"×N" on the picture while the blueprint is in the starting loadout.</summary>
		public GameObject Badge;

		public Text BadgeText;

		/// <summary>Blueprint mode on / off (Starting loadout category, appliances only; see ApplianceGUI.Loadout.cs).</summary>
		public Button BlueprintButton;

		public Text BlueprintText;
	}

	internal sealed class SideItem
	{
		public string Key;

		public string Label;

		public Button Button;

		public Image Background;

		public Text Text;

		public int Count;
	}

	/// <summary>Forwards pointer enter / exit of a card to the window (for the hover card).</summary>
	private sealed class HoverRelay : MonoBehaviour, IPointerEnterHandler, IEventSystemHandler, IPointerExitHandler
	{
		public Action Enter;

		public Action Exit;

		public void OnPointerEnter(PointerEventData eventData)
		{
			Enter?.Invoke();
		}

		public void OnPointerExit(PointerEventData eventData)
		{
			Exit?.Invoke();
		}
	}

	private const float Width = 1160f;

	private const float Height = 660f;

	private const float TooltipWidth = 360f;

	private static readonly Color Panel = new Color(0.1f, 0.08f, 0.2f, 0.98f);

	private static readonly Color Dark = new Color(0.05f, 0.04f, 0.11f, 0.98f);

	private static readonly Color Blueprint = new Color(0.12f, 0.3f, 0.58f, 1f);

	private static readonly Color BlueprintPaper = new Color(0.17f, 0.38f, 0.7f, 1f);

	private static readonly Color DecorCard = new Color(0.36f, 0.22f, 0.5f, 1f);

	private static readonly Color Lime = new Color(0.55f, 0.75f, 0.18f, 1f);

	private static readonly Color Orange = new Color(0.86f, 0.5f, 0.16f, 1f);

	private static readonly Color Gold = new Color(1f, 0.82f, 0.25f, 1f);

	private static readonly Color Muted = new Color(1f, 1f, 1f, 0.35f);

	private static readonly Color Teal = new Color(0.1f, 0.5f, 0.5f, 1f);

	private static readonly Color Danger = new Color(0.55f, 0.16f, 0.2f, 1f);

	private const float CardHeight = 200f;

	private static ApplianceGUI _instance;

	private Font _font;

	private GameObject _root;

	private InputField _search;

	private Image _priceBackground;

	private Text _priceText;

	private Text _status;

	private Text _placeholder;

	private Button _clearButton;

	private Text _clearText;

	private float _clearArmedUntil;

	private Text _emptyHint;

	private bool _loadoutDirty;

	private ScrollRect _gridScroll;

	private ScrollRect _sideScroll;

	private RectTransform _gridContent;

	private RectTransform _sideContent;

	private RectTransform _tooltip;

	private TextMeshProUGUI _tooltipTmp;

	private Text _tooltipText;

	private PickerEntry _hovered;

	private bool _tooltipPinned;

	private readonly List<Card> _cards = new List<Card>();

	private readonly List<SideItem> _side = new List<SideItem>();

	private readonly Queue<Card> _pictureQueue = new Queue<Card>();

	private string _selected = PickerCategories.All;

	private int _visibleCount;

	private string _query = "";

	private string _statusMessage = "";

	private float _statusUntil;

	private Locale _builtForLocale;

	/// <summary>ApplianceRegistry.Version the cards were made from (-1: none).</summary>
	private int _cardsVersion = -1;

	// Inputs of the last status line, so the text is only rebuilt when one of them changes.
	private string _statusShownMessage;

	private string _statusShownQuery;

	private int _statusShownVisible = -1;

	private int _statusShownTotal = -1;

	private bool _statusShownReady;

	private Locale _statusShownLocale;

	private string _statusShownSelected;

	private string _statusShownLoadout;

	private bool _savedCursorVisible;

	private CursorLockMode _savedCursorLock;

	/// <summary>True while the picker window is open. Other mods (e.g. a mouse-wheel camera zoom) should ignore input then.</summary>
	public static bool IsOpen => PickerModule.ShowMenu;

	/// <summary>True while the picker is open (kept for compatibility with the old IMGUI window).</summary>
	public static bool IsSearchFocused => PickerModule.ShowMenu;

	public static ApplianceGUI Instance => _instance;

	/// <summary>Creates the (hidden) picker once; F6 opens it.</summary>
	public static ApplianceGUI EnsureInstance()
	{
		if (_instance == null)
		{
			GameObject gameObject = new GameObject("DorysAppliancePickerGUI");
			UnityEngine.Object.DontDestroyOnLoad(gameObject);
			_instance = gameObject.AddComponent<ApplianceGUI>();
		}
		return _instance;
	}

	private void Awake()
	{
		if (_instance == null)
		{
			_instance = this;
		}
		SpawnService.RequestFinished += OnRequestFinished;
		StartingLoadout.Changed += OnLoadoutChanged;
		StartingLoadout.Refused += OnLoadoutRefused;
	}

	private void OnDestroy()
	{
		SpawnService.RequestFinished -= OnRequestFinished;
		StartingLoadout.Changed -= OnLoadoutChanged;
		StartingLoadout.Refused -= OnLoadoutRefused;
		if (_instance == this)
		{
			_instance = null;
		}
	}

	private void OnRequestFinished(bool ok, string message)
	{
		ShowStatus(message);
	}

	private void OnLoadoutChanged()
	{
		_loadoutDirty = true;
	}

	private void Update()
	{
		try
		{
			InputBlocker.Ensure();
			NativeMenu.SyncLanguage();
			// F6 itself is read by Core (QolExclusiveWindows): one window at a time, F6 again closes.
			bool keys = global::PlateUpQoL.Core.UI.QolUiHost.ExternalKeysFree;
			if (keys && PickerModule.ShowMenu && Input.GetKeyDown(KeyCode.Escape))
			{
				SetOpen(open: false);
			}
			else if (!PickerModule.ShowMenu && _root != null && _root.activeSelf)
			{
				SetOpen(open: false);
			}
			if (PickerModule.ShowMenu)
			{
				if (_builtForLocale != Localisation.CurrentLocale)
				{
					Rebuild();
				}
				Cursor.visible = true;
				Cursor.lockState = CursorLockMode.None;
				RedirectWheel();
				if (_loadoutDirty)
				{
					ApplyLoadoutChange();
				}
				UpdateClearButton();
				UpdateTooltip();
				RenderPictures();
				UpdateStatus();
			}
		}
		catch (Exception ex)
		{
			UnityEngine.Debug.LogError("[Dory's Appliance Picker] " + ex);
		}
	}

	internal void SetOpen(bool open)
	{
		if (open)
		{
			Open();
		}
		else
		{
			Close();
		}
	}

	private void Open()
	{
		if (!PickerModule.ShowMenu)
		{
			global::PlateUpQoL.Core.UI.QolExclusiveWindows.Activating("picker");
		}
		ApplianceRegistry.EnsureCurrent();
		EnsureBuilt();
		EnsureEventSystem();
		_savedCursorVisible = Cursor.visible;
		_savedCursorLock = Cursor.lockState;
		Input.imeCompositionMode = IMECompositionMode.On;
		PickerModule.ShowMenu = true;
		_root.SetActive(value: true);
		HideTooltip();
		StartingLoadout.RequestSync();
		_loadoutDirty = false;
		RefreshPrice();
		Refresh(resetScroll: true);
		_search.ActivateInputField();
		EventSystem.current?.SetSelectedGameObject(_search.gameObject);
	}

	/// <summary>Builds the window for the current language (or rebuilds it after a language change) and its cards.</summary>
	private void EnsureBuilt()
	{
		if (_root != null && _builtForLocale != Localisation.CurrentLocale)
		{
			DestroyWindow();
		}
		if (_root == null)
		{
			BuildWindow();
		}
		if (ApplianceRegistry.IsReady && _cardsVersion != ApplianceRegistry.Version)
		{
			BuildCards();
			_cardsVersion = ApplianceRegistry.Version;
		}
	}

	private void DestroyWindow()
	{
		if (_root != null)
		{
			UnityEngine.Object.Destroy(_root);
		}
		_root = null;
		_cards.Clear();
		_cardsVersion = -1;
		_statusShownMessage = null;
		_side.Clear();
		_pictureQueue.Clear();
		_hovered = null;
	}

	/// <summary>The game language changed while the window was open: rebuild every label in the new language.</summary>
	private void Rebuild()
	{
		string query = (_search != null) ? _search.text : "";
		DestroyWindow();
		ApplianceRegistry.EnsureCurrent();
		EnsureBuilt();
		_root.SetActive(value: true);
		_search.text = query;
		RefreshPrice();
		Refresh(resetScroll: true);
	}

	private void Close()
	{
		bool wasOpen = PickerModule.ShowMenu || (_root != null && _root.activeSelf);
		PickerModule.ShowMenu = false;
		if (!wasOpen)
		{
			return;
		}
		InputBlocker.NotifyClosed();
		if (_root != null)
		{
			GameObject selected = EventSystem.current?.currentSelectedGameObject;
			if (selected != null && selected.transform.IsChildOf(_root.transform))
			{
				EventSystem.current.SetSelectedGameObject(null);
			}
			HideTooltip();
			_root.SetActive(value: false);
		}
		Input.imeCompositionMode = IMECompositionMode.Auto;
		Cursor.visible = _savedCursorVisible;
		Cursor.lockState = _savedCursorLock;
	}

	private static void EnsureEventSystem()
	{
		if (EventSystem.current == null)
		{
			GameObject gameObject = new GameObject("DorysAppliancePickerEvents", typeof(EventSystem), typeof(StandaloneInputModule));
			gameObject.GetComponent<EventSystem>().sendNavigationEvents = false;
			UnityEngine.Object.DontDestroyOnLoad(gameObject);
		}
	}

	/// <summary>An OS font that covers both Latin and CJK text, so translated names never show as boxes.</summary>
	internal static Font LoadFont()
	{
		try
		{
			Font font = Font.CreateDynamicFontFromOSFont(new string[8] { "Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Source Han Sans SC", "SimHei", "Segoe UI", "Arial" }, 16);
			if (font != null)
			{
				return font;
			}
		}
		catch (Exception ex)
		{
			UnityEngine.Debug.LogWarning("[Dory's Appliance Picker] OS font unavailable: " + ex.Message);
		}
		return Resources.GetBuiltinResource<Font>("Arial.ttf");
	}

	private void BuildWindow()
	{
		_builtForLocale = Localisation.CurrentLocale;
		if (_font == null)
		{
			_font = LoadFont();
		}
		_root = new GameObject("DorysAppliancePickerWindow", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
		UnityEngine.Object.DontDestroyOnLoad(_root);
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
		windowRect.anchoredPosition = Vector2.zero;
		Transform w = window.transform;
		Place(Box(w, "Header", Dark), 0f, 0f, Width, 64f);
		Button price = MakeButton(w, "Price", 16f, 10f, 200f, 44f, Lime, out _priceText, 17);
		_priceBackground = price.GetComponent<Image>();
		price.onClick.AddListener(TogglePrice);
		_search = MakeSearchField(w, (Width - 520f) / 2f, 10f, 520f, 44f);
		_search.onValueChanged.AddListener(delegate
		{
			Refresh(resetScroll: true);
		});
		_clearButton = MakeButton(w, "ClearLoadout", Width - 240f, 10f, 168f, 44f, Danger, out _clearText, 16);
		_clearText.text = L10n.T("Clear loadout");
		_clearText.resizeTextForBestFit = true;
		_clearText.resizeTextMinSize = 11;
		_clearText.resizeTextMaxSize = 16;
		_clearButton.onClick.AddListener(ClearLoadoutClicked);
		_clearButton.gameObject.SetActive(value: false);
		BuildLoadoutHeader(w);
		Text closeText;
		Button close = MakeButton(w, "Close", Width - 60f, 10f, 44f, 44f, Danger, out closeText, 24);
		closeText.text = "×";
		close.onClick.AddListener(Close);
		Place(Box(w, "HeaderLine", Lime), 0f, 64f, Width, 3f);
		_sideScroll = MakeScroll(w, "Sidebar", 16f, 78f, 200f, 534f, out _sideContent);
		_sideScroll.GetComponent<Image>().color = Dark;
		VerticalLayoutGroup list = _sideContent.gameObject.AddComponent<VerticalLayoutGroup>();
		list.spacing = 4f;
		list.padding = new RectOffset(4, 4, 4, 4);
		list.childControlHeight = true;
		list.childControlWidth = true;
		list.childForceExpandHeight = false;
		list.childForceExpandWidth = true;
		_sideContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		_gridScroll = MakeScroll(w, "Grid", 228f, 78f, 916f, 534f, out _gridContent);
		_gridScroll.GetComponent<Image>().color = new Color(0.07f, 0.06f, 0.15f, 1f);
		GridLayoutGroup grid = _gridContent.gameObject.AddComponent<GridLayoutGroup>();
		grid.cellSize = new Vector2(138f, CardHeight);
		grid.spacing = new Vector2(10f, 10f);
		grid.padding = new RectOffset(10, 10, 10, 10);
		grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		grid.constraintCount = 6;
		_gridContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		_emptyHint = MakeText(w, "LoadoutEmpty", 280f, 260f, 812f, 120f, 18, TextAnchor.MiddleCenter);
		_emptyHint.text = L10n.T("Nothing here yet. Press \u201c+ Add to start\u201d on any card: every new run then starts with those blueprints, free.");
		_emptyHint.color = new Color(1f, 1f, 1f, 0.7f);
		_emptyHint.gameObject.SetActive(value: false);
		_status = MakeText(w, "Status", 20f, 620f, Width - 40f, 32f, 16, TextAnchor.MiddleLeft);
		foreach (SidebarCategory category in PickerCategories.Build())
		{
			AddSideItem(category.Key, category.Label);
		}
		FreeBuy.FreeBuyWindow.AddSidebarEntry(_sideContent, _font, Close);
		BuildTooltip();
		_root.SetActive(value: false);
	}

	private void BuildTooltip()
	{
		GameObject box = Box(_root.transform, "HoverCard", new Color(0.04f, 0.03f, 0.09f, 1f));
		box.GetComponent<Image>().raycastTarget = false;
		_tooltip = box.GetComponent<RectTransform>();
		_tooltip.anchorMin = _tooltip.anchorMax = new Vector2(0.5f, 0.5f);
		_tooltip.pivot = new Vector2(0f, 1f);
		_tooltip.sizeDelta = new Vector2(TooltipWidth + 28f, 100f);
		RectTransform edge = Box(box.transform, "Edge", Lime).GetComponent<RectTransform>();
		edge.anchorMin = new Vector2(0f, 0f);
		edge.pivot = new Vector2(0f, 0.5f);
		edge.anchorMax = new Vector2(0f, 1f);
		edge.offsetMin = Vector2.zero;
		edge.offsetMax = new Vector2(4f, 0f);
		edge.GetComponent<Image>().raycastTarget = false;
		_tooltipTmp = null;
		_tooltipText = null;
		TMP_FontAsset gameFont = GameFont();
		if (gameFont != null)
		{
			try
			{
				GameObject textObject = new GameObject("Text", typeof(RectTransform));
				textObject.transform.SetParent(box.transform, worldPositionStays: false);
				Place(textObject, 16f, 12f, TooltipWidth, 80f);
				_tooltipTmp = textObject.AddComponent<TextMeshProUGUI>();
				_tooltipTmp.font = gameFont;
				_tooltipTmp.fontSize = 16f;
				_tooltipTmp.color = Color.white;
				_tooltipTmp.richText = true;
				_tooltipTmp.enableWordWrapping = true;
				_tooltipTmp.raycastTarget = false;
				_tooltipTmp.alignment = TextAlignmentOptions.TopLeft;
			}
			catch (Exception ex)
			{
				UnityEngine.Debug.LogWarning("[Dory's Appliance Picker] TextMeshPro hover card unavailable, using plain text: " + ex.Message);
				_tooltipTmp = null;
			}
		}
		if (_tooltipTmp == null)
		{
			_tooltipText = MakeText(box.transform, "Text", 16f, 12f, TooltipWidth, 80f, 16, TextAnchor.UpperLeft);
			_tooltipText.supportRichText = true;
			_tooltipText.verticalOverflow = VerticalWrapMode.Overflow;
		}
		box.SetActive(value: false);
	}

	/// <summary>The game's own TextMeshPro font (with the per-language fallback), so sprites and icons render like in the game.</summary>
	private static TMP_FontAsset GameFont()
	{
		try
		{
			Dictionary<KitchenData.Font, TMP_FontAsset> fonts = GameData.Main?.GlobalLocalisation?.Fonts;
			if (fonts != null && fonts.TryGetValue(KitchenData.Font.Default, out var font))
			{
				return font;
			}
		}
		catch (Exception)
		{
		}
		return null;
	}

	private void AddSideItem(string key, string label)
	{
		GameObject gameObject = Box(_sideContent, "Category " + key, Blueprint);
		gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;
		Button button = gameObject.AddComponent<Button>();
		ColorBlock colors = button.colors;
		colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
		colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.45f);
		button.colors = colors;
		SideItem item = new SideItem
		{
			Key = key,
			Label = label,
			Button = button,
			Background = gameObject.GetComponent<Image>(),
			Text = MakeText(gameObject.transform, "Label", 12f, 0f, 176f, 34f, 16, TextAnchor.MiddleLeft)
		};
		item.Text.horizontalOverflow = HorizontalWrapMode.Wrap;
		item.Text.resizeTextForBestFit = true;
		item.Text.resizeTextMinSize = 11;
		item.Text.resizeTextMaxSize = 16;
		button.onClick.AddListener(delegate
		{
			Select(item.Key);
		});
		_side.Add(item);
	}

	private void BuildCards()
	{
		foreach (Card card in _cards)
		{
			UnityEngine.Object.Destroy(card.Root);
		}
		_cards.Clear();
		_pictureQueue.Clear();
		foreach (PickerEntry entry in ApplianceRegistry.Entries)
		{
			_cards.Add(MakeCard(entry));
		}
	}

	private Card MakeCard(PickerEntry entry)
	{
		GameObject gameObject = Box(_gridContent, "Entry " + entry.Id, entry.IsDecor ? DecorCard : Blueprint);
		Button button = gameObject.AddComponent<Button>();
		ColorBlock colors = button.colors;
		colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
		colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
		button.colors = colors;
		Place(Box(gameObject.transform, "Paper", BlueprintPaper), 9f, 8f, 120f, 116f).GetComponent<Image>().raycastTarget = false;
		GameObject iconObject = new GameObject("Picture", typeof(RectTransform), typeof(RawImage));
		iconObject.transform.SetParent(gameObject.transform, worldPositionStays: false);
		Place(iconObject, 13f, 10f, 112f, 112f);
		RawImage icon = iconObject.GetComponent<RawImage>();
		icon.raycastTarget = false;
		icon.color = new Color(1f, 1f, 1f, 0f);
		Text placeholder = MakeText(gameObject.transform, "Loading", 9f, 8f, 120f, 116f, 14, TextAnchor.MiddleCenter);
		placeholder.text = "…";
		placeholder.color = Muted;
		Text name = MakeText(gameObject.transform, "Name", 4f, 126f, 130f, 44f, 15, TextAnchor.MiddleCenter);
		name.text = ApplianceRegistry.GetDisplayName(entry);
		name.resizeTextForBestFit = true;
		name.resizeTextMinSize = 10;
		name.resizeTextMaxSize = 15;
		GameObject priceTag = Place(Box(gameObject.transform, "PriceTag", new Color(0.05f, 0.04f, 0.11f, 0.85f)), 4f, 4f, 64f, 24f);
		priceTag.GetComponent<Image>().raycastTarget = false;
		Text priceText = MakeText(priceTag.transform, "Price", 0f, 0f, 64f, 24f, 14, TextAnchor.MiddleCenter);
		priceText.color = Gold;
		priceText.resizeTextForBestFit = true;
		priceText.resizeTextMinSize = 9;
		priceText.resizeTextMaxSize = 14;
		Text starText;
		Button star = MakeButton(gameObject.transform, "Favourite", 106f, 4f, 28f, 28f, new Color(0f, 0f, 0f, 0.35f), out starText, 18);
		GameObject badge = Place(Box(gameObject.transform, "LoadoutBadge", new Color(0.05f, 0.04f, 0.11f, 0.85f)), 9f, 100f, 48f, 22f);
		badge.GetComponent<Image>().raycastTarget = false;
		Text badgeText = MakeText(badge.transform, "Count", 0f, 0f, 48f, 22f, 14, TextAnchor.MiddleCenter);
		badgeText.color = new Color(0.7f, 0.95f, 0.35f, 1f);
		Text addText;
		Button add = MakeButton(gameObject.transform, "AddToStart", 4f, 172f, 130f, 24f, Teal, out addText, 13);
		addText.text = L10n.T("+ Add to start");
		addText.resizeTextForBestFit = true;
		addText.resizeTextMinSize = 9;
		addText.resizeTextMaxSize = 13;
		GameObject editRow = new GameObject("LoadoutEdit", typeof(RectTransform));
		editRow.transform.SetParent(gameObject.transform, worldPositionStays: false);
		Place(editRow, 4f, 172f, 130f, 24f);
		Text minusText;
		Button minus = MakeButton(editRow.transform, "Minus", 0f, 0f, 30f, 24f, Teal, out minusText, 16);
		minusText.text = "−";
		Text editCount = MakeText(editRow.transform, "Count", 32f, 0f, 36f, 24f, 15, TextAnchor.MiddleCenter);
		Text plusText;
		Button plus = MakeButton(editRow.transform, "Plus", 70f, 0f, 30f, 24f, Teal, out plusText, 16);
		plusText.text = "+";
		Text removeText;
		Button remove = MakeButton(editRow.transform, "Remove", 102f, 0f, 28f, 24f, Danger, out removeText, 15);
		removeText.text = "×";
		Card card = new Card
		{
			Entry = entry,
			Root = gameObject,
			Icon = icon,
			Placeholder = placeholder,
			Name = name,
			Star = starText,
			PriceTag = priceTag,
			Price = priceText,
			AddButton = add,
			EditRow = editRow,
			MinusButton = minus,
			PlusButton = plus,
			RemoveButton = remove,
			EditCount = editCount,
			Badge = badge,
			BadgeText = badgeText
		};
		add.onClick.AddListener(delegate
		{
			ChangeLoadout(card.Entry, 1);
		});
		plus.onClick.AddListener(delegate
		{
			ChangeLoadout(card.Entry, 1);
		});
		minus.onClick.AddListener(delegate
		{
			ChangeLoadout(card.Entry, -1);
		});
		remove.onClick.AddListener(delegate
		{
			RemoveFromLoadout(card.Entry);
		});
		BuildBlueprintToggle(card);
		UpdateLoadoutCard(card);
		UpdateStar(card);
		UpdateCardPrice(card, NativeMenu.SpawnAtOriginalPrice);
		star.onClick.AddListener(delegate
		{
			ApplianceRegistry.ToggleFavourite(card.Entry.Id);
			UpdateStar(card);
			if (_selected == PickerCategories.Favourites)
			{
				Refresh(resetScroll: false);
			}
			else
			{
				UpdateSidebar();
			}
		});
		button.onClick.AddListener(delegate
		{
			Spawn(card.Entry);
		});
		HoverRelay hover = gameObject.AddComponent<HoverRelay>();
		hover.Enter = delegate
		{
			_tooltipPinned = false;
			ShowTooltip(card.Entry);
		};
		hover.Exit = delegate
		{
			if (_hovered == card.Entry && !_tooltipPinned)
			{
				HideTooltip();
			}
		};
		return card;
	}

	/// <summary>Badge, add button or −/+ row of one card, for the current loadout and category.</summary>
	private void UpdateLoadoutCard(Card card)
	{
		int count = StartingLoadout.Count(card.Entry.Id);
		bool editing = _selected == PickerCategories.StartLoadout;
		card.Badge.SetActive(count > 0 && !editing);
		card.BadgeText.text = "×" + count;
		card.AddButton.gameObject.SetActive(!editing);
		card.EditRow.SetActive(editing);
		card.EditCount.text = count.ToString();
		UpdateBlueprintToggle(card, editing);
	}

	private void ChangeLoadout(PickerEntry entry, int delta)
	{
		string name = ApplianceRegistry.GetDisplayName(entry);
		switch (StartingLoadout.Add(entry.Id, delta))
		{
		case StartingLoadout.Outcome.NoChannel:
			ShowStatus(L10n.T("The host doesn't run the same version of this mod, so you can't change the starting loadout in this game."));
			break;
		case StartingLoadout.Outcome.Unchanged:
			if (delta > 0)
			{
				ShowStatus(L10n.F("The starting loadout is full ({0} blueprints at most, {1} of each)", LoadoutList.MaxTotal, LoadoutList.MaxPerEntry));
			}
			break;
		default:
		{
			int count = StartingLoadout.Count(entry.Id);
			ShowStatus((count > 0) ? L10n.F("Added to the starting loadout: {0} (×{1})", name, count) : L10n.F("Removed from the starting loadout: {0}", name));
			break;
		}
		}
		ApplyLoadoutChange();
	}

	private void RemoveFromLoadout(PickerEntry entry)
	{
		switch (StartingLoadout.Remove(entry.Id))
		{
		case StartingLoadout.Outcome.NoChannel:
			ShowStatus(L10n.T("The host doesn't run the same version of this mod, so you can't change the starting loadout in this game."));
			break;
		case StartingLoadout.Outcome.Done:
			ShowStatus(L10n.F("Removed from the starting loadout: {0}", ApplianceRegistry.GetDisplayName(entry)));
			break;
		}
		ApplyLoadoutChange();
	}

	/// <summary>Shows a loadout change (own, or the host's state arriving): badges, rows, sidebar count, category.</summary>
	private void ApplyLoadoutChange()
	{
		_loadoutDirty = false;
		if (_root == null)
		{
			return;
		}
		if (_selected == PickerCategories.StartLoadout)
		{
			Refresh(resetScroll: false);
			return;
		}
		foreach (Card card in _cards)
		{
			UpdateLoadoutCard(card);
		}
		UpdateSidebar();
	}

	/// <summary>Clear-all needs a second click within 3 seconds.</summary>
	private void ClearLoadoutClicked()
	{
		if (Time.unscaledTime < _clearArmedUntil)
		{
			_clearArmedUntil = 0f;
			if (StartingLoadout.Clear() == StartingLoadout.Outcome.NoChannel)
			{
				ShowStatus(L10n.T("The host doesn't run the same version of this mod, so you can't change the starting loadout in this game."));
			}
			else
			{
				ShowStatus(L10n.T("Starting loadout cleared"));
			}
			ApplyLoadoutChange();
		}
		else
		{
			_clearArmedUntil = Time.unscaledTime + 3f;
		}
		UpdateClearButton();
	}

	private void UpdateClearButton()
	{
		if (_clearButton == null)
		{
			return;
		}
		bool show = _selected == PickerCategories.StartLoadout && _query.Length == 0 && StartingLoadout.Current.Total > 0;
		if (_clearButton.gameObject.activeSelf != show)
		{
			_clearButton.gameObject.SetActive(show);
		}
		string label = (Time.unscaledTime < _clearArmedUntil) ? L10n.T("Click again to clear") : L10n.T("Clear loadout");
		if (_clearText.text != label)
		{
			_clearText.text = label;
		}
		UpdateLoadoutHeader();
	}

	private static void UpdateStar(Card card)
	{
		bool favourite = ApplianceRegistry.IsFavourite(card.Entry.Id);
		card.Star.text = (favourite ? "★" : "☆");
		card.Star.color = (favourite ? Gold : Color.white);
	}

	/// <summary>Price shown on a card: the blueprint's purchase cost in original-price mode, nothing in free mode.</summary>
	internal static string PriceLabel(PickerEntry entry, bool originalPrice)
	{
		if (!originalPrice)
		{
			return "";
		}
		return ApplianceDetails.FormatPrice((entry.Appliance != null) ? entry.Appliance.PurchaseCost : 0);
	}

	private static void UpdateCardPrice(Card card, bool originalPrice)
	{
		string label = PriceLabel(card.Entry, originalPrice);
		card.Price.text = label;
		card.PriceTag.SetActive(label.Length > 0);
	}

	private void Spawn(PickerEntry entry)
	{
		string name = ApplianceRegistry.GetDisplayName(entry);
		bool originalPrice = NativeMenu.SpawnAtOriginalPrice;
		string error;
		switch (SpawnService.Spawn(entry, originalPrice, out error))
		{
		case SpawnService.Outcome.Spawned:
			ShowStatus((originalPrice && entry.Appliance != null) ? L10n.F("Spawned: {0} (price {1})", name, ApplianceDetails.FormatPrice(entry.Appliance.PurchaseCost)) : L10n.F("Spawned: {0} (free)", name));
			break;
		case SpawnService.Outcome.Requested:
			ShowStatus(L10n.F("Asked the host to spawn {0}…", name));
			break;
		case SpawnService.Outcome.NoChannel:
			ShowStatus(L10n.T("The host doesn't run the same version of this mod, so you can't spawn in this game."));
			break;
		default:
			ShowStatus(L10n.F("Failed to spawn {0}: {1}", name, error));
			break;
		}
	}

	/// <summary>
	/// A sidebar category was clicked. While a search is typed the categories other than "All" stay clickable (dimmed): a click
	/// clears the search and opens the category. "All" keeps the search (it is the category searches run in).
	/// </summary>
	private void Select(string key)
	{
		_selected = key;
		if (key != PickerCategories.All && _search != null && _search.text.Length > 0)
		{
			_search.SetTextWithoutNotify("");
		}
		Refresh(resetScroll: true);
	}

	private void Refresh(bool resetScroll)
	{
		if (_search == null)
		{
			return;
		}
		_query = _search.text.Trim();
		if (_query.Length > 0)
		{
			_selected = PickerCategories.All;
		}
		_pictureQueue.Clear();
		_visibleCount = 0;
		foreach (Card card in _cards)
		{
			bool visible = ApplianceRegistry.MatchesSearch(card.Entry, _query) && PickerCategories.InCategory(card.Entry, _selected);
			UpdateLoadoutCard(card);
			card.Root.SetActive(visible);
			if (visible)
			{
				_visibleCount++;
				if (!card.Rendered)
				{
					_pictureQueue.Enqueue(card);
				}
			}
		}
		foreach (Card card in _cards)
		{
			if (!card.Rendered && !card.Root.activeSelf)
			{
				_pictureQueue.Enqueue(card);
			}
		}
		if (_hovered != null && !_cards.Any((Card c) => c.Entry == _hovered && c.Root.activeSelf))
		{
			HideTooltip();
		}
		UpdateSidebar();
		_emptyHint.gameObject.SetActive(_selected == PickerCategories.StartLoadout && _query.Length == 0 && _visibleCount == 0);
		UpdateClearButton();
		if (resetScroll)
		{
			Canvas.ForceUpdateCanvases();
			_gridScroll.verticalNormalizedPosition = 1f;
		}
	}

	private void UpdateSidebar()
	{
		bool searching = _query.Length > 0;
		foreach (SideItem item in _side)
		{
			item.Count = ApplianceRegistry.Entries.Count((PickerEntry e) => PickerCategories.InCategory(e, item.Key));
			item.Text.text = item.Label + "  (" + item.Count + ")";
			// Searching searches every category ("All" lit); the others look dimmed but stay clickable (Select clears the search).
			bool dimmed = searching && item.Key != PickerCategories.All;
			item.Button.interactable = true;
			item.Background.color = ((item.Key == _selected) ? Lime : (dimmed ? new Color(Blueprint.r, Blueprint.g, Blueprint.b, Blueprint.a * 0.55f) : Blueprint));
			item.Text.color = (dimmed ? Muted : Color.white);
			bool always = item.Key == PickerCategories.All || item.Key == PickerCategories.Favourites || item.Key == PickerCategories.StartLoadout;
			item.Button.gameObject.SetActive(always || item.Count > 0);
		}
	}

	private void RefreshPrice()
	{
		bool originalPrice = NativeMenu.SpawnAtOriginalPrice;
		_priceText.text = (originalPrice ? L10n.T("Spawn: Original Price") : L10n.T("Spawn: Free"));
		_priceBackground.color = (originalPrice ? Orange : Lime);
		foreach (Card card in _cards)
		{
			UpdateCardPrice(card, originalPrice);
		}
		if (_hovered != null)
		{
			ShowTooltip(_hovered);
		}
	}

	private void TogglePrice()
	{
		NativeMenu.SetSpawnAtOriginalPrice(!NativeMenu.SpawnAtOriginalPrice);
		RefreshPrice();
		ShowStatus(NativeMenu.SpawnAtOriginalPrice ? L10n.T("Now spawning at original price") : L10n.T("Now spawning for free"));
	}

	/// <summary>The last status message (self-test).</summary>
	internal string StatusMessage => _statusMessage;

	private void ShowStatus(string message)
	{
		_statusMessage = message;
		_statusUntil = Time.unscaledTime + 4f;
	}

	/// <summary>Updates the status line; the text is only rebuilt (and allocated) when something in it changed.</summary>
	private void UpdateStatus()
	{
		bool ready = ApplianceRegistry.IsReady;
		string message = ((Time.unscaledTime < _statusUntil) ? _statusMessage : null) ?? "";
		int total = ready ? ApplianceRegistry.Entries.Count : 0;
		Locale locale = Localisation.CurrentLocale;
		string loadout = (_selected == PickerCategories.StartLoadout) ? (StartingLoadout.ShownTotal + "/" + StartingLoadout.HiddenTotal + (PickerNet.IsClient ? "c" : "")) : "";
		if (_statusShownMessage != null && ready == _statusShownReady && message == _statusShownMessage && _query == _statusShownQuery
 && _visibleCount == _statusShownVisible && total == _statusShownTotal && locale == _statusShownLocale && _selected == _statusShownSelected && loadout == _statusShownLoadout)
		{
			return;
		}
		_statusShownSelected = _selected;
		_statusShownLoadout = loadout;
		_statusShownMessage = message;
		_statusShownReady = ready;
		_statusShownQuery = _query;
		_statusShownVisible = _visibleCount;
		_statusShownTotal = total;
		_statusShownLocale = locale;
		if (!ready)
		{
			_status.text = L10n.T("Appliance list not loaded yet") + (string.IsNullOrEmpty(ApplianceRegistry.LastError) ? "" : (": " + ApplianceRegistry.LastError));
			return;
		}
		string text;
		if (_query.Length > 0)
		{
			text = L10n.F("{0} results for \"{1}\"", _visibleCount, _query);
		}
		else if (_selected == PickerCategories.StartLoadout)
		{
			int blueprints = StartingLoadout.ShownTotal;
			text = PickerNet.IsClient ? LoadoutText.F("Starting loadout (the host's, shared by every player): {0} free items for every new run", blueprints) : LoadoutText.F("Starting loadout: {0} free items for every new run", blueprints);
			int hidden = StartingLoadout.HiddenTotal;
			if (hidden > 0)
			{
				text = text + " " + L10n.F("(+{0} not in the current blueprint list: kept, not handed out; \u201cClear loadout\u201d removes them)", hidden);
			}
		}
		else
		{
			text = L10n.F("Showing {0} / {1} items", _visibleCount, ApplianceRegistry.Entries.Count);
		}
		text = text + "   ·   " + L10n.T("Click a blueprint to spawn · ☆ favourite · + starting loadout · F6 / Esc to close");
		if (message.Length > 0)
		{
			text = message + "      " + text;
		}
		_status.text = text;

	}

	/// <summary>
	/// The mouse wheel only ever scrolls the picker: over the sidebar it scrolls the sidebar, anywhere else in the
	/// window (or on the dimmed background) it scrolls the grid. The full-screen shade keeps the pointer "over UI".
	/// </summary>
	private void RedirectWheel()
	{
		float wheel = Input.mouseScrollDelta.y;
		if (Mathf.Approximately(wheel, 0f) || _gridScroll == null)
		{
			return;
		}
		Vector2 mouse = Input.mousePosition;
		if (RectTransformUtility.RectangleContainsScreenPoint(_gridScroll.viewport, mouse, null) || RectTransformUtility.RectangleContainsScreenPoint(_sideScroll.viewport, mouse, null))
		{
			return;
		}
		float overflow = _gridContent.rect.height - _gridScroll.viewport.rect.height;
		if (overflow > 1f)
		{
			_gridScroll.verticalNormalizedPosition = Mathf.Clamp01(_gridScroll.verticalNormalizedPosition + wheel * _gridScroll.scrollSensitivity / overflow);
		}
	}

	private void ShowTooltip(PickerEntry entry)
	{
		if (_tooltip == null || entry == null)
		{
			return;
		}
		_hovered = entry;
		string text;
		List<DetailRow> rows = ApplianceDetails.GetRows(entry, NativeMenu.SpawnAtOriginalPrice);
		if (_tooltipTmp != null)
		{
			text = RichText.Compose(rows, textMeshPro: true, L10n.IsChinese);
			_tooltipTmp.text = text;
			float height = _tooltipTmp.GetPreferredValues(text, TooltipWidth, 0f).y;
			_tooltipTmp.rectTransform.sizeDelta = new Vector2(TooltipWidth, height);
			_tooltip.sizeDelta = new Vector2(TooltipWidth + 28f, height + 24f);
		}
		else
		{
			text = RichText.Compose(rows, textMeshPro: false, L10n.IsChinese);
			_tooltipText.text = text;
			float height = _tooltipText.preferredHeight;
			_tooltipText.rectTransform.sizeDelta = new Vector2(TooltipWidth, height);
			_tooltip.sizeDelta = new Vector2(TooltipWidth + 28f, height + 24f);
		}
		_tooltip.gameObject.SetActive(value: true);
		_tooltip.SetAsLastSibling();
		UpdateTooltip();
	}

	private void HideTooltip()
	{
		_hovered = null;
		_tooltipPinned = false;
		if (_tooltip != null)
		{
			_tooltip.gameObject.SetActive(value: false);
		}
	}

	private void UpdateTooltip()
	{
		if (_tooltip == null || _hovered == null || _tooltipPinned)
		{
			return;
		}
		PlaceTooltip(Input.mousePosition);
	}

	/// <summary>Puts the hover card next to a screen point, kept inside the screen.</summary>
	private void PlaceTooltip(Vector2 screenPoint)
	{
		RectTransform canvasRect = _root.GetComponent<RectTransform>();
		Canvas canvas = _root.GetComponent<Canvas>();
		Camera camera = (canvas.renderMode == RenderMode.ScreenSpaceOverlay) ? null : canvas.worldCamera;
		if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPoint, camera, out var local))
		{
			return;
		}
		Rect area = canvasRect.rect;
		Vector2 size = _tooltip.sizeDelta;
		float x = local.x + 20f;
		float y = local.y - 20f;
		if (x + size.x > area.xMax)
		{
			x = local.x - 20f - size.x;
		}
		if (y - size.y < area.yMin)
		{
			y = area.yMin + size.y;
		}
		x = Mathf.Max(area.xMin, x);
		y = Mathf.Min(area.yMax, y);
		_tooltip.anchoredPosition = new Vector2(x, y);
	}

	/// <summary>Renders blueprint pictures a few at a time (about 8 ms per frame) so opening the window never stalls.</summary>
	private void RenderPictures()
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		while (_pictureQueue.Count > 0 && stopwatch.ElapsedMilliseconds < 8)
		{
			Card card = _pictureQueue.Dequeue();
			if (card.Rendered)
			{
				continue;
			}
			card.Rendered = true;
			try
			{
				GameObject prefab = (card.Entry.Decor != null) ? GameData.Main?.DecoratorPrefabView?.GetPrefab(card.Entry.Decor) : card.Entry.Appliance.Prefab;
				Texture2D picture = ((prefab != null) ? PrefabSnapshot.GetApplianceSnapshot(prefab) : null);
				if (picture != null)
				{
					card.Icon.texture = picture;
					card.Icon.color = Color.white;
					card.Placeholder.text = "";
				}
				else
				{
					card.Placeholder.text = L10n.T("No preview");
				}
			}
			catch (Exception ex)
			{
				card.Placeholder.text = L10n.T("No preview");
				UnityEngine.Debug.LogWarning("[Dory's Appliance Picker] No picture for " + ApplianceRegistry.GetDisplayName(card.Entry) + ": " + ex.Message);
			}
		}
	}

	// ---------------------------------------------------------------- self-test hooks

	internal GameObject RootObject => _root;

	internal IReadOnlyList<Card> Cards => _cards;

	internal IReadOnlyList<SideItem> Sidebar => _side;

	internal string SelectedKey => _selected;

	internal int PendingPictures => _pictureQueue.Count;

	internal string TooltipText => (_tooltip == null || !_tooltip.gameObject.activeSelf) ? "" : ((_tooltipTmp != null) ? _tooltipTmp.text : _tooltipText.text);

	internal bool TooltipUsesTextMeshPro => _tooltipTmp != null;

	internal void TestOpen()
	{
		if (!PickerModule.ShowMenu)
		{
			Open();
		}
	}

	internal void TestClose()
	{
		Close();
	}

	internal void TestSelect(string key)
	{
		_search.text = "";
		Select(key);
	}

	internal void TestSearch(string text)
	{
		_search.text = text;
		Refresh(resetScroll: true);
	}

	internal void TestRefreshPrice()
	{
		RefreshPrice();
	}

	/// <summary>Shows the hover card for an entry, pinned at a point in the window (as if the mouse rested on it).</summary>
	internal void TestHover(PickerEntry entry, Vector2 screenPoint)
	{
		ShowTooltip(entry);
		_tooltipPinned = true;
		PlaceTooltip(screenPoint);
	}

	internal void TestHideTooltip()
	{
		HideTooltip();
	}

	internal void TestClickClear()
	{
		ClearLoadoutClicked();
	}

	internal bool EmptyHintShown => _emptyHint != null && _emptyHint.gameObject.activeSelf;

	internal void TestRenderAllPictures(int budgetMs)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		while (_pictureQueue.Count > 0 && stopwatch.ElapsedMilliseconds < budgetMs)
		{
			RenderPictures();
		}
	}

	// ---------------------------------------------------------------- UI helpers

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
		rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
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
		button.colors = colors;
		label = MakeText(gameObject.transform, "Label", 0f, 0f, width, height, size, TextAnchor.MiddleCenter);
		return button;
	}

	private InputField MakeSearchField(Transform parent, float x, float y, float width, float height)
	{
		GameObject gameObject = Place(Box(parent, "Search", new Color(1f, 1f, 1f, 0.95f)), x, y, width, height);
		Text text = MakeText(gameObject.transform, "Text", 14f, 0f, width - 28f, height, 19, TextAnchor.MiddleLeft);
		text.color = new Color(0.08f, 0.07f, 0.16f, 1f);
		text.supportRichText = false;
		text.horizontalOverflow = HorizontalWrapMode.Overflow;
		_placeholder = MakeText(gameObject.transform, "Placeholder", 14f, 0f, width - 28f, height, 17, TextAnchor.MiddleLeft);
		_placeholder.text = L10n.T("Search appliances…");
		_placeholder.color = new Color(0.3f, 0.3f, 0.4f, 0.75f);
		_placeholder.fontStyle = FontStyle.Italic;
		InputField field = gameObject.AddComponent<InputField>();
		field.textComponent = text;
		field.placeholder = _placeholder;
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
