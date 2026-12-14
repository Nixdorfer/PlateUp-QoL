using System;
using System.Collections.Generic;

namespace PlateUpQoL.OrderHud;

/// <summary>Screen rectangle in GUI pixels (origin top-left, y down).</summary>
public struct HudRect
{
	public float X;

	public float Y;

	public float W;

	public float H;

	public HudRect(float x, float y, float w, float h)
	{
		X = x;
		Y = y;
		W = w;
		H = h;
	}

	public float Right => X + W;

	public float Bottom => Y + H;

	public bool Contains(float x, float y) => x >= X && x < X + W && y >= Y && y < Y + H;

	public override string ToString() => "(" + X.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "," + Y.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " " + W.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "x" + H.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + ")";
}

/// <summary>RGBA 0..1 (pure stand-in for UnityEngine.Color).</summary>
public struct HudColour
{
	public float R;

	public float G;

	public float B;

	public float A;

	public HudColour(float r, float g, float b, float a)
	{
		R = r;
		G = g;
		B = b;
		A = a;
	}
}

public enum HudOpKind
{
	/// <summary>Solid rectangle.</summary>
	Fill = 0,

	/// <summary>The dish icon of <see cref="HudOp.IconKey"/> (item <see cref="HudOp.ItemId"/>, components); text fallback until it is rendered.</summary>
	Icon = 1,

	/// <summary>Centred text (white, shadowed).</summary>
	Text = 2
}

/// <summary>One drawing step of the bar; the view runs them with IMGUI (screen) or GL (offscreen self-test shot).</summary>
public struct HudOp
{
	public HudOpKind Kind;

	public HudRect Rect;

	public HudColour Colour;

	public string Text;

	public string IconKey;

	public int ItemId;

	public int[] Components;

	/// <summary>Font size in pixels (text ops).</summary>
	public int FontPx;

	/// <summary>Index of the entry the op belongs to (-1 = the "+N" cell).</summary>
	public int Entry;
}

/// <summary>
/// Where the order bar goes and what it paints (pure; offline-tested). One row of square cells, centred at the top of the screen,
/// most urgent on the left. A cell: dark background, the patience bar as a background fill from the left (width = fraction left,
/// colour band green / yellow / red), the dish icon over it, a small tag strip for takeout / extra. Too many orders: the last cell is
/// "+N". Cell size follows the screen height and the F1 UI scale; the row never leaves the screen (fewer cells fit → more go to "+N").
/// </summary>
public static class OrderHudLayout
{
	public static readonly HudColour Background = new HudColour(0.08f, 0.07f, 0.15f, 0.72f);

	public static readonly HudColour Green = new HudColour(0.30f, 0.78f, 0.30f, 0.92f);

	public static readonly HudColour Yellow = new HudColour(0.96f, 0.80f, 0.18f, 0.92f);

	public static readonly HudColour Red = new HudColour(0.92f, 0.24f, 0.22f, 0.94f);

	public static readonly HudColour MoreBackground = new HudColour(0.25f, 0.23f, 0.42f, 0.92f);

	public static readonly HudColour TagBackground = new HudColour(0f, 0f, 0f, 0.62f);

	public static readonly HudColour TextColour = new HudColour(1f, 1f, 1f, 1f);

	public static HudColour BandColour(OrderHudBand band) => band == OrderHudBand.Green ? Green : (band == OrderHudBand.Yellow ? Yellow : Red);

	/// <summary>Cell edge in pixels: 6.2 % of the screen height × UI scale, 28..120.</summary>
	public static float CellSize(float screenH, float uiScale)
	{
		float scale = float.IsNaN(uiScale) || uiScale <= 0f ? 1f : uiScale;
		return (float)Math.Round(Math.Max(28f, Math.Min(120f, screenH * 0.062f * scale)));
	}

	public static float Gap(float cell) => (float)Math.Max(2.0, Math.Round(cell / 12f));

	public static float Top(float cell) => (float)Math.Max(4.0, Math.Round(cell / 8f));

