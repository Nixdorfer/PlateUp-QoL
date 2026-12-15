using System;
using System.Collections.Generic;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using PlateUpQoL.Builder.CameraControl;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using PlateUpQoL.Core.L10n;

namespace PlateUpQoL.Builder;

/// <summary>
/// Screen-space HUD of the in-map editor: tool column (left), action column (right), layer bar
/// (bottom), status bar (top), toasts, cursor tooltip and room labels. Built once per language;
/// per-frame updates only change texts, colours and interactability.
/// Layout is in canvas units for 1280x720 and scaled uniformly by <see cref="HudLayout.Scale"/>
/// (the smaller of width / 1280 and height / 720), so the panels never outgrow the screen; the
/// editor camera frames the lot inside <see cref="FreeArea"/>, the space the panels leave free.
/// </summary>
public static class EditHud
{
	private sealed class Segment
	{
		public Image Background;

		public Text Label;

		public Func<bool> Selected;
	}

	private static GameObject Root;

	private static RectTransform CanvasRect;

	private static CanvasScaler Scaler;

	private static RectTransform ToolsPanel;

	private static RectTransform ActionsPanel;

	private static RectTransform TopBar;

	private static RectTransform LayersBar;

	private static GameObject EditGroup;

	private static readonly List<RectTransform> Blocking = new List<RectTransform>();

	private static readonly List<(EditTool tool, Image bg, Image marker)> ToolButtons = new List<(EditTool, Image, Image)>();

	private static readonly List<Segment> Segments = new List<Segment>();

	private static readonly List<Text> LabelPool = new List<Text>();

	private static RectTransform LabelLayer;

	private static Text TopTitle;

	private static Text TopSummary;

	private static Text ToolHint;

	private static Text SizeX;

	private static Text SizeY;

	private static Text SizeHint;

	private static Button CostsButton;

	private static Text CostsText;

	private static Button UndoButton;

	private static Button RedoButton;

	private static Button ResetButton;

	private static Button UndoAllButton;

	private static Text UndoAllText;

	private static Button ClearButton;

	private static Text ClearText;

	private static Button ApplyButton;

	private static Text ApplyText;

	private static GameObject ToastBox;

	private static Text ToastText;

	private static float ToastUntil;

	private static GameObject TooltipBox;

	private static Text TooltipText;

	private static QolLang? BuiltLanguage;

	private static float ClearArmedUntil = -1f;

	private static float LastRefresh = -100f;

	public static Canvas Canvas { get; private set; }

	public static bool Built => Root != null;

	public static bool EditVisible => EditGroup != null && EditGroup.activeSelf;

	public static string LastToast { get; private set; } = "";

	public static int ToolCount => ToolButtons.Count;

	public static void Ensure()
	{
		if (Root == null)
		{
			Build();
		}
		else if (BuiltLanguage != L10n.Language)
		{
			bool visible = EditVisible;
			Destroy();
			Build();
			SetEditVisible(visible);
		}
		UpdateScale();
		if (ToastBox != null && ToastBox.activeSelf && Time.unscaledTime > ToastUntil)
		{
			ToastBox.SetActive(value: false);
		}
	}

	/// <summary>Current HUD scale factor (canvas units to pixels).</summary>
	public static float Scale => HudLayout.Scale(Screen.width, Screen.height);

	private static void UpdateScale()
	{
		if (Scaler != null)
		{
			float scale = Scale;
			if (Mathf.Abs(Scaler.scaleFactor - scale) > 0.0001f)
			{
				Scaler.scaleFactor = scale;
			}
		}
	}

	private static void Destroy()
	{
		ReleaseSelection();
		if (Root != null)
		{
			Root.SetActive(value: false);
			UnityEngine.Object.Destroy(Root);
		}
		Root = null;
		Blocking.Clear();
		ToolButtons.Clear();
		Segments.Clear();
		LabelPool.Clear();
	}

