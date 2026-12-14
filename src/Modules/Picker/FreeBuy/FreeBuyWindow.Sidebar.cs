using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Picker.Logic;
using KitchenData;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PlateUpQoL.Picker.FreeBuy;

/// <summary>
/// The night shop's category sidebar (the F6 picker's categories, <see cref="ShopSidebar" />) and the hover card: the
/// pointer resting on a blueprint shows the game's appliance info (as the F6 picker's hover card, ApplianceDetails)
/// with tonight's letter price.
/// </summary>
public partial class FreeBuyWindow
{
	internal sealed class SideItem
	{
		public string Key;

		public string Label;

		public int Count;

		public Button Button;

		public Image Background;

		public Text Text;
	}

	private const float HoverWidth = 340f;

	private readonly List<SideItem> _side = new List<SideItem>();

	private readonly ShopSidebar _sidebar = new ShopSidebar();

	private ScrollRect _sideScroll;

	private RectTransform _sideContent;

	private RectTransform _hoverBox;

	private TextMeshProUGUI _hoverTmp;

	private Text _hoverText;

	private Cell _hoverCell;

	/// <summary>Self-test: a fixed pointer position instead of the mouse (null: the real mouse).</summary>
	internal Vector2? TestPointer;

	private void BuildSidebar(Transform parent, float x, float y, float width, float height)
	{
		_side.Clear();
		_sideScroll = MakeScroll(parent, "Sidebar", x, y, width, height, out _sideContent);
		_sideScroll.GetComponent<Image>().color = Dark;
		VerticalLayoutGroup list = _sideContent.gameObject.AddComponent<VerticalLayoutGroup>();
		list.spacing = 4f;
		list.padding = new RectOffset(4, 4, 4, 4);
		list.childControlHeight = true;
		list.childControlWidth = true;
		list.childForceExpandHeight = false;
		list.childForceExpandWidth = true;
		_sideContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		AddSideItem(PickerCategories.All, width);
		AddSideItem(PickerCategories.Favourites, width);
		foreach (SidebarCategory category in PickerCategories.Build(includeAllAndFavourites: false))
		{
			AddSideItem(category.Key, width);
		}
		// Renovation shop (batch 3 E1): wallpapers and floors (hidden while empty, i.e. on every other night).
		AddSideItem(FreeBuyShop.WallpaperCategory, width);
		AddSideItem(FreeBuyShop.FloorCategory, width);
	}

	private void AddSideItem(string key, float width)
	{
		GameObject gameObject = Box(_sideContent, "Category " + key, Blueprint);
		gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;
		Button button = gameObject.AddComponent<Button>();
		ColorBlock colors = button.colors;
		colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
		button.colors = colors;
		Text text = MakeText(gameObject.transform, "Label", 8f, 0f, width - 24f, 32f, 15, TextAnchor.MiddleLeft);
		text.resizeTextForBestFit = true;
		text.resizeTextMinSize = 10;
		text.resizeTextMaxSize = 15;
		SideItem item = new SideItem
		{
			Key = key,
			Label = PickerCategories.Label(key),
			Button = button,
			Background = gameObject.GetComponent<Image>(),
			Text = text
		};
		// Always clickable: while searching, a category click clears the search and opens the category.
		button.onClick.AddListener(delegate
		{
			SelectCategory(item.Key);
		});
		_side.Add(item);
	}

	private void SelectCategory(string key)
	{
		string query = (_search != null) ? _search.text : "";
		if (_sidebar.Click(key, query))
		{
			// Clearing the text runs ApplyFilter (onValueChanged) with the new category.
			_search.text = "";
		}
		ApplyFilter(resetScroll: true);
	}

	private bool InSelectedCategory(Cell cell, string query)
	{
		_sidebar.QueryChanged(query);
		return _sidebar.Shows(cell.Item.CategoryKey, ApplianceRegistry.IsFavourite(cell.Id), query);
	}

	private static bool InCategory(Cell cell, string key)
	{
		if (key == PickerCategories.All)
		{
			return true;
		}
		if (key == PickerCategories.Favourites)
		{
			return ApplianceRegistry.IsFavourite(cell.Id);
		}
		return cell.Item.CategoryKey == key;
	}

