using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using PlateUpQoL.Picker.Logic;
using PlateUpQoL.Picker.Net;
using Kitchen;
using KitchenData;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Font = UnityEngine.Font;
using ButtonState = Controllers.ButtonState;
using InputState = Controllers.InputState;

namespace PlateUpQoL.Picker.FreeBuy;

/// <summary>
/// The night shop window (Unity UI, same look as the F6 picker). Left: the F6 picker's categories (All, Favourites,
/// Ingredients, ...; FreeBuyWindow.Sidebar.cs), then a grid of tonight's blueprints with picture, name, letter price and
/// "+" (hovering one shows the game's appliance info); right: the shared cart with − / + / × per blueprint, the total
/// price (information only) and who is ready. Bottom: Ready (toggles; labelled Skip while the shared cart is empty:
/// everyone ready on an empty cart closes the shop and spawns nothing). There is no Cancel / close: the window closes
/// for everyone when everyone is ready, or when the host presses "Finish now" twice (host only, shown when more than
/// one machine is in the game; the same letters from the current cart). A window that is closed unexpectedly or fails to show counts as ready
/// (heartbeats to the host, see FreeBuySession). Opens by itself for every player when the night's session starts
/// (also on a night loaded from a save); if it was lost it can be reopened from the F6 picker's sidebar.
/// Game input is blocked while it is open (InputBlocker); controllers (and the keyboard's menu keys) drive it through
/// the game's menu actions instead: D-pad / stick choose a blueprint, A adds, X removes one copy, Start toggles Ready
/// (see <see cref="OnMenuInput" />).
/// </summary>
public partial class FreeBuyWindow : MonoBehaviour
{
	internal sealed class Cell
	{
		public int Id;

		public FreeBuyItem Item;

		public GameObject Root;

		public RawImage Icon;

		public Text Placeholder;

		public Text Name;

		public Text Price;

		public GameObject Badge;

		public Text BadgeText;

		public Button Plus;

		/// <summary>Gold frame of the controller's current blueprint.</summary>
		public GameObject Focus;

		public bool Rendered;
	}

	internal sealed class CartRow
	{
		public int Id;

		public GameObject Root;

		public Text Name;

		public Text Count;
	}

	private const float Width = 1160f;

	private const float Height = 660f;

	private const float CartX = 796f;

	private const float CartWidth = 348f;

	/// <summary>The category sidebar left of the grid (FreeBuyWindow.Sidebar.cs).</summary>
	private const float SideX = 16f;

	private const float SideWidth = 150f;

	private const float GridX = 174f;

	private const float GridWidth = 612f;

	private static readonly Color Panel = new Color(0.1f, 0.08f, 0.2f, 0.98f);

	private static readonly Color Dark = new Color(0.05f, 0.04f, 0.11f, 0.98f);

	private static readonly Color Blueprint = new Color(0.12f, 0.3f, 0.58f, 1f);

	private static readonly Color BlueprintPaper = new Color(0.17f, 0.38f, 0.7f, 1f);

	private static readonly Color Lime = new Color(0.55f, 0.75f, 0.18f, 1f);

	private static readonly Color Orange = new Color(0.86f, 0.5f, 0.16f, 1f);

	private static readonly Color Gold = new Color(1f, 0.82f, 0.25f, 1f);

	private static readonly Color Muted = new Color(1f, 1f, 1f, 0.35f);

	private static readonly Color Teal = new Color(0.1f, 0.5f, 0.5f, 1f);

	private static readonly Color Danger = new Color(0.55f, 0.16f, 0.2f, 1f);

	private static readonly Color Grey = new Color(0.32f, 0.32f, 0.38f, 1f);

	/// <summary>The blueprint cost when it is more than the coins.</summary>
	private static readonly Color OverBudgetRed = new Color(1f, 0.38f, 0.36f, 1f);

	/// <summary>Wallpaper / floor cells (renovation shop), as the F6 picker's decor cards.</summary>
	private static readonly Color DecorCard = new Color(0.36f, 0.22f, 0.5f, 1f);

	private static FreeBuyWindow _instance;

	private Font _font;

	private GameObject _root;

	private Locale _builtForLocale;

	private Text _title;

	private InputField _search;

	private ScrollRect _gridScroll;

	private RectTransform _gridContent;

	private RectTransform _cartContent;

	private Text _cartTitle;

	private Text _cartEmpty;

	private Text _total;

	/// <summary>Right column line 1 (batch 3 C1): the players that are not ready.</summary>
	private Text _readyInfo;

	/// <summary>Right column line 2: the restaurant's coins.</summary>
	private Text _money;

	private Text _status;

	private Text _gridEmpty;

	private Button _readyButton;

	private Image _readyBackground;

	private Text _readyText;

	private Button _clearButton;

	/// <summary>The host's "Finish now" (bottom bar, left of Ready): hidden for clients and when the host is alone.</summary>
	private Button _finishButton;

	private Image _finishBackground;

	private Text _finishText;

	private string _finishKey;

	private readonly FinishNowConfirm _finishConfirm = new FinishNowConfirm();

	private const float StatusWidth = 760f;

	private const float FinishWidth = 196f;

	private readonly List<Cell> _cells = new List<Cell>();

	private readonly List<CartRow> _rows = new List<CartRow>();

	private readonly Queue<Cell> _pictureQueue = new Queue<Cell>();

	private string _catalogKey;

	private string _cartKey;

	private string _readyKey;

	private int _autoShownSession;

	private string _message = "";

	private float _messageUntil;

	private bool _savedCursorVisible;

	private CursorLockMode _savedCursorLock;

	private FreeBuyState _shown;

	/// <summary>Columns of the blueprint grid (controller navigation moves by a row).</summary>
	internal const int Columns = 4;

	private const float CellHeight = 196f;

	private const float CellSpacing = 8f;

	/// <summary>The controller's current blueprint (appliance ID, 0: none yet).</summary>
	private int _focusId;

	/// <summary>The session the controller's blueprint belongs to (a new night starts without one).</summary>
	private int _focusSession;

	/// <summary>A controller / menu key was used since the window opened (the controls hint stays visible).</summary>
	private bool _padUsed;

	/// <summary>Per local player: menu buttons held last frame, and when a held direction repeats.</summary>
	private readonly Dictionary<int, int> _padHeld = new Dictionary<int, int>();

	private readonly Dictionary<int, float> _padRepeatAt = new Dictionary<int, float>();

	/// <summary>The cart (session, stamp) this machine last said Ready to; 0: none pending.</summary>
	private int _readySentStamp;

	private int _readySentSession;

	/// <summary>The session this window last reported as shown to the host, and when the next report is due.</summary>
	private int _reportedSession;

	private float _nextReport;

	/// <summary>The window closed because the state was gone for a moment (a client's channel hiccup): it reopens by itself when the same session comes back.</summary>
	private int _reopenSession;

