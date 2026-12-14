using PlateUpQoL.Picker.Net;
using UnityEngine;
using UnityEngine.UI;

namespace PlateUpQoL.Picker;

/// <summary>
/// The starting loadout's two modes in the window:
/// <list type="bullet">
/// <item>Header, top right (Starting loadout category only): "Original furniture: On / Off", the host's switch for the
/// game's own starting furniture. The search box moves left to make room for it.</item>
/// <item>Every appliance card in the Starting loadout category: "Blueprint mode: On / Off" over the bottom of the
/// picture (On: arrives as a free blueprint letter at the door; Off: placed in the restaurant as ready furniture).
/// Wallpapers and floors always arrive as rolls at the door, so their cards have no switch.</item>
/// </list>
/// </summary>
public partial class ApplianceGUI
{
	private static readonly Color ModeOn = new Color(1f, 0.82f, 0.25f, 1f);

	private static readonly Color ModeOnText = new Color(0.08f, 0.07f, 0.16f, 1f);

	private static readonly Color ModeOff = new Color(0.05f, 0.04f, 0.11f, 0.85f);

	/// <summary>"Original furniture: Off": a muted button that still reads as one on the dark header.</summary>
	private static readonly Color HeaderOff = new Color(0.34f, 0.31f, 0.46f, 1f);

	private const float LoadoutSearchX = 232f;

	private const float LoadoutSearchWidth = 444f;

	private Button _originalButton;

	private Image _originalBackground;

	private Text _originalText;

	private RectTransform _searchRect;

	private void BuildLoadoutHeader(Transform window)
	{
		_searchRect = _search.GetComponent<RectTransform>();
		_originalButton = MakeButton(window, "OriginalFurniture", Width - 472f, 10f, 220f, 44f, Lime, out _originalText, 16);
		_originalBackground = _originalButton.GetComponent<Image>();
		_originalText.resizeTextForBestFit = true;
		_originalText.resizeTextMinSize = 11;
		_originalText.resizeTextMaxSize = 16;
		_originalButton.onClick.AddListener(OriginalFurnitureClicked);
		_originalButton.gameObject.SetActive(value: false);
	}

	/// <summary>Shows the switch (and its state) in the Starting loadout category; called with the clear button.</summary>
	private void UpdateLoadoutHeader()
	{
		if (_originalButton == null)
		{
			return;
		}
		bool show = _selected == PickerCategories.StartLoadout && _query.Length == 0;
		if (_originalButton.gameObject.activeSelf != show)
		{
			_originalButton.gameObject.SetActive(show);
			_searchRect.anchoredPosition = new Vector2(show ? LoadoutSearchX : ((Width - 520f) / 2f), _searchRect.anchoredPosition.y);
			_searchRect.sizeDelta = new Vector2(show ? LoadoutSearchWidth : 520f, _searchRect.sizeDelta.y);
			foreach (Text child in _searchRect.GetComponentsInChildren<Text>(includeInactive: true))
			{
				RectTransform childRect = child.rectTransform;
				childRect.sizeDelta = new Vector2(_searchRect.sizeDelta.x - 28f, childRect.sizeDelta.y);
			}
		}
		if (!show)
		{
			return;
		}
		bool on = StartingLoadout.OriginalFurniture;
		string label = on ? LoadoutText.T("Original furniture: On") : LoadoutText.T("Original furniture: Off");
		if (_originalText.text != label)
		{
			_originalText.text = label;
			_originalBackground.color = on ? Lime : HeaderOff;
		}
	}

	/// <summary>The host refused a change (it runs an older version of the mod): the loadout shown is the host's again.</summary>
	private void OnLoadoutRefused(string op)
	{
		_loadoutDirty = true;
		ShowStatus(LoadoutStatusForRefused(op));
	}

	internal static string LoadoutStatusForRefused(string op)
	{
		if (op == Logic.PickerRequest.OpLoadoutBlueprint || op == Logic.PickerRequest.OpLoadoutOriginal)
		{
			return LoadoutText.T("The host runs an older version of this mod without this setting, so nothing changed.");
		}
		return LoadoutText.T("The host refused the change to the starting loadout.");
	}

