using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Conveyors.Ecs;
using PlateUpQoL.Conveyors.Logic;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Core.UI;
using UnityEngine;
using UnityEngine.UI;

namespace PlateUpQoL.Conveyors.UI;

/// <summary>
/// Filter grid of a smart grabber (design §2 B1, conveyors.md §3.2): item picture + name per cell, search, "show all" / "this run",
/// "clear filter", cancel. Opened directly for a smart grabber (a click sends the change), or from the corner bubble of a smart
/// corner (a click hands the choice back to the bubble, which sends sides + filter at once).
/// </summary>
public sealed class FilterGridWindow : QolWindow
{
	public const float W = 980f;

	public const float H = 600f;

	private const float CellW = 104f;

	private const float CellH = 126f;

	private sealed class Cell
	{
		public FilterEntry Entry;

		public string Name;

		public string Resource;

		public GameObject Go;

		public Image Back;
	}

	private readonly List<Cell> _cells = new List<Cell>();

	private int _x;

	private int _z;

	private ConveyorState _state;

	/// <summary>Bubble mode: the choice goes back (entry, or null = clear); null = direct mode.</summary>
	private Action<FilterEntry?> _pick;

	private bool _showAll;

	private bool _busy;

	private Text _title;

	private Text _current;

	private Text _status;

	private Text _toggleLabel;

	private InputField _search;

	private RectTransform _content;

	private ScrollRect _scroll;

	public override string Id => "conveyor-filter";

	public override float Width => W;

	public override float Height => H;

	/// <summary>Self-test access.</summary>
	internal int CellCount => _cells.Count;

	internal int VisibleCount => _cells.Count(c => c.Go != null && c.Go.activeSelf);

	internal bool ShowingAll => _showAll;

	/// <summary>Pick mode (opened from the smart corner's bubble): the choice goes back to the bubble.</summary>
	internal bool Picking => _pick != null;

	/// <summary>Self-test: presses the window's own button ("Clear" / "Cancel"), as a click would.</summary>
	internal bool PressButton(string name)
	{
		Button b = RootObject != null ? RootObject.GetComponentsInChildren<Button>(true).FirstOrDefault(x => x.name == name) : null;
		if (b == null)
		{
			return false;
		}
		b.onClick.Invoke();
		return true;
	}

	internal string StatusText => _status != null ? _status.text : "";

	internal IReadOnlyList<FilterEntry> Entries => _cells.Select(c => c.Entry).ToList();

	internal string NameOfCell(int i) => i >= 0 && i < _cells.Count ? _cells[i].Name : null;

	public void ShowDirect(int x, int z, ConveyorState state)
	{
		Show(x, z, state, null);
	}

	public void ShowPick(int x, int z, ConveyorState state, Action<FilterEntry?> pick)
	{
		Show(x, z, state, pick);
	}

	private void Show(int x, int z, ConveyorState state, Action<FilterEntry?> pick)
	{
		_x = x;
		_z = z;
		_state = state ?? new ConveyorState { Smart = true, Truncated = true };
		_pick = pick;
		_busy = false;
		_showAll = !ConveyorsSettings.RelevantOnlyOn || _state.Truncated || _state.Relevant.Count == 0;
		Open();
	}

	protected override void Build()
	{
		Transform p = Panel;
		_title = QolUi.Label(p, "Title", 24f, 12f, 560f, 34f, 24, TextAnchor.MiddleLeft);
		_current = QolUi.Label(p, "Current", 600f, 12f, W - 624f, 34f, 16, TextAnchor.MiddleRight);
		_current.color = QolUi.Muted;
		_search = QolUi.MakeSearchField(p, 24f, 56f, 440f, 40f, T("conv.grid.search"));
		_search.onValueChanged.AddListener(_ => ApplySearch());
		QolUi.MakeButton(p, "ShowAll", 480f, 56f, 220f, 40f, QolUi.Button, out _toggleLabel, 17, () =>
		{
			_showAll = !_showAll;
			Fill();
		});
		_scroll = QolUi.MakeScroll(p, "Grid", 24f, 108f, W - 48f, H - 108f - 76f, out _content);
		GridLayoutGroup grid = _content.gameObject.AddComponent<GridLayoutGroup>();
		grid.cellSize = new Vector2(CellW, CellH);
		grid.spacing = new Vector2(8f, 8f);
		grid.padding = new RectOffset(4, 4, 4, 4);
		grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
		grid.childAlignment = TextAnchor.UpperLeft;
		_content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
		_status = QolUi.Label(p, "Status", 250f, H - 60f, W - 500f, 44f, 15, TextAnchor.MiddleCenter);
		_status.color = QolUi.Muted;
		QolUi.MakeButton(p, "Clear", 24f, H - 60f, 210f, 44f, QolUi.Danger, out Text clear, 18, () => Choose(null));
		clear.text = T("conv.grid.clear");
		QolUi.MakeButton(p, "Cancel", W - 234f, H - 60f, 210f, 44f, QolUi.Button, out Text cancel, 18, Close);
		cancel.text = T("conv.grid.cancel");
	}