	private void UpdateSidebar(string query)
	{
		_sidebar.QueryChanged(query);
		foreach (SideItem item in _side)
		{
			item.Count = _cells.Count((Cell c) => InCategory(c, item.Key));
			string text = item.Label + " (" + item.Count + ")";
			if (item.Text.text != text)
			{
				item.Text.text = text;
			}
			item.Background.color = _sidebar.Highlighted(item.Key, query) ? Lime : Blueprint;
			item.Text.color = _sidebar.Muted(item.Key, query) ? Muted : Color.white;
			bool show = item.Key == PickerCategories.All || item.Count > 0;
			if (item.Button.gameObject.activeSelf != show)
			{
				item.Button.gameObject.SetActive(show);
			}
		}
	}

	// ---------------------------------------------------------------- hover card

	private void BuildHover()
	{
		GameObject box = Box(_root.transform, "HoverCard", new Color(0.04f, 0.03f, 0.09f, 1f));
		box.GetComponent<Image>().raycastTarget = false;
		_hoverBox = box.GetComponent<RectTransform>();
		_hoverBox.anchorMin = _hoverBox.anchorMax = new Vector2(0.5f, 0.5f);
		_hoverBox.pivot = new Vector2(0f, 1f);
		_hoverBox.sizeDelta = new Vector2(HoverWidth + 28f, 100f);
		RectTransform edge = Box(box.transform, "Edge", Orange).GetComponent<RectTransform>();
		edge.anchorMin = new Vector2(0f, 0f);
		edge.anchorMax = new Vector2(0f, 1f);
		edge.pivot = new Vector2(0f, 0.5f);
		edge.offsetMin = Vector2.zero;
		edge.offsetMax = new Vector2(4f, 0f);
		edge.GetComponent<Image>().raycastTarget = false;
		_hoverTmp = null;
		_hoverText = null;
		TMP_FontAsset gameFont = GameFont();
		if (gameFont != null)
		{
			try
			{
				GameObject textObject = new GameObject("Text", typeof(RectTransform));
				textObject.transform.SetParent(box.transform, worldPositionStays: false);
				Place(textObject, 16f, 12f, HoverWidth, 80f);
				_hoverTmp = textObject.AddComponent<TextMeshProUGUI>();
				_hoverTmp.font = gameFont;
				_hoverTmp.fontSize = 16f;
				_hoverTmp.color = Color.white;
				_hoverTmp.richText = true;
				_hoverTmp.enableWordWrapping = true;
				_hoverTmp.raycastTarget = false;
				_hoverTmp.alignment = TextAlignmentOptions.TopLeft;
			}
			catch (Exception ex)
			{
				UnityEngine.Debug.LogWarning("[Dory's Appliance Picker] Night shop hover card: TextMeshPro unavailable, plain text: " + ex.Message);
				_hoverTmp = null;
			}
		}
		if (_hoverTmp == null)
		{
			_hoverText = MakeText(box.transform, "Text", 16f, 12f, HoverWidth, 80f, 16, TextAnchor.UpperLeft);
			_hoverText.supportRichText = true;
			_hoverText.verticalOverflow = VerticalWrapMode.Overflow;
		}
		box.SetActive(value: false);
	}

	/// <summary>The game's own TextMeshPro font (with the per-language fallback), so icons render like in the game.</summary>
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

	/// <summary>The pointer in screen pixels: the Input System mouse (what the game reads), else the legacy mouse.</summary>
	private Vector2 PointerPosition()
	{
		if (TestPointer.HasValue)
		{
			return TestPointer.Value;
		}
		try
		{
			UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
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

	/// <summary>Every frame while open: the blueprint under the pointer (inside the grid's view) shows its hover card.</summary>
	private void UpdateHover()
	{
		if (_hoverBox == null || _gridScroll == null)
		{
			return;
		}
		Vector2 pointer = PointerPosition();
		Cell over = null;
		if (RectTransformUtility.RectangleContainsScreenPoint(_gridScroll.viewport, pointer, null))
		{
			foreach (Cell cell in _cells)
			{
				if (cell.Root != null && cell.Root.activeSelf && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)cell.Root.transform, pointer, null))
				{
					over = cell;
					break;
				}
			}
		}
		if (over == null)
		{
			HideHover();
			return;
		}
		if (over != _hoverCell)
		{
			ShowHover(over);
		}
		PlaceHover(pointer);
	}

