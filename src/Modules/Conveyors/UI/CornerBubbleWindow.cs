using System;
using PlateUpQoL.Conveyors.Ecs;
using PlateUpQoL.Conveyors.Logic;
using PlateUpQoL.Core.L10n;
using PlateUpQoL.Core.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PlateUpQoL.Conveyors.UI;

/// <summary>
/// Corner bubble (design §2 B2, conveyors.md §3.4): four squares around the conveyor's picture, placed next to the conveyor on screen
/// (up = world +Z: the camera has no yaw). Left click: gray / red → blue (output), blue → gray; right click: gray / blue → red
/// (input), red → gray; red = triangle pointing at the centre, blue = pointing outwards. OK only with exactly one red and one blue.
/// The smart corner also gets a big filter square under it ("?" = none; click = the filter grid, right click = clear); OK then
/// sends sides and filter at once.
/// </summary>
public sealed class CornerBubbleWindow : QolWindow
{
	private const float Cell = 62f;

	private const float Gap = 8f;

	private const float PanelW = 300f;

	private int _x;

	private int _z;

	private ConveyorState _state;

	private BubbleState _bubble;

	private bool _filterChanged;

	private FilterEntry? _filter;

	private bool _busy;

	private readonly Image[] _squares = new Image[4];

	private readonly Text[] _glyphs = new Text[4];

	private Text _title;

	private Text _hint;

	private Text _status;

	private Button _ok;

	private Text _okLabel;

	private GameObject _filterBox;

	private RawImage _filterPicture;

	private Text _filterMark;

	private Text _filterLabel;

	private bool _builtSmart;

	public override string Id => "conveyor-corner";

	public override float Width => PanelW;

	public override float Height => _state != null && _state.Smart ? 464f : 370f;

	/// <summary>Self-test access.</summary>
	internal BubbleState State => _bubble;

	internal bool OkInteractable => _ok != null && _ok.interactable;

	internal string StatusText => _status != null ? _status.text : "";

	internal FilterEntry? PendingFilter => _filter;

	internal bool FilterChanged => _filterChanged;

	internal bool FilterPictureShown => _filterPicture != null && _filterPicture.texture != null;

	internal Vector2 PanelPosition => Panel != null ? ((RectTransform)Panel).anchoredPosition : Vector2.zero;

	public void Show(int x, int z, ConveyorState state)
	{
		_x = x;
		_z = z;
		bool smart = state.Smart;
		if (RootObject != null && smart != _builtSmart)
		{
			// The panel size depends on the kind: build it again.
			_state = state;
			Rebuild();
		}
		_state = state;
		CornerMath.ToInOut(state.Facing, state.Target, out int input, out int output);
		_bubble = BubbleState.FromInOut(input, output);
		_filter = state.Filter == 0 ? (FilterEntry?)null : new FilterEntry(state.Filter, state.FilterComps);
		_filterChanged = false;
		_busy = false;
		Open();
	}