	protected override void OnShown()
	{
		_title.text = T("conv.grid.title");
		if (_search != null)
		{
			_search.SetTextWithoutNotify("");
		}
		Fill();
	}

	protected override void OnHidden()
	{
		ConveyorUi.ClearIconQueue();
		_pick = null;
	}

	protected override void OnDestroyed()
	{
		_cells.Clear();
		_content = null;
	}

	public override void Tick()
	{
		ConveyorUi.RenderIcons();
	}

	private void Fill()
	{
		if (_content == null)
		{
			return;
		}
		ConveyorUi.ClearIconQueue();
		foreach (Cell c in _cells)
		{
			if (c.Go != null)
			{
				UnityEngine.Object.Destroy(c.Go);
			}
		}
		_cells.Clear();
		List<FilterEntry> entries;
		if (_showAll)
		{
			entries = ConveyorCatalog.All();
		}
		else
		{
			entries = new List<FilterEntry>(_state.Relevant);
		}
		List<(FilterEntry e, string name, string resource)> named = entries.Select(e =>
		{
			(string name, string resource) n = ConveyorCatalog.NameOf(e.Id);
			return (e, n.name, n.resource);
		}).ToList();
		if (_showAll)
		{
			named = named.OrderBy(t => t.name, StringComparer.CurrentCultureIgnoreCase).ToList();
		}
		int current = FilterCatalogRules.IndexOfFilter(named.Select(t => t.e).ToList(), _state.Filter, _state.FilterComps);
		for (int i = 0; i < named.Count; i++)
		{
			_cells.Add(MakeCell(named[i].e, named[i].name, named[i].resource, i == current));
		}
		_toggleLabel.text = _showAll ? T("conv.grid.showRelevant") : T("conv.grid.showAll");
		string currentName = _state.Filter == 0 ? T("conv.grid.none") : ConveyorCatalog.NameOf(_state.Filter).name;
		_current.text = QolText.F("conv.grid.current", currentName);
		_status.text = _showAll && _state.Truncated && ConveyorsSettings.RelevantOnlyOn ? T("conv.grid.truncated") : "";
		if (_scroll != null)
		{
			_scroll.verticalNormalizedPosition = 1f;
		}
		ApplySearch();
	}

	private Cell MakeCell(FilterEntry entry, string name, string resource, bool selected)
	{
		Cell cell = new Cell { Entry = entry, Name = name, Resource = resource };
		GameObject go = QolUi.Box(_content, "Cell", selected ? QolUi.Accent : QolUi.Button);
		cell.Go = go;
		cell.Back = go.GetComponent<Image>();
		RawImage pic = ConveyorUi.Picture(go.transform, 14f, 6f, 76f);
		Text label = QolUi.Label(go.transform, "Name", 3f, 84f, CellW - 6f, 38f, 13, TextAnchor.UpperCenter);
		label.text = name;
		if (selected)
		{
			label.color = new Color(0.08f, 0.07f, 0.16f, 1f);
		}
		ConveyorClick click = go.AddComponent<ConveyorClick>();
		click.Clicked = b =>
		{
			if (b == UnityEngine.EventSystems.PointerEventData.InputButton.Left)
			{
				Choose(entry);
			}
		};
		ConveyorUi.QueueIcon(pic, entry);
		return cell;
	}

	private void ApplySearch()
	{
		string q = _search != null ? _search.text : "";
		int shown = 0;
		foreach (Cell c in _cells)
		{
			bool on = FilterCatalogRules.Matches(q, c.Name, c.Resource);
			if (c.Go != null && c.Go.activeSelf != on)
			{
				c.Go.SetActive(on);
			}
			if (on)
			{
				shown++;
			}
		}
		if (_status != null && shown == 0)
		{
			_status.text = T("conv.grid.empty");
		}
		else if (_status != null && _status.text == T("conv.grid.empty"))
		{
			_status.text = "";
		}
	}

	/// <summary>A cell (or null = clear). Bubble mode hands it back; direct mode sends it and closes on the host's ok.</summary>
	internal void Choose(FilterEntry? entry)
	{
		if (_busy)
		{
			return;
		}
		if (_pick != null)
		{
			Action<FilterEntry?> pick = _pick;
			_pick = null;
			Close();
			pick(entry);
			return;
		}
		ConveyorSet set = new ConveyorSet
		{
			X = _x,
			Z = _z,
			HasFilter = true,
			Filter = entry?.Id ?? 0,
			FilterComps = entry.HasValue ? entry.Value.Comps : new int[0]
		};
		_busy = true;
		_status.text = "…";
		ConveyorUi.Send(set, error =>
		{
			_busy = false;
			if (error == null)
			{
				Close();
			}
			else if (_status != null)
			{
				_status.text = error;
			}
		});
	}
}