	/// <summary>Hover card rows: the game's appliance info (ApplianceDetails, as in F6) with tonight's letter price.</summary>
	internal static List<DetailRow> HoverRows(FreeBuyItem item, bool randomPrices)
	{
		List<DetailRow> rows;
		if (item.Decor != null)
		{
			// A wallpaper / floor roll (renovation shop): name and what it covers.
			rows = new List<DetailRow>
			{
				DetailRow.Of(DetailKind.Title, item.Name),
				DetailRow.Of(DetailKind.Description, L10n.T((item.Decor.Type == LayoutMaterialType.Floor) ? "Floor covering for a whole room." : "Wallpaper for a whole room."))
			};
		}
		else if (item.Entry != null)
		{
			rows = ApplianceDetails.GetRows(item.Entry, originalPrice: false).Where((DetailRow r) => r.Kind != DetailKind.Price).ToList();
		}
		else
		{
			rows = new List<DetailRow>
			{
				DetailRow.Of(DetailKind.Title, item.Name),
				DetailRow.Of(DetailKind.Description, item.Appliance?.Description ?? "")
			};
		}
		rows.Add(DetailRow.Of(DetailKind.Price, L10n.F("Price: {0}", PriceText(item.Price) + (randomPrices ? "?" : ""))));
		return rows;
	}

	private void ShowHover(Cell cell)
	{
		_hoverCell = cell;
		List<DetailRow> rows = HoverRows(cell.Item, _shown?.RandomPrices ?? false);
		if (_hoverTmp != null)
		{
			string text = RichText.Compose(rows, textMeshPro: true, L10n.IsChinese);
			_hoverTmp.text = text;
			float height = _hoverTmp.GetPreferredValues(text, HoverWidth, 0f).y;
			_hoverTmp.rectTransform.sizeDelta = new Vector2(HoverWidth, height);
			_hoverBox.sizeDelta = new Vector2(HoverWidth + 28f, height + 24f);
		}
		else
		{
			string text = RichText.Compose(rows, textMeshPro: false, L10n.IsChinese);
			_hoverText.text = text;
			float height = _hoverText.preferredHeight;
			_hoverText.rectTransform.sizeDelta = new Vector2(HoverWidth, height);
			_hoverBox.sizeDelta = new Vector2(HoverWidth + 28f, height + 24f);
		}
		_hoverBox.gameObject.SetActive(value: true);
		_hoverBox.SetAsLastSibling();
	}

	private void HideHover()
	{
		_hoverCell = null;
		if (_hoverBox != null && _hoverBox.gameObject.activeSelf)
		{
			_hoverBox.gameObject.SetActive(value: false);
		}
	}

	/// <summary>Puts the hover card next to the pointer, kept inside the screen.</summary>
	private void PlaceHover(Vector2 screenPoint)
	{
		RectTransform canvasRect = _root.GetComponent<RectTransform>();
		if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPoint, null, out var local))
		{
			return;
		}
		Rect area = canvasRect.rect;
		Vector2 size = _hoverBox.sizeDelta;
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
		_hoverBox.anchoredPosition = new Vector2(x, y);
	}

	// ---------------------------------------------------------------- self-test hooks

	internal IReadOnlyList<SideItem> SideItems => _side;

	internal string SelectedCategory => _sidebar.Selected;

	internal string SearchText => (_search != null) ? _search.text : "";

	internal void TestSelectCategory(string key)
	{
		_side.FirstOrDefault((SideItem i) => i.Key == key)?.Button.onClick.Invoke();
	}

	internal string HoverText => (_hoverBox == null || !_hoverBox.gameObject.activeSelf) ? "" : ((_hoverTmp != null) ? _hoverTmp.text : _hoverText.text);

	internal int HoverId => _hoverCell?.Id ?? 0;

	internal bool HoverUsesTextMeshPro => _hoverTmp != null;

	/// <summary>Screen point (pixels) of a cell's centre, for a simulated mouse.</summary>
	internal Vector2 CellScreenCentre(int id)
	{
		Cell cell = _cells.FirstOrDefault((Cell c) => c.Id == id);
		if (cell == null || cell.Root == null)
		{
			return Vector2.zero;
		}
		Vector3[] corners = new Vector3[4];
		((RectTransform)cell.Root.transform).GetWorldCorners(corners);
		return RectTransformUtility.WorldToScreenPoint(null, (corners[0] + corners[2]) / 2f);
	}

	/// <summary>Self-test: the hover card as the next frame shows it for the current pointer.</summary>
	internal void TestUpdateHover()
	{
		UpdateHover();
	}
}