	/// <summary>How many cells fit in 90 % of the screen width.</summary>
	public static int Fit(float screenW, float cell)
	{
		float gap = Gap(cell);
		return Math.Max(1, (int)Math.Floor((screenW * 0.9f + gap) / (cell + gap)));
	}

	/// <summary>
	/// The cells of <paramref name="entries"/> (sorted, most urgent first; <paramref name="total"/> ≥ entries.Count = all open orders) and
	/// the "+N" cell. <paramref name="shown"/> = entries drawn, <paramref name="overflow"/> = N (0 = no "+N" cell).
	/// </summary>
	public static List<HudOp> Paint(IList<OrderHudEntry> entries, int total, float screenW, float screenH, float uiScale, int maxCells, string takeoutTag, string extraTag, out int shown, out int overflow, out List<HudRect> cells)
	{
		List<HudOp> ops = new List<HudOp>();
		cells = new List<HudRect>();
		int count = entries?.Count ?? 0;
		total = Math.Max(total, count);
		float cell = CellSize(screenH, uiScale);
		float gap = Gap(cell);
		int limit = Math.Min(Math.Max(0, maxCells), Fit(screenW, cell));
		OrderHudRules.Visible(total, limit, out shown, out overflow);
		if (shown > count)
		{
			// Fewer entries pushed than cells allowed (the host sends the most urgent 24): the rest is "+N".
			overflow += shown - count;
			shown = count;
		}
		int n = shown + (overflow > 0 ? 1 : 0);
		if (n == 0)
		{
			return ops;
		}
		float width = n * cell + (n - 1) * gap;
		float x = (float)Math.Round((screenW - width) / 2f);
		float y = Top(cell);
		float inset = (float)Math.Round(cell * 0.12f);
		float tagH = (float)Math.Round(cell * 0.30f);
		int tagFont = Math.Max(9, (int)Math.Round(cell * 0.20f));
		for (int i = 0; i < shown; i++)
		{
			OrderHudEntry e = entries[i];
			HudRect r = new HudRect(x + i * (cell + gap), y, cell, cell);
			cells.Add(r);
			ops.Add(new HudOp { Kind = HudOpKind.Fill, Rect = r, Colour = Background, Entry = i });
			float ratio = e.Ratio;
			float fillW = (float)Math.Round(cell * ratio);
			if (fillW >= 1f)
			{
				ops.Add(new HudOp { Kind = HudOpKind.Fill, Rect = new HudRect(r.X, r.Y, fillW, cell), Colour = BandColour(OrderHudRules.Band(ratio)), Entry = i });
			}
			ops.Add(new HudOp
			{
				Kind = HudOpKind.Icon,
				Rect = new HudRect(r.X + inset, r.Y + inset, cell - 2 * inset, cell - 2 * inset),
				IconKey = OrderHudRules.IconKey(e.ItemId, e.Components),
				ItemId = e.ItemId,
				Components = e.Components ?? OrderHudEntry.NoComponents,
				FontPx = tagFont,
				Entry = i
			});
			string tag = e.Kind == OrderHudKind.Takeout ? takeoutTag : (e.IsExtra ? extraTag : null);
			if (!string.IsNullOrEmpty(tag))
			{
				HudRect t = new HudRect(r.X, r.Bottom - tagH, cell, tagH);
				ops.Add(new HudOp { Kind = HudOpKind.Fill, Rect = t, Colour = TagBackground, Entry = i });
				ops.Add(new HudOp { Kind = HudOpKind.Text, Rect = t, Colour = TextColour, Text = tag, FontPx = tagFont, Entry = i });
			}
		}
		if (overflow > 0)
		{
			HudRect m = new HudRect(x + shown * (cell + gap), y, cell, cell);
			cells.Add(m);
			ops.Add(new HudOp { Kind = HudOpKind.Fill, Rect = m, Colour = MoreBackground, Entry = -1 });
			ops.Add(new HudOp { Kind = HudOpKind.Text, Rect = m, Colour = TextColour, Text = "+" + overflow.ToString(System.Globalization.CultureInfo.InvariantCulture), FontPx = Math.Max(10, (int)Math.Round(cell * 0.34f)), Entry = -1 });
		}
		return ops;
	}
}