	/// <summary>Self-test: window reports sent (shown, lost).</summary>
	internal static int ShownReports;

	internal static int LostReports;

	/// <summary>True while the night shop window is open (game input is blocked then, see InputBlocker).</summary>
	public static bool IsOpen { get; private set; }

	public static bool Exists => _instance != null;

	internal static FreeBuyWindow Instance => _instance;

	/// <summary>The window can be (re)opened now: a session is open tonight, or one can be started.</summary>
	public static bool CanReopen
	{
		get
		{
			FreeBuyState state = FreeBuyNet.State;
			return state != null && ((state.Open && !state.Done) || state.CanStart);
		}
	}

	public static FreeBuyWindow EnsureInstance()
	{
		if (_instance == null)
		{
			GameObject gameObject = new GameObject("DorysAppliancePickerNightShop");
			UnityEngine.Object.DontDestroyOnLoad(gameObject);
			_instance = gameObject.AddComponent<FreeBuyWindow>();
		}
		return _instance;
	}

	/// <summary>The sidebar's "Night shop" entry: shows tonight's session, or asks the host to open one.</summary>
	public static void OpenFromSidebar()
	{
		FreeBuyState state = FreeBuyNet.State;
		if (state == null)
		{
			return;
		}
		FreeBuyWindow window = EnsureInstance();
		if (!state.Open && state.CanStart)
		{
			FreeBuyNet.Send(FreeBuyOps.Open);
			window._autoShownSession = 0;
			window._openWhenStarted = true;
			return;
		}
		window.Open();
	}