	protected override void Build()
	{
		_builtSmart = _state != null && _state.Smart;
		Transform p = Panel;
		Transform shade = RootObject.transform.Find("Shade");
		if (shade != null)
		{
			// Light shade: the conveyor next to the bubble stays visible.
			shade.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.15f);
		}
		_title = QolUi.Label(p, "Title", 10f, 6f, PanelW - 20f, 28f, 19, TextAnchor.MiddleCenter);
		float cx = PanelW / 2f;
		float cy = 40f + Cell + Gap + Cell / 2f;
		GameObject centre = QolUi.Place(QolUi.Box(p, "Centre", QolUi.Dark), cx - Cell / 2f, cy - Cell / 2f, Cell, Cell);
		Text dot = QolUi.Label(centre.transform, "Dot", 0f, 0f, Cell, Cell, 26, TextAnchor.MiddleCenter);
		dot.text = "●";
		dot.color = QolUi.Muted;
		for (int d = 0; d < 4; d++)
		{
			(int ox, int oz) = CornerMath.Offset(d);
			float x = cx - Cell / 2f + ox * (Cell + Gap);
			float y = cy - Cell / 2f - oz * (Cell + Gap);
			GameObject sq = QolUi.Place(QolUi.Box(p, "Side" + d, ConveyorUi.Gray), x, y, Cell, Cell);
			_squares[d] = sq.GetComponent<Image>();
			_glyphs[d] = QolUi.Label(sq.transform, "Glyph", 0f, 0f, Cell, Cell, 30, TextAnchor.MiddleCenter);
			int side = d;
			sq.AddComponent<ConveyorClick>().Clicked = b => Click(side, b);
		}
		float y0 = cy + Cell / 2f + Gap + Cell + 6f;
		_hint = QolUi.Label(p, "Hint", 10f, y0, PanelW - 20f, 40f, 13, TextAnchor.MiddleCenter);
		_hint.color = QolUi.Muted;
		y0 += 44f;
		if (_builtSmart)
		{
			_filterLabel = QolUi.Label(p, "FilterLabel", 10f, y0, 80f, 84f, 15, TextAnchor.MiddleLeft);
			_filterBox = QolUi.Place(QolUi.Box(p, "Filter", ConveyorUi.Gray), cx - 42f, y0, 84f, 84f);
			_filterPicture = ConveyorUi.Picture(_filterBox.transform, 4f, 4f, 76f);
			_filterMark = QolUi.Label(_filterBox.transform, "Mark", 0f, 0f, 84f, 84f, 40, TextAnchor.MiddleCenter);
			_filterBox.AddComponent<ConveyorClick>().Clicked = FilterClick;
			y0 += 94f;
		}
		_status = QolUi.Label(p, "Status", 10f, y0, PanelW - 20f, 24f, 13, TextAnchor.MiddleCenter);
		_status.color = new Color(1f, 0.75f, 0.75f, 1f);
		y0 += 26f;
		_ok = QolUi.MakeButton(p, "Ok", 14f, y0, 130f, 40f, QolUi.OnColour, out _okLabel, 18, Confirm);
		QolUi.MakeButton(p, "Cancel", PanelW - 144f, y0, 130f, 40f, QolUi.Button, out Text cancel, 18, Close);
		cancel.text = T("conv.grid.cancel");
	}

	protected override void OnShown()
	{
		_title.text = T("conv.bubble.title");
		_hint.text = T("conv.bubble.hint");
		_okLabel.text = T("conv.bubble.ok");
		if (_filterLabel != null)
		{
			_filterLabel.text = T("conv.bubble.filter");
		}
		_status.text = "";
		Place();
		Refresh();
	}

	public override void Tick()
	{
		// The filter grid opened over the bubble clears the shared picture queue (Fill / OnHidden): queue the filter picture again
		// once the grid is gone (cached pictures are set at once, a failed one stays empty without queueing).
		if (_filterPicture != null && _filter.HasValue && _filterPicture.texture == null && !ConveyorUi.Grid.IsOpen && !ConveyorUi.IsQueued(_filterPicture))
		{
			ConveyorUi.QueueIcon(_filterPicture, _filter.Value);
		}
		ConveyorUi.RenderIcons();
	}

	/// <summary>Next to the conveyor on screen, kept inside the screen.</summary>
	private void Place()
	{
		RectTransform panel = (RectTransform)Panel;
		RectTransform root = (RectTransform)RootObject.transform;
		Camera cam = Camera.main;
		if (panel == null || root == null || cam == null)
		{
			return;
		}
		Vector3 screen = cam.WorldToScreenPoint(new Vector3(_x, 0.8f, _z));
		if (screen.z <= 0f || !RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out Vector2 local))
		{
			panel.anchoredPosition = Vector2.zero;
			return;
		}
		Vector2 half = root.rect.size / 2f;
		float w = Width;
		float h = Height;
		Vector2 pos = local + new Vector2(w / 2f + 70f, 0f);
		if (pos.x + w / 2f > half.x)
		{
			pos.x = local.x - w / 2f - 70f;
		}
		pos.x = Mathf.Clamp(pos.x, -half.x + w / 2f, half.x - w / 2f);
		pos.y = Mathf.Clamp(pos.y, -half.y + h / 2f, half.y - h / 2f);
		panel.anchoredPosition = pos;
	}

	private void Click(int side, PointerEventData.InputButton button)
	{
		if (_busy || _bubble == null)
		{
			return;
		}
		if (button == PointerEventData.InputButton.Left)
		{
			_bubble.LeftClick(side);
		}
		else if (button == PointerEventData.InputButton.Right)
		{
			_bubble.RightClick(side);
		}
		_status.text = "";
		Refresh();
	}

	/// <summary>Self-test: the same as a click on the filter square (left = the grid in pick mode, right = clear).</summary>
	internal void TestFilterClick(bool right) => FilterClick(right ? PointerEventData.InputButton.Right : PointerEventData.InputButton.Left);

	/// <summary>Self-test: the same as a click on a side.</summary>
	internal void TestClick(int side, bool right) => Click(side, right ? PointerEventData.InputButton.Right : PointerEventData.InputButton.Left);

	private void FilterClick(PointerEventData.InputButton button)
	{
		if (_busy)
		{
			return;
		}
		if (button == PointerEventData.InputButton.Right)
		{
			SetFilter(null);
			return;
		}
		if (button != PointerEventData.InputButton.Left)
		{
			return;
		}
		ConveyorState pickState = new ConveyorState
		{
			Smart = true,
			Filter = _filter?.Id ?? 0,
			FilterComps = _filter?.Comps ?? new int[0],
			Relevant = _state.Relevant,
			Truncated = _state.Truncated
		};
		ConveyorUi.Grid.ShowPick(_x, _z, pickState, SetFilter);
	}

	/// <summary>Self-test / grid callback: the pending filter (null = clear).</summary>
	internal void SetFilter(FilterEntry? entry)
	{
		_filter = entry;
		_filterChanged = true;
		Refresh();
	}

	private static readonly string[] Out = { "▲", "►", "▼", "◄" };

	private static readonly string[] In = { "▼", "◄", "▲", "►" };

	private void Refresh()
	{
		if (_bubble == null)
		{
			return;
		}
		for (int d = 0; d < 4; d++)
		{
			BubbleCell c = _bubble.Cells[d];
			_squares[d].color = c == BubbleCell.Red ? ConveyorUi.Red : c == BubbleCell.Blue ? ConveyorUi.Blue : ConveyorUi.Gray;
			_glyphs[d].text = c == BubbleCell.Red ? In[d] : c == BubbleCell.Blue ? Out[d] : "";
		}
		_ok.interactable = _bubble.CanConfirm && !_busy;
		if (_filterBox != null)
		{
			_filterPicture.texture = null;
			_filterPicture.color = new Color(1f, 1f, 1f, 0f);
			_filterMark.text = _filter.HasValue ? "" : "?";
			if (_filter.HasValue)
			{
				ConveyorUi.QueueIcon(_filterPicture, _filter.Value);
			}
		}
	}

	internal void Confirm()
	{
		if (_busy || _bubble == null)
		{
			return;
		}
		if (!_bubble.TryGet(out int input, out int output))
		{
			_status.text = T("conv.bubble.needOne");
			return;
		}
		ConveyorSet set = new ConveyorSet
		{
			X = _x,
			Z = _z,
			HasDirection = true,
			Input = input,
			Output = output
		};
		if (_state.Smart && _filterChanged)
		{
			set.HasFilter = true;
			set.Filter = _filter?.Id ?? 0;
			set.FilterComps = _filter.HasValue ? _filter.Value.Comps : new int[0];
		}
		_busy = true;
		_ok.interactable = false;
		ConveyorUi.Send(set, error =>
		{
			_busy = false;
			if (error == null)
			{
				Close();
				return;
			}
			if (_status != null)
			{
				_status.text = error;
			}
			Refresh();
		});
	}
}