	private void OriginalFurnitureClicked()
	{
		bool on = !StartingLoadout.OriginalFurniture;
		if (StartingLoadout.SetOriginalFurniture(on) == StartingLoadout.Outcome.NoChannel)
		{
			ShowStatus(L10n.T("The host doesn't run the same version of this mod, so you can't change the starting loadout in this game."));
		}
		else
		{
			ShowStatus(on ? LoadoutText.T("New runs get the game's own starting furniture") : LoadoutText.T("New runs start without the game's own furniture (HQ storage items and what the dish needs still arrive)"));
		}
		UpdateLoadoutHeader();
	}

	private void BuildBlueprintToggle(Card card)
	{
		if (card.Entry.IsDecor)
		{
			return;
		}
		Text text;
		Button button = MakeButton(card.Root.transform, "BlueprintMode", 4f, 100f, 130f, 22f, ModeOff, out text, 12);
		text.resizeTextForBestFit = true;
		text.resizeTextMinSize = 9;
		text.resizeTextMaxSize = 12;
		card.BlueprintButton = button;
		card.BlueprintText = text;
		button.onClick.AddListener(delegate
		{
			BlueprintModeClicked(card);
		});
		button.gameObject.SetActive(value: false);
	}

	private void UpdateBlueprintToggle(Card card, bool editing)
	{
		if (card.BlueprintButton == null)
		{
			return;
		}
		card.BlueprintButton.gameObject.SetActive(editing);
		if (!editing)
		{
			return;
		}
		bool on = StartingLoadout.IsBlueprint(card.Entry.Id);
		card.BlueprintText.text = on ? LoadoutText.T("Blueprint mode: On") : LoadoutText.T("Blueprint mode: Off");
		card.BlueprintText.color = on ? ModeOnText : Color.white;
		card.BlueprintButton.GetComponent<Image>().color = on ? ModeOn : ModeOff;
	}

	private void BlueprintModeClicked(Card card)
	{
		bool on = !StartingLoadout.IsBlueprint(card.Entry.Id);
		string name = ApplianceRegistry.GetDisplayName(card.Entry);
		switch (StartingLoadout.SetBlueprint(card.Entry.Id, on))
		{
		case StartingLoadout.Outcome.NoChannel:
			ShowStatus(L10n.T("The host doesn't run the same version of this mod, so you can't change the starting loadout in this game."));
			break;
		case StartingLoadout.Outcome.Done:
			ShowStatus(on ? LoadoutText.F("{0}: arrives as a free blueprint at the door", name) : LoadoutText.F("{0}: placed in the restaurant, ready to use", name));
			break;
		}
		ApplyLoadoutChange();
	}

	// ---------------------------------------------------------------- self-test hooks

	internal Button OriginalFurnitureButton => _originalButton;

	internal string OriginalFurnitureLabel => (_originalText == null) ? "" : _originalText.text;

	internal Rect SearchRect => (_searchRect == null) ? default(Rect) : new Rect(_searchRect.anchoredPosition.x, -_searchRect.anchoredPosition.y, _searchRect.sizeDelta.x, _searchRect.sizeDelta.y);

	internal Rect OriginalFurnitureRect
	{
		get
		{
			if (_originalButton == null)
			{
				return default(Rect);
			}
			RectTransform rect = _originalButton.GetComponent<RectTransform>();
			return new Rect(rect.anchoredPosition.x, -rect.anchoredPosition.y, rect.sizeDelta.x, rect.sizeDelta.y);
		}
	}

	internal Rect ClearButtonRect
	{
		get
		{
			RectTransform rect = _clearButton.GetComponent<RectTransform>();
			return new Rect(rect.anchoredPosition.x, -rect.anchoredPosition.y, rect.sizeDelta.x, rect.sizeDelta.y);
		}
	}

	internal void TestUpdateLoadoutHeader()
	{
		UpdateLoadoutHeader();
	}
}