	private bool _openWhenStarted;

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
			if (IsOpen)
			{
				// Destroyed while open (scene teardown, another mod): this machine counts as ready.
				ReportLost("window object destroyed");
			}
			_instance = null;
			IsOpen = false;
		}
	}

	/// <summary>This machine's window is gone while its session is open: the host counts the machine as ready.</summary>
	private void ReportLost(string why)
	{
		try
		{
			FreeBuyState state = FreeBuyNet.State;
			int session = (state != null && state.Open && !state.Done) ? state.Session : _reportedSession;
			if (session != 0)
			{
				LostReports++;
				FreeBuyNet.ReportWindow(shown: false, session);
				UnityEngine.Debug.Log("[Dory's Appliance Picker] Night shop window lost (" + why + "): this machine counts as ready");
			}
		}
		catch (Exception ex)
		{
			UnityEngine.Debug.LogWarning("[Dory's Appliance Picker] Night shop lost report failed: " + ex.Message);
		}
		_reportedSession = 0;
	}

	/// <summary>Tells the host this window is shown (on open and every few seconds), so it is not counted as lost.</summary>
	private void ReportShown(FreeBuyState state)
	{
		if (state.Session == _reportedSession && Time.unscaledTime < _nextReport)
		{
			return;
		}
		_reportedSession = state.Session;
		_nextReport = Time.unscaledTime + FreeBuySession.HeartbeatInterval;
		ShownReports++;
		FreeBuyNet.ReportWindow(shown: true, state.Session);
	}

	private void Update()
	{
		try
		{
			if (!global::PlateUpQoL.Core.QolGate.Picker)
			{
				// Picker switched off (F1) while the shop is open: the host stops the session, so do not leave a
				// window nobody can close.
				if (IsOpen)
				{
					Close();
				}
				return;
			}
			FreeBuyState state = FreeBuyNet.State;
			bool live = state != null && state.Open && !state.Done && state.Session != 0;
			if (live && ((state.Session != _autoShownSession && (!state.Blocked || _openWhenStarted)) || (!IsOpen && state.Session == _reopenSession)))
			{
				_autoShownSession = state.Session;
				_reopenSession = 0;
				_openWhenStarted = false;
				OpenOrReport();
			}
			if (!IsOpen)
			{
				return;
			}
			if (state == null)
			{
				// A client lost the host's state for a moment: reopen when the same session comes back.
				_reopenSession = _reportedSession;
				Close();
				return;
			}
			if (!state.Open || state.Done)
			{
				Close();
				return;
			}
			if (_root == null || !_root.activeSelf)
			{
				// Closed by something else (no Cancel / close exists): this machine counts as ready.
				ReportLost("window hidden or destroyed");
				HideBroken();
				return;
			}
			// No Esc / close: the window stays until everyone is ready.
			if (_builtForLocale != Localisation.CurrentLocale)
			{
				Rebuild();
			}
			Cursor.visible = true;
			Cursor.lockState = CursorLockMode.None;
			Show(state);
			RenderPictures();
			UpdateHover();
			ReportShown(state);
		}
		catch (Exception ex)
		{
			UnityEngine.Debug.LogError("[Dory's Appliance Picker] Night shop window: " + ex);
		}
	}

	/// <summary>Opens the window; when it fails to show, this machine counts as ready.</summary>
	private void OpenOrReport()
	{
		try
		{
			Open();
		}
		catch (Exception ex)
		{
			UnityEngine.Debug.LogError("[Dory's Appliance Picker] Night shop window failed to open: " + ex);
			ReportLost("failed to show");
			HideBroken();
			try
			{
				// A half-built window is not reused: the next open builds it again.
				DestroyWindow();
			}
			catch (Exception)
			{
			}
		}
	}

	/// <summary>
	/// Hides whatever a failed or externally hidden window left behind (half-built canvas, shade, hover card) and
	/// gives back the game's cursor and input; the host already counts this machine as ready.
	/// </summary>
	private void HideBroken()
	{
		IsOpen = false;
		try
		{
			InputBlocker.NotifyClosed();
			if (_root != null)
			{
				GameObject selected = EventSystem.current?.currentSelectedGameObject;
				if (selected != null && selected.transform.IsChildOf(_root.transform))
				{
					EventSystem.current.SetSelectedGameObject(null);
				}
				_root.SetActive(value: false);
			}
			HideHover();
			Cursor.visible = _savedCursorVisible;
			Cursor.lockState = _savedCursorLock;
		}
		catch (Exception ex)
		{
			UnityEngine.Debug.LogWarning("[Dory's Appliance Picker] Night shop window cleanup failed: " + ex.Message);
		}
	}

	private void Open()
	{
		if (!IsOpen)
		{
			_savedCursorVisible = Cursor.visible;
			_savedCursorLock = Cursor.lockState;
		}
		ApplianceRegistry.EnsureCurrent();
		EnsureBuilt();
		EnsureEventSystem();
		if (!IsOpen)
		{
			_padHeld.Clear();
			_padRepeatAt.Clear();
			_padUsed = false;
		}
		IsOpen = true;
		_root.SetActive(value: true);
		_shown = null;
		FreeBuyState state = FreeBuyNet.State;
		Show(state);
		if (state != null && state.Open && !state.Done)
		{
			_nextReport = 0f;
			ReportShown(state);
		}
	}

	private void Close()
	{
		if (!IsOpen)
		{
			return;
		}
		IsOpen = false;
		InputBlocker.NotifyClosed();
		if (_root != null)
		{
			GameObject selected = EventSystem.current?.currentSelectedGameObject;
			if (selected != null && selected.transform.IsChildOf(_root.transform))
			{
				EventSystem.current.SetSelectedGameObject(null);
			}
			_root.SetActive(value: false);
		}
		HideHover();
		Cursor.visible = _savedCursorVisible;
		Cursor.lockState = _savedCursorLock;
	}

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
	}

	private void Rebuild()
	{
		string query = (_search != null) ? _search.text : "";
		DestroyWindow();
		EnsureBuilt();
		_root.SetActive(value: true);
		_search.text = query;
		_shown = null;
	}

	private void DestroyWindow()
	{
		if (_root != null)
		{
			UnityEngine.Object.Destroy(_root);
		}
		_root = null;
		_hoverBox = null;
		_hoverCell = null;
		_side.Clear();
		_cells.Clear();
		_rows.Clear();
		_pictureQueue.Clear();
		_catalogKey = null;
		_cartKey = null;
		_readyKey = null;
		_finishKey = null;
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

	// ---------------------------------------------------------------- build

	private void BuildWindow()
	{
		_builtForLocale = Localisation.CurrentLocale;
		_font = ApplianceGUI.LoadFont();
		_root = new GameObject("DorysAppliancePickerNightShopWindow", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
		UnityEngine.Object.DontDestroyOnLoad(_root);
		Canvas canvas = _root.GetComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = 32010;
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
		_title = MakeText(w, "Title", 20f, 10f, 330f, 44f, 22, TextAnchor.MiddleLeft);
		_title.color = Gold;
		_title.resizeTextForBestFit = true;
		_title.resizeTextMinSize = 14;
		_title.resizeTextMaxSize = 22;
		_search = MakeSearchField(w, 364f, 10f, 420f, 44f);
		_search.onValueChanged.AddListener(delegate
		{
			ApplyFilter(resetScroll: true);
		});
		// No close button: the window closes for everyone when everyone is ready.
		Place(Box(w, "HeaderLine", Orange), 0f, 64f, Width, 3f);
		BuildSidebar(w, SideX, 78f, SideWidth, 512f);
		_gridScroll = MakeScroll(w, "Grid", GridX, 78f, GridWidth, 512f, out _gridContent);
		_gridScroll.GetComponent<Image>().color = new Color(0.07f, 0.06f, 0.15f, 1f);
		GridLayoutGroup grid = _gridContent.gameObject.AddComponent<GridLayoutGroup>();
		grid.cellSize = new Vector2(140f, 196f);
		grid.spacing = new Vector2(8f, 8f);
		grid.padding = new RectOffset(10, 10, 10, 10);
		grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		grid.constraintCount = Columns;
		_gridContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		_gridEmpty = MakeText(w, "GridEmpty", GridX + 20f, 260f, GridWidth - 40f, 120f, 18, TextAnchor.MiddleCenter);
		_gridEmpty.color = new Color(1f, 1f, 1f, 0.7f);
		_gridEmpty.gameObject.SetActive(value: false);
		// Cart.
		Transform cart = Place(Box(w, "Cart", Dark), CartX, 78f, CartWidth, 512f).transform;
		_cartTitle = MakeText(cart, "Title", 12f, 6f, 226f, 32f, 18, TextAnchor.MiddleLeft);
		_cartTitle.color = Gold;
		_cartTitle.resizeTextForBestFit = true;
		_cartTitle.resizeTextMinSize = 12;
		_cartTitle.resizeTextMaxSize = 18;
		Text clearText;
		_clearButton = MakeButton(cart, "Clear", CartWidth - 104f, 6f, 92f, 30f, Danger, out clearText, 14);
		clearText.text = FreeBuyText.T("Empty cart");
		clearText.resizeTextForBestFit = true;
		clearText.resizeTextMinSize = 10;
		clearText.resizeTextMaxSize = 14;
		_clearButton.onClick.AddListener(delegate
		{
			FreeBuyNet.Send(FreeBuyOps.Clear);
		});
		ScrollRect cartScroll = MakeScroll(cart, "Items", 6f, 42f, CartWidth - 12f, 300f, out _cartContent);
		cartScroll.GetComponent<Image>().color = new Color(0.08f, 0.07f, 0.17f, 1f);
		VerticalLayoutGroup list = _cartContent.gameObject.AddComponent<VerticalLayoutGroup>();
		list.spacing = 4f;
		list.padding = new RectOffset(4, 4, 4, 4);
		list.childControlHeight = true;
		list.childControlWidth = true;
		list.childForceExpandHeight = false;
		list.childForceExpandWidth = true;
		_cartContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		_cartEmpty = MakeText(cart, "Empty", 20f, 110f, CartWidth - 40f, 160f, 16, TextAnchor.MiddleCenter);
		_cartEmpty.color = new Color(1f, 1f, 1f, 0.65f);
		_cartEmpty.text = FreeBuyText.T("Your cart is empty. Click + on a blueprint, click again for more copies. Need nothing tonight? Press Skip.");
		// Right column under the cart (batch 3 C1): not ready / coins / blueprint cost (red when more than the coins).
		_readyInfo = MakeText(cart, "ReadyInfo", 12f, 350f, CartWidth - 24f, 50f, 16, TextAnchor.UpperLeft);
		_readyInfo.resizeTextForBestFit = true;
		_readyInfo.resizeTextMinSize = 10;
		_readyInfo.resizeTextMaxSize = 16;
		_money = MakeText(cart, "Money", 12f, 404f, CartWidth - 24f, 30f, 17, TextAnchor.MiddleLeft);
		_money.color = Gold;
		_money.resizeTextForBestFit = true;
		_money.resizeTextMinSize = 11;
		_money.resizeTextMaxSize = 17;
		_total = MakeText(cart, "Total", 12f, 438f, CartWidth - 24f, 30f, 17, TextAnchor.MiddleLeft);
		_total.color = Gold;
		_total.resizeTextForBestFit = true;
		_total.resizeTextMinSize = 11;
		_total.resizeTextMaxSize = 17;
		// Bottom bar.
		_status = MakeText(w, "Status", 20f, 598f, 760f, 56f, 15, TextAnchor.MiddleLeft);
		_status.color = new Color(1f, 1f, 1f, 0.85f);
		_status.resizeTextForBestFit = true;
		_status.resizeTextMinSize = 10;
		_status.resizeTextMaxSize = 15;
		// No Cancel: Ready is the only way out (for everyone at once).
		_readyButton = MakeButton(w, "Ready", CartX, 604f, CartWidth, 44f, Teal, out _readyText, 19);
		_readyText.resizeTextForBestFit = true;
		_readyText.resizeTextMinSize = 11;
		_readyText.resizeTextMaxSize = 19;
		_readyBackground = _readyButton.GetComponent<Image>();
		_readyButton.onClick.AddListener(ToggleReady);
		// Host only: ends the shop for everyone now (an idle player must not hold everyone); two clicks to confirm.
		_finishButton = MakeButton(w, "FinishNow", CartX - FinishWidth - 10f, 604f, FinishWidth, 44f, Danger, out _finishText, 16);
		_finishText.resizeTextForBestFit = true;
		_finishText.resizeTextMinSize = 10;
		_finishText.resizeTextMaxSize = 16;
		_finishBackground = _finishButton.GetComponent<Image>();
		_finishButton.onClick.AddListener(ClickFinishNow);
		_finishButton.gameObject.SetActive(value: false);
		_finishKey = null;
		BuildHover();
		_root.SetActive(value: false);
	}

	private void ToggleReady()
	{
		FreeBuyState state = FreeBuyNet.State;
		if (state == null || state.Blocked)
		{
			return;
		}
		bool ready = !state.IsReady(FreeBuyNet.LocalMachine);
		// The Ready names the cart shown now: if another player's change reaches the host first, it is refused.
		_readySentStamp = ready ? state.CartStamp : 0;
		_readySentSession = state.Session;
		if (!FreeBuyNet.SetReady(ready, state.CartStamp))
		{
			_readySentStamp = 0;
			ShowMessage(FreeBuyText.T("The host doesn't run the same version of this mod."));
		}
	}

	/// <summary>
	/// The host's "Finish now": the first click asks for confirmation (and names who is not ready), a second click
	/// within FinishNowConfirm.Seconds ends the shop for everyone with the current cart.
	/// </summary>
	private void ClickFinishNow()
	{
		FreeBuyState state = FreeBuyNet.State;
		if (state == null || state.Blocked || !FreeBuyLabels.ShowFinishNow(FreeBuyNet.IsHost, state))
		{
			return;
		}
		if (!_finishConfirm.Click(state.Session, Time.unscaledTime))
		{
			ShowMessage(FreeBuyText.F(FreeBuyLabels.FinishNowConfirmNote, NotReadyNames(state), (int)FinishNowConfirm.Seconds));
			_finishKey = null;
			return;
		}
		_messageUntil = 0f;
		_finishKey = null;
		FreeBuyNet.HostFinishNow();
	}

	private static string NotReadyNames(FreeBuyState state)
	{
		List<int> waiting = state.NotReady;
		return (waiting.Count > 0) ? string.Join(", ", waiting.Select(MachineName).ToArray()) : "–";
	}

	/// <summary>Shows / hides the host's "Finish now" (the status text makes room for it) and its label.</summary>
	private void ShowFinishNow(FreeBuyState state)
	{
		bool show = FreeBuyLabels.ShowFinishNow(FreeBuyNet.IsHost, state);
		bool armed = show && _finishConfirm.Armed(state.Session, Time.unscaledTime);
		int waiting = show ? state.NotReady.Count : 0;
		string key = show + "|" + armed + "|" + waiting + "|" + state.Blocked + "|" + Localisation.CurrentLocale;
		if (key == _finishKey)
		{
			return;
		}
		_finishKey = key;
		_finishButton.gameObject.SetActive(show);
		RectTransform status = _status.rectTransform;
		status.sizeDelta = new Vector2(show ? (CartX - FinishWidth - 10f - 20f - 10f) : StatusWidth, status.sizeDelta.y);
		if (!show)
		{
			return;
		}
		_finishText.text = FreeBuyText.F(FreeBuyLabels.FinishNowButton(armed), waiting);
		_finishBackground.color = state.Blocked ? Grey : (armed ? Orange : Danger);
		_finishButton.interactable = !state.Blocked;
	}

	private void ShowMessage(string text)
	{
		_message = text;
		_messageUntil = Time.unscaledTime + 4f;
	}

	// ---------------------------------------------------------------- show the state

	private void Show(FreeBuyState state)
	{
		if (state == null || _root == null)
		{
			return;
		}
		bool fresh = _shown != state;
		_shown = state;
		if (state.Session != _focusSession)
		{
			_focusSession = state.Session;
			_focusId = 0;
			_sidebar.Reset();
			ShowFocus(scroll: false);
		}
		if (fresh)
		{
			_title.text = FreeBuyText.F(state.IsRenovation ? "Renovation shop · day {0}" : "Night shop · day {0}", state.Day);
			string catalogKey = string.Join(",", state.Catalog.Select((int id) => id.ToString()).ToArray()) + "|" + string.Join(",", state.Prices.Select((int p) => p.ToString()).ToArray()) + "|" + state.RandomPrices;
			bool rebuilt = false;
			if (catalogKey != _catalogKey)
			{
				_catalogKey = catalogKey;
				BuildCells(state);
				rebuilt = true;
			}
			string cartKey = string.Join(",", state.Cart.Select((KeyValuePair<int, int> p) => p.Key + ":" + p.Value).ToArray());
			// New cells start without badges: show the cart on them even when the cart itself did not change.
			if (rebuilt || cartKey != _cartKey)
			{
				_cartKey = cartKey;
				BuildCart(state);
				foreach (Cell cell in _cells)
				{
					int count = state.CartCount(cell.Id);
					cell.Badge.SetActive(count > 0);
					cell.BadgeText.text = "×" + count;
				}
			}
			_cartTitle.text = FreeBuyText.F("Cart · {0} blueprints", state.CartTotal);
			_clearButton.gameObject.SetActive(state.CartTotal > 0);
			_cartEmpty.gameObject.SetActive(state.CartTotal == 0);
		}
		string[] lines = FreeBuyPanel.Lines(state, MachineName, FreeBuyText.T, PriceText, null, (int id) => FreeBuyShop.DecorOf(id) != null);
		if (_money.text != lines[1])
		{
			_money.text = lines[1];
		}
		if (_total.text != lines[2])
		{
			_total.text = lines[2];
		}
		_total.color = FreeBuyPanel.OverBudget(state) ? OverBudgetRed : Gold;
		if (_readySentStamp != 0 && state.Session == _readySentSession && state.CartStamp != _readySentStamp && !state.IsReady(FreeBuyNet.LocalMachine))
		{
			// Our Ready was for an older cart (refused), or the cart changed after it (every ready is cleared).
			_readySentStamp = 0;
			ShowMessage(FreeBuyText.T(FreeBuyLabels.CartChanged(state.CartTotal == 0)));
		}
		string readyKey = string.Join(",", state.Present.Select((int m) => m.ToString()).ToArray()) + "|" + string.Join(",", state.Ready.Select((int m) => m.ToString()).ToArray()) + "|" + state.Blocked + "|" + (state.CartTotal == 0) + "|" + Localisation.CurrentLocale;
		if (fresh || readyKey != _readyKey)
		{
			_readyKey = readyKey;
			bool me = state.IsReady(FreeBuyNet.LocalMachine);
			string counts = state.ReadyCount + "/" + state.Present.Count;
			// "Skip" while the shared cart is empty, "Ready" otherwise; any cart change clears every ready anyway.
			_readyText.text = FreeBuyText.F(FreeBuyLabels.ReadyButton(state.CartTotal == 0, me), counts);
			_readyBackground.color = state.Blocked ? Grey : (me ? Lime : Teal);
			_readyButton.interactable = !state.Blocked;
		}
		if (_readyInfo.text != lines[0])
		{
			_readyInfo.text = lines[0];
		}
		ShowFinishNow(state);
		string status = (Time.unscaledTime < _messageUntil) ? _message : (state.Blocked ? FreeBuyText.T("Waiting for the game's popup / card choice…") : FreeBuyText.T(state.IsRenovation ? "Renovation night: wallpapers, floors and decorations. The letters and rolls arrive at the door when everyone is ready." : "Adding to the cart and Ready are free. The letters arrive at the door; each blueprint is then bought at its price, as usual."));
		if (ShowControllerHint)
		{
			status = status + "\n" + FreeBuyText.T("Controller: D-pad choose · A add · X remove one · Start Ready/Skip");
		}
		if (_status.text != status)
		{
			_status.text = status;
		}
	}

	private static string PriceText(int price)
	{
		return ApplianceDetails.FormatPrice(price);
	}

	/// <summary>The right column's first line: the players that are not ready (FreeBuyPanel; "–" when none).</summary>
	internal static string ReadyText(FreeBuyState state)
	{
		return FreeBuyPanel.Lines(state, MachineName, FreeBuyText.T, PriceText)[0];
	}

	private static string MachineName(int machine)
	{
		try
		{
			List<string> names = (Players.Main?.All() ?? new List<PlayerInfo>()).Where((PlayerInfo p) => p.Identifier.Value == machine).Select((PlayerInfo p) => p.Username).Where((string n) => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();
			if (names.Count > 0)
			{
				return string.Join(" & ", names.ToArray());
			}
		}
		catch (Exception)
		{
		}
		return FreeBuyText.T("Player");
	}

	private void BuildCells(FreeBuyState state)
	{
		foreach (Cell cell in _cells)
		{
			UnityEngine.Object.Destroy(cell.Root);
		}
		_cells.Clear();
		_pictureQueue.Clear();
		for (int i = 0; i < state.Catalog.Count; i++)
		{
			int id = state.Catalog[i];
			FreeBuyItem item = FreeBuyShop.Describe(id, 1f);
			if (item == null)
			{
				continue;
			}
			item.Price = (i < state.Prices.Count) ? state.Prices[i] : item.BasePrice;
			_cells.Add(MakeCell(item, state.RandomPrices));
		}
		_gridEmpty.text = FreeBuyText.T(state.Blocked ? "Waiting for the game's popup / card choice…" : "No blueprint can be bought tonight.");
		ApplyFilter(resetScroll: true);
		ShowFocus(scroll: true);
	}

	private Cell MakeCell(FreeBuyItem item, bool randomPrices)
	{
		GameObject gameObject = Box(_gridContent, "Item " + item.Id, (item.Decor != null) ? DecorCard : Blueprint);
		Button button = gameObject.AddComponent<Button>();
		ColorBlock colors = button.colors;
		colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
		colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
		button.colors = colors;
		Place(Box(gameObject.transform, "Paper", BlueprintPaper), 10f, 8f, 120f, 112f).GetComponent<Image>().raycastTarget = false;
		GameObject iconObject = new GameObject("Picture", typeof(RectTransform), typeof(RawImage));
		iconObject.transform.SetParent(gameObject.transform, worldPositionStays: false);
		Place(iconObject, 14f, 10f, 112f, 108f);
		RawImage icon = iconObject.GetComponent<RawImage>();
		icon.raycastTarget = false;
		icon.color = new Color(1f, 1f, 1f, 0f);
		Text placeholder = MakeText(gameObject.transform, "Loading", 10f, 8f, 120f, 112f, 14, TextAnchor.MiddleCenter);
		placeholder.text = "…";
		placeholder.color = Muted;
		Text name = MakeText(gameObject.transform, "Name", 4f, 122f, 132f, 40f, 15, TextAnchor.MiddleCenter);
		name.text = item.Name;
		name.resizeTextForBestFit = true;
		name.resizeTextMinSize = 10;
		name.resizeTextMaxSize = 15;
		GameObject priceTag = Place(Box(gameObject.transform, "PriceTag", new Color(0.05f, 0.04f, 0.11f, 0.85f)), 4f, 4f, 64f, 24f);
		priceTag.GetComponent<Image>().raycastTarget = false;
		Text price = MakeText(priceTag.transform, "Price", 0f, 0f, 64f, 24f, 14, TextAnchor.MiddleCenter);
		price.color = Gold;
		price.resizeTextForBestFit = true;
		price.resizeTextMinSize = 9;
		price.resizeTextMaxSize = 14;
		price.text = PriceText(item.Price) + (randomPrices ? "?" : "");
		GameObject badge = Place(Box(gameObject.transform, "CartBadge", new Color(0.05f, 0.04f, 0.11f, 0.85f)), 86f, 4f, 50f, 24f);
		badge.GetComponent<Image>().raycastTarget = false;
		Text badgeText = MakeText(badge.transform, "Count", 0f, 0f, 50f, 24f, 15, TextAnchor.MiddleCenter);
		badgeText.color = new Color(0.7f, 0.95f, 0.35f, 1f);
		badge.SetActive(value: false);
		GameObject focus = new GameObject("Focus", typeof(RectTransform));
		focus.transform.SetParent(gameObject.transform, worldPositionStays: false);
		Place(focus, 0f, 0f, 140f, CellHeight);
		foreach ((float x, float y, float w, float h) bar in new (float, float, float, float)[4]
		{
			(0f, 0f, 140f, 4f),
			(0f, CellHeight - 4f, 140f, 4f),
			(0f, 0f, 4f, CellHeight),
			(136f, 0f, 4f, CellHeight)
		})
		{
			Place(Box(focus.transform, "Edge", Gold), bar.x, bar.y, bar.w, bar.h).GetComponent<Image>().raycastTarget = false;
		}
		focus.SetActive(value: false);
		Text plusText;
		Button plus = MakeButton(gameObject.transform, "Add", 4f, 166f, 132f, 26f, Teal, out plusText, 14);
		plusText.text = FreeBuyText.T("+ Add to cart");
		plusText.resizeTextForBestFit = true;
		plusText.resizeTextMinSize = 9;
		plusText.resizeTextMaxSize = 14;
		Cell cell = new Cell
		{
			Id = item.Id,
			Item = item,
			Root = gameObject,
			Icon = icon,
			Placeholder = placeholder,
			Name = name,
			Price = price,
			Badge = badge,
			BadgeText = badgeText,
			Plus = plus,
			Focus = focus
		};
		plus.onClick.AddListener(delegate
		{
			AddToCart(cell.Id);
		});
		button.onClick.AddListener(delegate
		{
			AddToCart(cell.Id);
		});
		return cell;
	}

	private void AddToCart(int id)
	{
		FreeBuyState state = FreeBuyNet.State;
		if (state != null && (state.CartTotal >= FreeBuyCart.MaxTotal || state.CartCount(id) >= FreeBuyCart.MaxPerItem))
		{
			ShowMessage(FreeBuyText.F("The cart is full ({0} at most, {1} of each)", FreeBuyCart.MaxTotal, FreeBuyCart.MaxPerItem));
			return;
		}
		if (!FreeBuyNet.Send(FreeBuyOps.Add, id, 1))
		{
			ShowMessage(FreeBuyText.T("The host doesn't run the same version of this mod."));
		}
	}

	private void BuildCart(FreeBuyState state)
	{
		foreach (CartRow row in _rows)
		{
			UnityEngine.Object.Destroy(row.Root);
		}
		_rows.Clear();
		foreach (KeyValuePair<int, int> item in state.Cart)
		{
			_rows.Add(MakeRow(item.Key, item.Value, state));
		}
	}

	private CartRow MakeRow(int id, int count, FreeBuyState state)
	{
		GameObject gameObject = Box(_cartContent, "Row " + id, Blueprint);
		gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;
		Cell cell = _cells.FirstOrDefault((Cell c) => c.Id == id);
		string name = cell?.Item.Name ?? FreeBuyShop.Describe(id, 1f)?.Name ?? id.ToString();
		Text nameText = MakeText(gameObject.transform, "Name", 8f, 0f, 150f, 36f, 14, TextAnchor.MiddleLeft);
		nameText.text = name;
		nameText.resizeTextForBestFit = true;
		nameText.resizeTextMinSize = 9;
		nameText.resizeTextMaxSize = 14;
		Text countText = MakeText(gameObject.transform, "Count", 158f, 0f, 46f, 36f, 15, TextAnchor.MiddleCenter);
		countText.text = "×" + count;
		countText.color = Gold;
		Text minusText;
		Button minus = MakeButton(gameObject.transform, "Minus", 206f, 4f, 34f, 28f, Teal, out minusText, 16);
		minusText.text = "−";
		Text plusText;
		Button plus = MakeButton(gameObject.transform, "Plus", 243f, 4f, 34f, 28f, Teal, out plusText, 16);
		plusText.text = "+";
		Text removeText;
		Button remove = MakeButton(gameObject.transform, "Remove", 280f, 4f, 34f, 28f, Danger, out removeText, 15);
		removeText.text = "×";
		minus.onClick.AddListener(delegate
		{
			FreeBuyNet.Send(FreeBuyOps.Decrement, id);
		});
		plus.onClick.AddListener(delegate
		{
			AddToCart(id);
		});
		remove.onClick.AddListener(delegate
		{
			FreeBuyNet.Send(FreeBuyOps.Remove, id);
		});
		return new CartRow
		{
			Id = id,
			Root = gameObject,
			Name = nameText,
			Count = countText
		};
	}

	private void ApplyFilter(bool resetScroll)
	{
		if (_search == null)
		{
			return;
		}
		string query = _search.text.Trim();
		int visible = 0;
		_pictureQueue.Clear();
		foreach (Cell cell in _cells)
		{
			bool show = (query.Length == 0 || (cell.Item.Entry != null ? ApplianceRegistry.MatchesSearch(cell.Item.Entry, query) : cell.Item.Name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0)) && InSelectedCategory(cell, query);
			cell.Root.SetActive(show);
			if (show)
			{
				visible++;
				if (!cell.Rendered)
				{
					_pictureQueue.Enqueue(cell);
				}
			}
		}
		foreach (Cell cell in _cells)
		{
			if (!cell.Rendered && !cell.Root.activeSelf)
			{
				_pictureQueue.Enqueue(cell);
			}
		}
		_gridEmpty.gameObject.SetActive(visible == 0);
		if (visible == 0 && _cells.Count > 0)
		{
			_gridEmpty.text = (query.Length > 0) ? FreeBuyText.F("{0} results for \"{1}\"", 0, query) : FreeBuyText.T("No blueprint can be bought tonight.");
		}
		UpdateSidebar(query);
		if (_hoverCell != null && (_hoverCell.Root == null || !_hoverCell.Root.activeSelf))
		{
			HideHover();
		}
		if (resetScroll)
		{
			Canvas.ForceUpdateCanvases();
			_gridScroll.verticalNormalizedPosition = 1f;
		}
	}

	/// <summary>Renders blueprint pictures a few at a time (about 8 ms per frame).</summary>
	private void RenderPictures()
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		while (_pictureQueue.Count > 0 && stopwatch.ElapsedMilliseconds < 8)
		{
			Cell cell = _pictureQueue.Dequeue();
			if (cell.Rendered || cell.Root == null)
			{
				continue;
			}
			cell.Rendered = true;
			try
			{
				GameObject prefab = (cell.Item.Decor != null) ? GameData.Main?.DecoratorPrefabView?.GetPrefab(cell.Item.Decor) : cell.Item.Appliance?.Prefab;
				Texture2D picture = (prefab != null) ? PrefabSnapshot.GetApplianceSnapshot(prefab) : null;
				if (picture != null)
				{
					cell.Icon.texture = picture;
					cell.Icon.color = Color.white;
					cell.Placeholder.text = "";
				}
				else
				{
					cell.Placeholder.text = L10n.T("No preview");
				}
			}
			catch (Exception ex)
			{
				cell.Placeholder.text = L10n.T("No preview");
				UnityEngine.Debug.LogWarning("[Dory's Appliance Picker] No picture for " + cell.Item.Name + ": " + ex.Message);
			}
		}
	}

	// ---------------------------------------------------------------- controller / menu keys

	/// <summary>The controls hint is shown when a controller is connected or the menu keys were used.</summary>
	private bool ShowControllerHint
	{
		get
		{
			if (_padUsed)
			{
				return true;
			}
			try
			{
				return Input.GetJoystickNames().Any((string n) => !string.IsNullOrEmpty(n));
			}
			catch (Exception)
			{
				return false;
			}
		}
	}

	private const int PadUp = 1;

	private const int PadDown = 2;

	private const int PadLeft = 4;

	private const int PadRight = 8;

	private const int PadSelect = 16;

	private const int PadInteract = 32;

	private const int PadCancel = 64;

	private const int PadTrigger = 128;

	private static bool Down(ButtonState state)
	{
		// While the window blocks the game (InputConsumerState.Terminated) the game stores every button as Consumed,
		// so a held button reads Consumed and never Pressed: edges are found here.
		return state == ButtonState.Pressed || state == ButtonState.Held || state == ButtonState.Consumed;
	}

	internal static int PadMask(InputState state)
	{
		return (Down(state.MenuUp) ? PadUp : 0) | (Down(state.MenuDown) ? PadDown : 0) | (Down(state.MenuLeft) ? PadLeft : 0) | (Down(state.MenuRight) ? PadRight : 0) | (Down(state.MenuSelect) ? PadSelect : 0) | (Down(state.InteractAction) ? PadInteract : 0) | (Down(state.MenuCancel) ? PadCancel : 0) | (Down(state.MenuTrigger) ? PadTrigger : 0);
	}

	/// <summary>
	/// A local player's input while the window is open (InputBlocker): the game's menu actions, so controllers work
	/// with the player's own bindings. D-pad / stick (menu directions) choose a blueprint, A (menu select) adds it, X
	/// (interact) removes one copy, Start (menu, not the Esc key) toggles Ready; B (menu back) does nothing.
	/// </summary>
	internal void OnMenuInput(int player, InputState state)
	{
		if (!IsOpen || _root == null || PickerModule.ShowMenu || (_search != null && _search.isFocused))
		{
			return;
		}
		int held = PadMask(state);
		if (!_padHeld.TryGetValue(player, out var before))
		{
			// The first frame after opening: buttons already held (e.g. the grab button) do nothing.
			_padHeld[player] = held;
			return;
		}
		_padHeld[player] = held;
		int pressed = held & ~before;
		int directions = held & (PadUp | PadDown | PadLeft | PadRight);
		float now = Time.unscaledTime;
		if ((pressed & (PadUp | PadDown | PadLeft | PadRight)) != 0)
		{
			_padRepeatAt[player] = now + 0.4f;
		}
		else if (directions != 0 && _padRepeatAt.TryGetValue(player, out var at) && now >= at)
		{
			_padRepeatAt[player] = now + 0.12f;
			pressed |= directions;
		}
		if (pressed == 0)
		{
			return;
		}
		_padUsed = true;
		int dx = (((pressed & PadRight) != 0) ? 1 : 0) - (((pressed & PadLeft) != 0) ? 1 : 0);
		int dy = (((pressed & PadDown) != 0) ? 1 : 0) - (((pressed & PadUp) != 0) ? 1 : 0);
		if (dx != 0 || dy != 0)
		{
			MoveFocus(dx, dy);
		}
		else if ((pressed & PadSelect) != 0)
		{
			if (FocusedVisible())
			{
				AddToCart(_focusId);
			}
			else
			{
				MoveFocus(0, 0);
			}
		}
		else if ((pressed & PadInteract) != 0)
		{
			if (FocusedVisible())
			{
				FreeBuyNet.Send(FreeBuyOps.Decrement, _focusId);
			}
		}
		else if ((pressed & PadTrigger) != 0 && !EscapeHeld())
		{
			// The keyboard's Esc is a menu trigger too: it does nothing here (the window cannot be closed), Start toggles Ready.
			ToggleReady();
		}
		// B (menu back) does nothing: the window has no Cancel / close.
	}

	/// <summary>The keyboard's Esc is down (legacy input or the Input System): the menu trigger it causes is not Start.</summary>
	private static bool EscapeHeld()
	{
		try
		{
			UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
			if (keyboard != null && keyboard.escapeKey.isPressed)
			{
				return true;
			}
		}
		catch (Exception)
		{
		}
		return Input.GetKey(KeyCode.Escape);
	}

	private List<Cell> VisibleCells()
	{
		return _cells.Where((Cell c) => c.Root != null && c.Root.activeSelf).ToList();
	}

	private bool FocusedVisible()
	{
		return _focusId != 0 && _cells.Any((Cell c) => c.Id == _focusId && c.Root != null && c.Root.activeSelf);
	}

	/// <summary>Moves the controller's blueprint by columns / rows (0, 0: the first blueprint when none is chosen).</summary>
	private void MoveFocus(int dx, int dy)
	{
		List<Cell> visible = VisibleCells();
		if (visible.Count == 0)
		{
			return;
		}
		int index = visible.FindIndex((Cell c) => c.Id == _focusId);
		if (index < 0)
		{
			index = 0;
		}
		else
		{
			int column = index % Columns;
			int target = index + dy * Columns;
			if (dx != 0)
			{
				int newColumn = column + dx;
				if (newColumn >= 0 && newColumn < Columns)
				{
					target += dx;
				}
			}
			if (target >= 0 && target < visible.Count)
			{
				index = target;
			}
			else if (dy > 0 && index / Columns < (visible.Count - 1) / Columns)
			{
				index = visible.Count - 1;
			}
		}
		_focusId = visible[index].Id;
		ShowFocus(scroll: true);
	}

	/// <summary>Shows the gold frame on the controller's blueprint and scrolls it into view.</summary>
	private void ShowFocus(bool scroll)
	{
		int visibleIndex = -1;
		int i = 0;
		foreach (Cell cell in _cells)
		{
			bool on = cell.Id == _focusId && _focusId != 0;
			if (cell.Focus != null && cell.Focus.activeSelf != on)
			{
				cell.Focus.SetActive(on);
			}
			if (cell.Root != null && cell.Root.activeSelf)
			{
				if (on)
				{
					visibleIndex = i;
				}
				i++;
			}
		}
		if (!scroll || visibleIndex < 0 || _gridScroll == null)
		{
			return;
		}
		Canvas.ForceUpdateCanvases();
		float top = 10f + (float)(visibleIndex / Columns) * (CellHeight + CellSpacing);
		float bottom = top + CellHeight;
		float view = _gridScroll.viewport.rect.height;
		float y = _gridContent.anchoredPosition.y;
		if (top - 10f < y)
		{
			y = top - 10f;
		}
		else if (bottom + 10f > y + view)
		{
			y = bottom + 10f - view;
		}
		y = Mathf.Clamp(y, 0f, Mathf.Max(0f, _gridContent.rect.height - view));
		_gridScroll.StopMovement();
		_gridContent.anchoredPosition = new Vector2(_gridContent.anchoredPosition.x, y);
	}

	// ---------------------------------------------------------------- the picker's sidebar entry

	/// <summary>Adds the "Night shop" entry on top of the F6 picker's sidebar; it shows itself while the shop can be opened.</summary>
	/// <summary>Self-test: the sidebar entry's label.</summary>
	internal static Text SidebarLabel;

	internal static void AddSidebarEntry(RectTransform sidebar, Font font, Action closePicker)
	{
		GameObject entry = Box(sidebar, "NightShop", Orange);
		entry.AddComponent<LayoutElement>().preferredHeight = 40f;
		entry.transform.SetAsFirstSibling();
		Button button = entry.AddComponent<Button>();
		ColorBlock colors = button.colors;
		colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
		button.colors = colors;
		GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
		labelObject.transform.SetParent(entry.transform, worldPositionStays: false);
		Place(labelObject, 10f, 0f, 176f, 40f);
		Text label = labelObject.GetComponent<Text>();
		label.font = font;
		label.fontSize = 16;
		label.alignment = TextAnchor.MiddleLeft;
		label.color = Color.white;
		label.raycastTarget = false;
		label.horizontalOverflow = HorizontalWrapMode.Wrap;
		label.verticalOverflow = VerticalWrapMode.Truncate;
		label.lineSpacing = 0.9f;
		button.onClick.AddListener(delegate
		{
			closePicker?.Invoke();
			OpenFromSidebar();
		});
		SidebarHook hook = sidebar.gameObject.AddComponent<SidebarHook>();
		hook.Entry = entry;
		hook.Label = label;
		SidebarLabel = label;
		hook.Refresh();
	}

	/// <summary>Largest font size from max down to min at which the text fits on one line (wraps only below min).</summary>
	internal static void FitOneLine(Text text, int max, int min)
	{
		float width = text.rectTransform.rect.width;
		text.fontSize = max;
		while (text.fontSize > min && text.preferredWidth > width)
		{
			text.fontSize--;
		}
	}

	/// <summary>Lives on the (always active) sidebar list and shows / hides the entry.</summary>
	internal sealed class SidebarHook : MonoBehaviour
	{
		public GameObject Entry;

		public Text Label;

		private void Update()
		{
			Refresh();
		}

		public void Refresh()
		{
			if (Entry == null)
			{
				return;
			}
			bool show = CanReopen;
			if (Entry.activeSelf != show)
			{
				Entry.SetActive(show);
			}
			if (show)
			{
				FreeBuyState state = FreeBuyNet.State;
				string text = (state != null && state.Open) ? FreeBuyText.F("Night shop · {0}/{1} ready", state.ReadyCount, state.Present.Count) : FreeBuyText.T("Open the night shop");
				if (Label.text != text)
				{
					Label.text = text;
					FitOneLine(Label, 16, 11);
				}
			}
		}
	}

	// ---------------------------------------------------------------- self-test hooks

	internal GameObject RootObject => _root;

	internal IReadOnlyList<Cell> Cells => _cells;

	internal IReadOnlyList<CartRow> Rows => _rows;

	internal string ReadyLabel => (_readyText != null) ? _readyText.text : "";

	internal string ReadyInfo => (_readyInfo != null) ? _readyInfo.text : "";

	/// <summary>Font size best fit picks for the ready info (reference units). Below the max size = the text did not fit
	/// (uGUI does not wrap CJK without spaces, so a long Chinese sentence shrinks the whole block).</summary>
	internal int ReadyInfoBestFitSize()
	{
		if (_readyInfo == null)
		{
			return 0;
		}
		TextGenerationSettings settings = _readyInfo.GetGenerationSettings(_readyInfo.rectTransform.rect.size);
		settings.scaleFactor = 1f;
		TextGenerator generator = new TextGenerator();
		generator.Populate(_readyInfo.text, settings);
		return generator.fontSizeUsedForBestFit;
	}

	internal int ReadyInfoMaxSize => (_readyInfo != null) ? _readyInfo.resizeTextMaxSize : 0;

	internal string TitleText => (_title != null) ? _title.text : "";

	internal string TotalText => (_total != null) ? _total.text : "";

	internal string MoneyText => (_money != null) ? _money.text : "";

	/// <summary>The cost line is drawn red (more than the coins).</summary>
	internal bool TotalIsRed => _total != null && _total.color == OverBudgetRed;

	internal int PendingPictures => _pictureQueue.Count;

	internal void TestOpen()
	{
		Open();
	}

	internal void TestClose()
	{
		Close();
	}

	/// <summary>Self-test: hides the window's canvas as something else might (an unexpected close).</summary>
	internal void TestHideUnexpectedly()
	{
		_root?.SetActive(value: false);
	}

	internal bool HasCloseControls => _root != null && (_root.transform.Find("Window/Close") != null || _root.transform.Find("Window/Cancel") != null);

	internal Button FinishButton => _finishButton;

	internal bool FinishShown => _finishButton != null && _finishButton.gameObject.activeInHierarchy;

	internal string FinishLabel => (_finishText != null) ? _finishText.text : "";

	/// <summary>Self-test: a pointer click on "Finish now" through the EventSystem (as the mouse delivers it: Button.OnPointerClick).</summary>
	internal bool TestPointerClickFinish()
	{
		if (_finishButton == null || !_finishButton.gameObject.activeInHierarchy || EventSystem.current == null)
		{
			return false;
		}
		PointerEventData data = new PointerEventData(EventSystem.current)
		{
			button = PointerEventData.InputButton.Left,
			position = RectTransformUtility.WorldToScreenPoint(null, _finishButton.transform.position)
		};
		return ExecuteEvents.Execute(_finishButton.gameObject, data, ExecuteEvents.pointerClickHandler);
	}

	internal void TestToggleReady()
	{
		ToggleReady();
	}

	internal void TestSearch(string text)
	{
		_search.text = text;
		ApplyFilter(resetScroll: true);
	}

	/// <summary>Clicks a cell's "+" (as a player would).</summary>
	internal void TestClickAdd(int id)
	{
		_cells.FirstOrDefault((Cell c) => c.Id == id)?.Plus.onClick.Invoke();
	}

	internal void TestRenderPictures()
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		while (_pictureQueue.Count > 0 && stopwatch.ElapsedMilliseconds < 4000)
		{
			RenderPictures();
		}
	}

	internal int FocusId => _focusId;

	internal bool ControllerHintShown => _status != null && _status.text.Contains("\n");

	internal string StatusText => (_status != null) ? _status.text : "";

	/// <summary>Self-test: the grid is rebuilt (as after a catalog / price change) while the cart stays the same.</summary>
	internal void TestRebuildCells()
	{
		_catalogKey = null;
		_shown = null;
		Show(FreeBuyNet.State);
	}

	internal Text StatusTextComponent => _status;

	/// <summary>Self-test: as if this machine had said Ready to the cart with <paramref name="stamp" />.</summary>
	internal void TestPretendReadySent(int stamp)
	{
		_readySentStamp = stamp;
		_readySentSession = FreeBuyNet.State?.Session ?? 0;
	}

	internal void TestClearMessage()
	{
		_messageUntil = 0f;
	}

	internal float GridScrollY => (_gridContent != null) ? _gridContent.anchoredPosition.y : 0f;

	internal void TestRefresh()
	{
		_shown = null;
		Show(FreeBuyNet.State);
	}

	// ---------------------------------------------------------------- UI helpers (same look as ApplianceGUI)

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
		colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.8f);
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
		Text placeholder = MakeText(gameObject.transform, "Placeholder", 14f, 0f, width - 28f, height, 17, TextAnchor.MiddleLeft);
		placeholder.text = FreeBuyText.T("Search blueprints…");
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