	private static void Build()
	{
		BuiltLanguage = L10n.Language;
		UiKit.LoadFont();
		UiKit.EnsureEventSystem();
		Root = new GameObject("FreeBuild HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
		UnityEngine.Object.DontDestroyOnLoad(Root);
		Canvas = Root.GetComponent<Canvas>();
		Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		Canvas.sortingOrder = 30000;
		Scaler = Root.GetComponent<CanvasScaler>();
		Scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
		Scaler.scaleFactor = Scale;
		CanvasRect = Root.GetComponent<RectTransform>();
		EditGroup = new GameObject("Edit mode", typeof(RectTransform));
		EditGroup.transform.SetParent(Root.transform, worldPositionStays: false);
		UiKit.Stretch(UiKit.Rect(EditGroup));
		LabelLayer = UiKit.Rect(new GameObject("Room labels", typeof(RectTransform)));
		LabelLayer.SetParent(EditGroup.transform, worldPositionStays: false);
		UiKit.Stretch(LabelLayer);
		BuildTopBar();
		BuildTools();
		BuildActions();
		BuildLayers();
		BuildTooltip();
		BuildToast();
		EditGroup.SetActive(value: false);
		Debug.Log("[FreeBuild] HUD built; font=" + (UiKit.Font != null ? UiKit.Font.name : "none") + "; language=" + BuiltLanguage);
	}

	private static RectTransform PanelAt(string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, bool blocks = true)
	{
		Image bg = UiKit.Box(EditGroup.transform, name, UiKit.Panel, rounded: true, raycast: true);
		RectTransform rt = UiKit.Place(bg.rectTransform, anchor, pivot, pos, size);
		if (blocks)
		{
			Blocking.Add(rt);
		}
		return rt;
	}

	private static void BuildTopBar()
	{
		RectTransform bar = PanelAt("Top bar", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 0f - HudLayout.EdgeGap), new Vector2(720f, HudLayout.TopBarHeight));
		TopBar = bar;
		Image dot = UiKit.Box(bar, "Live dot", UiKit.Lime);
		UiKit.Place(dot.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(16f, -19f), new Vector2(10f, 10f));
		TopTitle = UiKit.Label(bar, UiText.Get("title"), 18, TextAnchor.MiddleLeft);
		UiKit.Place(TopTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(34f, -19f), new Vector2(210f, 28f));
		TopSummary = UiKit.Label(bar, "", 15, TextAnchor.MiddleRight, UiKit.Text, bold: false);
		UiKit.Place(TopSummary.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-16f, -19f), new Vector2(460f, 28f));
		Text keys = UiKit.Label(bar, UiText.Get("hud.keys"), 12, TextAnchor.MiddleCenter, UiKit.TextDim, bold: false);
		UiKit.Place(keys.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(690f, 18f));
	}

	private static void BuildTools()
	{
		const float bw = HudLayout.ToolButtonWidth;
		const float bh = HudLayout.ToolButtonHeight;
		const float gap = HudLayout.ToolGap;
		const float sizeH = 128f;
		List<string> groups = new List<string>();
		foreach (EditTool t in EditTools.All)
		{
			if (!groups.Contains(t.GroupKey))
			{
				groups.Add(t.GroupKey);
			}
		}
		int rows = 0;
		foreach (string g in groups)
		{
			rows += (EditTools.All.FindAll(t => t.GroupKey == g).Count + 1) / 2;
		}
		const float width = HudLayout.ToolsWidth;
		float height = 12f + groups.Count * 22f + rows * (bh + gap) + 40f + sizeH;
		RectTransform panel = PanelAt("Tools", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(HudLayout.EdgeGap, 0f), new Vector2(width, height));
		ToolsPanel = panel;
		float y = -10f;
		int index = 0;
		foreach (string g in groups)
		{
			Text header = UiKit.Label(panel, UiText.Get(g).ToUpperInvariant(), 11, TextAnchor.MiddleLeft, UiKit.TextDim);
			UiKit.Place(header.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, y), new Vector2(width - 20f, 18f));
			y -= 22f;
			int column = 0;
			foreach (EditTool tool in EditTools.All)
			{
				if (tool.GroupKey != g)
				{
					continue;
				}
				index++;
				EditTool captured = tool;
				Button b = UiKit.Button(panel, "Tool " + tool.Id, UiKit.Surface, delegate
				{
					EditMode.SelectTool(captured);
				});
				UiKit.Place(b.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f + column * (bw + gap), y), new Vector2(bw, bh));
				ToolIcon(b.transform, tool);
				Text name = UiKit.Label(b.transform, UiText.Get(tool.NameKey), 12, TextAnchor.MiddleCenter);
				UiKit.Place(name.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 3f), new Vector2(bw - 6f, 18f));
				Text key = UiKit.Label(b.transform, index.ToString(), 10, TextAnchor.UpperLeft, UiKit.TextDim);
				UiKit.Place(key.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(6f, -3f), new Vector2(14f, 14f));
				Image marker = UiKit.Box(b.transform, "Selected", UiKit.Lime);
				UiKit.Place(marker.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(-3f, 0f), new Vector2(5f, bh - 18f));
				ToolButtons.Add((tool, b.GetComponent<Image>(), marker));
				column++;
				if (column == 2)
				{
					column = 0;
					y -= bh + gap;
				}
			}
			if (column != 0)
			{
				y -= bh + gap;
			}
		}
		ToolHint = UiKit.Label(panel, "", 11, TextAnchor.UpperLeft, UiKit.TextDim, bold: false);
		UiKit.Place(ToolHint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, y - 2f), new Vector2(width - 20f, 36f));
		y -= 42f;
		BuildSize(panel, y, width);
	}

	/// <summary>Building size: X / Y steppers that resize the draft's lot (street side fixed).</summary>
	private static void BuildSize(RectTransform panel, float y, float width)
	{
		Image line = UiKit.Box(panel, "Size divider", UiKit.Surface, rounded: false);
		UiKit.Place(line.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, y), new Vector2(width - 20f, 2f));
		y -= 8f;
		Text header = UiKit.Label(panel, UiText.Get("group.size").ToUpperInvariant(), 11, TextAnchor.MiddleLeft, UiKit.TextDim);
		UiKit.Place(header.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, y), new Vector2(width - 20f, 18f));
		y -= 22f;
		SizeRow(panel, y, width, "X", horizontal: true, out SizeX);
		y -= 36f;
		SizeRow(panel, y, width, "Y", horizontal: false, out SizeY);
		y -= 34f;
		SizeHint = UiKit.Label(panel, UiText.Get("hint.size"), 10, TextAnchor.UpperLeft, UiKit.TextDim, bold: false);
		UiKit.Place(SizeHint.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, y), new Vector2(width - 20f, 26f));
	}

	private static void SizeRow(RectTransform panel, float y, float width, string axis, bool horizontal, out Text value)
	{
		Text label = UiKit.Label(panel, axis, 15, TextAnchor.MiddleCenter);
		UiKit.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, y), new Vector2(22f, 30f));
		Button minus = UiKit.Button(panel, "Size " + axis + " -", UiKit.Surface, delegate
		{
			StepSize(horizontal ? -1 : 0, horizontal ? 0 : -1);
		});
		UiKit.Place(minus.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, y), new Vector2(40f, 30f));
		Text m = UiKit.Label(minus.transform, "−", 18, TextAnchor.MiddleCenter);
		UiKit.Stretch(m.rectTransform);
		Image box = UiKit.Box(panel, "Size " + axis + " value", UiKit.Dark);
		UiKit.Place(box.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(80f, y), new Vector2(width - 134f, 30f));
		value = UiKit.Label(box.transform, "", 16, TextAnchor.MiddleCenter);
		UiKit.Stretch(value.rectTransform);
		Button plus = UiKit.Button(panel, "Size " + axis + " +", UiKit.Surface, delegate
		{
			StepSize(horizontal ? 1 : 0, horizontal ? 0 : 1);
		});
		UiKit.Place(plus.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(width - 50f, y), new Vector2(40f, 30f));
		Text p = UiKit.Label(plus.transform, "+", 18, TextAnchor.MiddleCenter);
		UiKit.Stretch(p.rectTransform);
	}

	private static void StepSize(int dx, int dy)
	{
		Lot lot = EditMode.DraftLot;
		if (lot.IsEmpty)
		{
			return;
		}
		EditMode.Resize(lot.Width + dx, lot.Height + dy);
	}

	/// <summary>Draws a small icon for a tool without textures: bars for edges, a checker for floors.</summary>
	private static void ToolIcon(Transform parent, EditTool tool)
	{
		RectTransform icon = UiKit.Rect(new GameObject("Icon", typeof(RectTransform)));
		icon.SetParent(parent, worldPositionStays: false);
		UiKit.Place(icon, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(48f, 22f));
		void Piece(Color c, float x, float y, float w, float h)
		{
			Image img = UiKit.Box(icon, "Piece", c, rounded: false);
			UiKit.Place(img.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(x, y), new Vector2(w, h));
		}
		if (tool is EdgeTool edge)
		{
			if (edge.Type == Editing.Solid)
			{
				Piece(tool.Swatch, 2f, 7f, 44f, 8f);
			}
			else if (edge.Type == Editing.Passage)
			{
				for (int i = 0; i < 4; i++)
				{
					Piece(EditTools.WallColour * new Color(1f, 1f, 1f, 0.35f), 2f + i * 12f, 9f, 8f, 4f);
				}
				Piece(tool.Swatch, 14f, 3f, 20f, 3f);
				Piece(tool.Swatch, 14f, 16f, 20f, 3f);
			}
			else
			{
				Piece(EditTools.WallColour, 2f, 7f, 12f, 8f);
				Piece(EditTools.WallColour, 34f, 7f, 12f, 8f);
				Piece(tool.Swatch, 15f, (edge.Type == FeatureType.Hatch) ? 9f : 4f, 18f, (edge.Type == FeatureType.Hatch) ? 4f : 14f);
			}
		}
		else if (tool is FloorTool)
		{
			Color dark = tool.Swatch * 0.75f;
			dark.a = 1f;
			for (int x = 0; x < 4; x++)
			{
				for (int y = 0; y < 2; y++)
				{
					Piece(((x + y) % 2 == 0) ? tool.Swatch : dark, 2f + x * 11f, y * 11f, 11f, 11f);
				}
			}
		}
		else if (tool is ShapeTool shape)
		{
			Color grass = EditTools.OutdoorColour;
			for (int x = 0; x < 4; x++)
			{
				for (int y = 0; y < 2; y++)
				{
					bool inner = shape.MakeIndoor ? (x >= 1 && x <= 2) : (x == 0 || x == 3);
					Piece(inner ? EditTools.IndoorColour : grass, 2f + x * 11f, y * 11f, 10f, 10f);
				}
			}
			Piece(EditTools.WallColour, shape.MakeIndoor ? 12f : 1f, 21f, shape.MakeIndoor ? 24f : 46f, 2f);
		}
		else if (tool is EntranceTool)
		{
			Piece(EditTools.WallColour, 2f, 16f, 14f, 5f);
			Piece(EditTools.WallColour, 32f, 16f, 14f, 5f);
			Piece(tool.Swatch, 17f, 6f, 14f, 15f);
			Piece(EditTools.OutdoorColour, 2f, 0f, 44f, 4f);
		}
		else
		{
			Piece(tool.Swatch, 12f, 0f, 24f, 22f);
		}
	}

	private static Button ActionButton(RectTransform panel, string name, float y, float x, float w, float h, Color colour, Action action, out Text label, string text)
	{
		Button b = UiKit.Button(panel, name, colour, delegate
		{
			action();
		});
		UiKit.Place(b.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, y), new Vector2(w, h));
		label = UiKit.Label(b.transform, text, (h > 44f) ? 18 : 14, TextAnchor.MiddleCenter, (colour == UiKit.Lime) ? UiKit.Dark : UiKit.Text);
		UiKit.Stretch(label.rectTransform, 4f);
		if (colour == UiKit.Lime)
		{
			label.GetComponent<Outline>().enabled = false;
		}
		return b;
	}

	private static void BuildActions()
	{
		const float w = HudLayout.ActionsInnerWidth;
		RectTransform panel = PanelAt("Actions", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f - HudLayout.EdgeGap, 0f), new Vector2(HudLayout.ActionsWidth, 334f));
		ActionsPanel = panel;
		float y = -10f;
		CostsButton = ActionButton(panel, "Costs", y, 10f, w, 38f, UiKit.Surface, EditMode.ToggleCosts, out CostsText, "");
		y -= 50f;
		UndoButton = ActionButton(panel, "Undo", y, 10f, w / 2f - 3f, 38f, UiKit.Surface, delegate
		{
			EditMode.Undo();
		}, out Text _, UiText.Get("act.undo"));
		RedoButton = ActionButton(panel, "Redo", y, 10f + w / 2f + 3f, w / 2f - 3f, 38f, UiKit.Surface, delegate
		{
			EditMode.Redo();
		}, out Text _, UiText.Get("act.redo"));
		y -= 44f;
		ResetButton = ActionButton(panel, "Reset draft", y, 10f, w, 38f, UiKit.Surface, delegate
		{
			EditMode.ResetDraft();
		}, out Text _, UiText.Get("act.reset"));
		y -= 44f;
		UndoAllButton = ActionButton(panel, "Undo all", y, 10f, w, 38f, UiKit.Surface, EditMode.UndoAll, out UndoAllText, UiText.Get("act.undoAll"));
		y -= 44f;
		ClearButton = ActionButton(panel, "Clear layout", y, 10f, w, 38f, UiKit.Surface, ClickClear, out ClearText, UiText.Get("act.clear"));
		y -= 52f;
		ApplyButton = ActionButton(panel, "Apply", y, 10f, w, 52f, UiKit.Lime, EditMode.Apply, out ApplyText, UiText.Get("act.apply"));
		y -= 60f;
		Button exit = ActionButton(panel, "Exit", y, 10f, w, 30f, UiKit.Surface, delegate
		{
			EditMode.Exit(null);
		}, out Text exitText, UiText.Get("act.exit"));
		exitText.fontSize = 12;
		exitText.color = UiKit.TextDim;
		_ = exit;
	}

	/// <summary>"Clear layout" needs a second click within 3 seconds.</summary>
	public static void ClickClear()
	{
		if (Time.unscaledTime < ClearArmedUntil)
		{
			ClearArmedUntil = -1f;
			EditMode.ClearLayout();
		}
		else
		{
			ClearArmedUntil = Time.unscaledTime + 3f;
		}
		LastRefresh = -100f;
	}

	private static void BuildLayers()
	{
		RectTransform bar = PanelAt("Layers", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, HudLayout.EdgeGap), new Vector2(940f, HudLayout.LayersHeight));
		LayersBar = bar;
		float x = 12f;
		x = SegmentGroup(bar, x, "layer.furniture", new string[3] { "mode.hidden", "mode.translucent", "mode.normal" }, (int i) => EditMode.Furniture == (FurnitureMode)i, delegate(int i)
		{
			EditMode.SetFurniture((FurnitureMode)i);
		});
		x = SegmentGroup(bar, x + 14f, "layer.rooms", new string[2] { "mode.show", "mode.hide" }, (int i) => EditMode.ShowRooms == (i == 0), delegate(int i)
		{
			EditMode.SetRooms(i == 0);
		});
		SegmentGroup(bar, x + 14f, "layer.draft", new string[3] { "mode.original", "mode.compare", "mode.draft" }, (int i) => EditMode.DraftView == (DraftMode)i, delegate(int i)
		{
			EditMode.SetDraftView((DraftMode)i);
		});
	}

	private static float SegmentGroup(RectTransform bar, float x, string titleKey, string[] keys, Func<int, bool> selected, Action<int> select)
	{
		Text title = UiKit.Label(bar, UiText.Get(titleKey), 13, TextAnchor.MiddleRight, UiKit.TextDim);
		UiKit.Place(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(78f, 30f));
		x += 84f;
		Image track = UiKit.Box(bar, "Track " + titleKey, UiKit.Surface);
		float segW = 72f;
		UiKit.Place(track.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(segW * keys.Length + 4f, 34f));
		for (int i = 0; i < keys.Length; i++)
		{
			int captured = i;
			Button b = UiKit.Button(track.rectTransform, "Layer " + titleKey + " " + keys[i], UiKit.Surface, delegate
			{
				select(captured);
			});
			UiKit.Place(b.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(2f + segW * i, 0f), new Vector2(segW, 30f));
			Text label = UiKit.Label(b.transform, UiText.Get(keys[i]), 13, TextAnchor.MiddleCenter);
			UiKit.Stretch(label.rectTransform, 3f);
			Segments.Add(new Segment
			{
				Background = b.GetComponent<Image>(),
				Label = label,
				Selected = () => selected(captured)
			});
		}
		return x + segW * keys.Length + 4f;
	}

	private static void BuildTooltip()
	{
		Image box = UiKit.Box(EditGroup.transform, "Tooltip", new Color(0.05f, 0.045f, 0.08f, 0.94f));
		TooltipBox = box.gameObject;
		UiKit.Place(box.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(200f, 28f));
		TooltipText = UiKit.Label(box.transform, "", 14, TextAnchor.MiddleCenter, null, bold: false);
		TooltipText.resizeTextForBestFit = false;
		TooltipText.horizontalOverflow = HorizontalWrapMode.Overflow;
		UiKit.Stretch(TooltipText.rectTransform, 4f);
		TooltipBox.SetActive(value: false);
	}

	private static void BuildToast()
	{
		Image box = UiKit.Box(Root.transform, "Toast", new Color(0.05f, 0.045f, 0.08f, 0.94f));
		ToastBox = box.gameObject;
		UiKit.Place(box.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 72f), new Vector2(760f, 36f));
		ToastText = UiKit.Label(box.transform, "", 15, TextAnchor.MiddleCenter);
		UiKit.Stretch(ToastText.rectTransform, 6f);
		ToastBox.SetActive(value: false);
	}

	public static void Toast(string text, bool error = false, float seconds = 4f)
	{
		Ensure();
		LastToast = text ?? "";
		ToastText.text = LastToast;
		ToastText.color = error ? new Color(1f, 0.62f, 0.62f) : UiKit.Text;
		ToastBox.SetActive(!string.IsNullOrEmpty(text));
		ToastUntil = Time.unscaledTime + seconds;
		if (!string.IsNullOrEmpty(text))
		{
			Debug.Log("[FreeBuild] " + text);
		}
	}

	private static readonly List<Camera> HiddenUiCameras = new List<Camera>();

	/// <summary>
	/// The game's HUD (coins, expected groups, progress stars, day label, player cards) is drawn
	/// by its own "UI Camera" (culling mask = UI layer only) on top of overlay canvases, so it
	/// covered the editor's bars and panels. Edit mode is modal: that camera is switched off while
	/// the editor is open and switched back on when it closes.
	/// </summary>
	private static void SetVanillaHudHidden(bool hidden)
	{
		if (hidden)
		{
			int ui = LayerMask.NameToLayer("UI");
			if (ui < 0)
			{
				return;
			}
			foreach (Camera c in Camera.allCameras)
			{
				if (c != null && c.enabled && c != Camera.main && c.targetTexture == null && c.cullingMask == 1 << ui && !HiddenUiCameras.Contains(c))
				{
					c.enabled = false;
					HiddenUiCameras.Add(c);
				}
			}
			return;
		}
		foreach (Camera c in HiddenUiCameras)
		{
			if (c != null)
			{
				c.enabled = true;
			}
		}
		HiddenUiCameras.Clear();
	}

	/// <summary>Number of game UI cameras currently switched off by edit mode (self-test).</summary>
	public static int HiddenVanillaHud => HiddenUiCameras.Count;

	public static void SetEditVisible(bool visible)
	{
		if (EditGroup != null)
		{
			EditGroup.SetActive(visible);
		}
		SetVanillaHudHidden(visible);
		if (!visible)
		{
			ReleaseSelection();
			if (TooltipBox != null)
			{
				TooltipBox.SetActive(value: false);
			}
		}
		LastRefresh = -100f;
	}

	/// <summary>Pixel rectangle of a HUD panel on a screen of the given size (layout maths, any render mode).</summary>
	private static Box ScreenBox(RectTransform rt, float screenWidth, float screenHeight)
	{
		return HudLayout.Place(screenWidth, screenHeight, HudLayout.Scale(screenWidth, screenHeight), rt.anchorMin.x, rt.anchorMin.y, rt.pivot.x, rt.pivot.y, rt.anchoredPosition.x, rt.anchoredPosition.y, rt.sizeDelta.x, rt.sizeDelta.y);
	}

	/// <summary>
	/// Space the editor panels leave free on a screen of the given size (the current one or a
	/// simulated resolution), shrunk by <see cref="HudLayout.LotPadding"/>. Optionally lists every
	/// blocking panel's pixel rectangle. False while the HUD is not built or the area is empty.
	/// </summary>
	public static bool FreeArea(float screenWidth, float screenHeight, out Box free, List<Box> panels)
	{
		free = default;
		if (ToolsPanel == null || ActionsPanel == null || TopBar == null || LayersBar == null || !(screenWidth > 0f) || !(screenHeight > 0f))
		{
			return false;
		}
		if (panels != null)
		{
			foreach (RectTransform rt in Blocking)
			{
				if (rt != null)
				{
					panels.Add(ScreenBox(rt, screenWidth, screenHeight));
				}
			}
		}
		float pad = HudLayout.LotPadding * HudLayout.Scale(screenWidth, screenHeight);
		free = HudLayout.Free(ScreenBox(ToolsPanel, screenWidth, screenHeight), ScreenBox(ActionsPanel, screenWidth, screenHeight), ScreenBox(TopBar, screenWidth, screenHeight), ScreenBox(LayersBar, screenWidth, screenHeight), pad);
		return free.IsValid;
	}

	/// <summary>True when the screen point is over an edit-mode panel.</summary>
	public static bool PointerOverUi(Vector2 screen)
	{
		if (!EditVisible)
		{
			return false;
		}
		foreach (RectTransform rt in Blocking)
		{
			if (rt != null && rt.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rt, screen, null))
			{
				return true;
			}
		}
		return false;
	}

	public static bool OwnsSelection(GameObject selected)
	{
		return Root != null && selected != null && selected.transform.IsChildOf(Root.transform);
	}

	private static void ReleaseSelection()
	{
		if (EventSystem.current != null && OwnsSelection(EventSystem.current.currentSelectedGameObject))
		{
			EventSystem.current.SetSelectedGameObject(null);
		}
	}

	public static void SetTooltip(string text, Vector2 screen)
	{
		if (TooltipBox == null)
		{
			return;
		}
		if (string.IsNullOrEmpty(text))
		{
			TooltipBox.SetActive(value: false);
			return;
		}
		TooltipText.text = text;
		TooltipBox.SetActive(value: true);
		RectTransform rt = (RectTransform)TooltipBox.transform;
		float scale = Canvas.scaleFactor <= 0f ? 1f : Canvas.scaleFactor;
		rt.sizeDelta = new Vector2(TooltipText.preferredWidth + 22f, 28f);
		Vector2 pos = screen / scale + new Vector2(18f, -14f);
		Vector2 max = CanvasRect.rect.size;
		pos.x = Mathf.Min(pos.x, max.x - rt.sizeDelta.x - 4f);
		pos.y = Mathf.Max(pos.y, rt.sizeDelta.y + 4f);
		rt.anchoredPosition = pos;
	}

	public static void SetRoomLabels(List<RoomLabel> labels, bool visible)
	{
		if (LabelLayer == null)
		{
			return;
		}
		Camera cam = Camera.main;
		int used = 0;
		if (visible && cam != null && labels != null)
		{
			float scale = Canvas.scaleFactor <= 0f ? 1f : Canvas.scaleFactor;
			foreach (RoomLabel l in labels)
			{
				Vector3 sp = cam.WorldToScreenPoint(l.World);
				if (sp.z <= 0f)
				{
					continue;
				}
				if (used == LabelPool.Count)
				{
					Image bg = UiKit.Box(LabelLayer, "Room label", new Color(0.05f, 0.045f, 0.08f, 0.78f));
					Text t = UiKit.Label(bg.transform, "", 13, TextAnchor.MiddleCenter);
					t.resizeTextForBestFit = false;
					t.horizontalOverflow = HorizontalWrapMode.Overflow;
					UiKit.Stretch(t.rectTransform, 2f);
					LabelPool.Add(t);
				}
				Text text = LabelPool[used++];
				RectTransform rt = (RectTransform)text.transform.parent;
				rt.gameObject.SetActive(value: true);
				text.text = l.Text;
				text.color = Color.Lerp(l.Colour, Color.white, 0.35f);
				UiKit.Place(rt, Vector2.zero, new Vector2(0.5f, 0.5f), (Vector2)sp / scale, new Vector2(text.preferredWidth + 16f, 22f));
			}
		}
		for (int i = used; i < LabelPool.Count; i++)
		{
			LabelPool[i].transform.parent.gameObject.SetActive(value: false);
		}
	}

	public static int VisibleRoomLabels
	{
		get
		{
			int n = 0;
			foreach (Text t in LabelPool)
			{
				if (t != null && t.transform.parent.gameObject.activeSelf)
				{
					n++;
				}
			}
			return n;
		}
	}

	/// <summary>Updates texts and button states (throttled).</summary>
	public static void Refresh(bool force = false)
	{
		if (!EditVisible || (!force && Time.unscaledTime - LastRefresh < 0.1f))
		{
			return;
		}
		LastRefresh = Time.unscaledTime;
		EditSession s = EditMode.Session;
		HostState host = FreeBuildService.State;
		bool ready = FreeBuildService.HostReady;
		bool busy = EditMode.AwaitingReply || host.Busy;
		int changes = s?.Changes() ?? 0;
		int quote = s?.Quote() ?? 0;
		bool costs = host.Costs;
		bool affordable = !costs || quote == 0 || host.Balance < 0 || host.Balance >= quote;
		foreach ((EditTool tool, Image bg, Image marker) b in ToolButtons)
		{
			bool sel = b.tool == EditMode.Tool;
			b.bg.color = sel ? UiKit.SurfaceSelected : UiKit.Surface;
			b.marker.gameObject.SetActive(sel);
		}
		ToolHint.text = (EditMode.Tool != null) ? UiText.Get(EditMode.Tool.HintKey) : "";
		Lot lot = EditMode.DraftLot;
		Lot applied = (s != null) ? Shape.LotOf(s.Baseline) : lot;
		SizeX.text = lot.IsEmpty ? "—" : (lot.Width + ((applied.Width != lot.Width) ? ("  (" + applied.Width + ")") : ""));
		SizeY.text = lot.IsEmpty ? "—" : (lot.Height + ((applied.Height != lot.Height) ? ("  (" + applied.Height + ")") : ""));
		foreach (Segment seg in Segments)
		{
			bool sel = seg.Selected();
			seg.Background.color = sel ? UiKit.Lime : UiKit.Surface;
			seg.Label.color = sel ? UiKit.Dark : UiKit.Text;
			seg.Label.GetComponent<Outline>().enabled = !sel;
		}
		List<string> parts = new List<string>();
		parts.Add(busy ? UiText.Get("top.busy") : ((changes == 0) ? UiText.Get("top.noChanges") : ((changes == 1) ? UiText.Get("top.oneChange") : UiText.Format("top.changes", changes))));
		parts.Add(UiText.Format("top.rooms", EditMode.RoomCount));
		// WP09: the vanilla decor map holds 15 rooms; a lot over 32 is experimental (room-layout texture).
		bool roomsOver = MapRules.TooManyRooms(EditMode.RoomCount);
		bool bigLot = !lot.IsEmpty && MapRules.BeyondTexture(lot.Width, lot.Height);
		if (roomsOver)
		{
			parts.Add(UiText.Format("top.roomsOver", MapRules.DecorRoomLimit));
		}
		if (bigLot)
		{
			parts.Add(UiText.Get("top.experimentalLot"));
		}
		LastWarnings = (roomsOver ? 1 : 0) + (bigLot ? 2 : 0);
		if (costs)
		{
			parts.Add(UiText.Format("top.cost", quote));
			parts.Add(UiText.Format("top.balance", (host.Balance >= 0) ? host.Balance.ToString() : "—"));
			if (!affordable)
			{
				parts.Add(UiText.Get("top.notEnough"));
			}
		}
		string problem = EditMode.DraftProblem;
		if (problem != null && changes > 0)
		{
			parts.Add(problem);
		}
		TopSummary.text = string.Join("  ·  ", parts);
		TopSummary.color = (affordable && (problem == null || changes == 0)) ? UiKit.Text : new Color(1f, 0.62f, 0.62f);
		CostsText.text = UiText.Get("act.costs") + ": " + UiText.Get(costs ? "state.on" : "state.off");
		CostsButton.GetComponent<Image>().color = costs ? UiKit.SurfaceSelected : UiKit.Surface;
		CostsButton.interactable = !busy && NetChannel.Connected;
		UndoButton.interactable = s != null && s.CanUndo;
		RedoButton.interactable = s != null && s.CanRedo;
		ResetButton.interactable = changes > 0;
		UndoAllButton.interactable = ready && !busy && host.CanUndoAll;
		UndoAllText.text = (host.UndoAllRefund > 0) ? UiText.Format("act.undoAllRefund", host.UndoAllRefund) : UiText.Get("act.undoAll");
		bool armed = Time.unscaledTime < ClearArmedUntil;
		ClearButton.GetComponent<Image>().color = armed ? UiKit.Danger : UiKit.Surface;
		ClearText.text = UiText.Get(armed ? "act.clearConfirm" : "act.clear");
		ClearText.color = armed ? Color.white : new Color(1f, 0.62f, 0.62f);
		ClearButton.interactable = s != null;
		ApplyButton.interactable = EditMode.CanApply;
		ApplyText.text = (costs && quote > 0) ? UiText.Format("act.applyCost", quote) : UiText.Get("act.apply");
	}

	/// <summary>Self-test (WP09): warnings in the top bar at the last refresh: 1 = over 15 rooms, 2 = lot over 32.</summary>
	public static int LastWarnings { get; private set; }

	/// <summary>Self-test: the top bar summary text.</summary>
	public static string SummaryText => TopSummary != null ? TopSummary.text : "";

	/// <summary>Self-test access to buttons by name.</summary>
	public static Button FindButton(string name)
	{
		if (Root == null)
		{
			return null;
		}
		foreach (Button b in Root.GetComponentsInChildren<Button>(includeInactive: true))
		{
			if (b.name == name)
			{
				return b;
			}
		}
		return null;
	}
}
