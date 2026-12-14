using System;

namespace KitchenCardsManager;

/// <summary>
/// Picture of a disabled card: greyscale, except the colour that tells the card's kind. On a game
/// card face that colour is the frame and the outline of the title text; it is found as the dominant
/// saturated hue along the picture's edges, and every pixel of that hue keeps its colour. Pictures
/// without such a frame (dish icons) become fully grey; their cell draws the kind colour around them.
/// Works on raw RGBA bytes (row by row, 4 bytes per pixel), so it is checked offline.
/// </summary>
internal static class CardGreyscale
{
	/// <summary>Hue of an RGB colour in degrees (0..360), with saturation and value in 0..1.</summary>
	internal static void ToHsv(byte r, byte g, byte b, out float hue, out float saturation, out float value)
	{
		float rf = r / 255f;
		float gf = g / 255f;
		float bf = b / 255f;
		float max = Math.Max(rf, Math.Max(gf, bf));
		float min = Math.Min(rf, Math.Min(gf, bf));
		float delta = max - min;
		value = max;
		saturation = (max <= 0f) ? 0f : (delta / max);
		if (delta <= 0f)
		{
			hue = 0f;
			return;
		}
		if (max == rf)
		{
			hue = 60f * ((gf - bf) / delta);
		}
		else if (max == gf)
		{
			hue = 60f * ((bf - rf) / delta + 2f);
		}
		else
		{
			hue = 60f * ((rf - gf) / delta + 4f);
		}
		if (hue < 0f)
		{
			hue += 360f;
		}
	}

	/// <summary>Distance between two hues in degrees (0..180).</summary>
	internal static float HueDistance(float a, float b)
	{
		float d = Math.Abs(a - b) % 360f;
		return (d > 180f) ? (360f - d) : d;
	}

	/// <summary>
	/// Dominant saturated hue in the outer band of the picture (the card frame), or -1 when the band has
	/// no clearly coloured pixels.
	/// </summary>
	internal static float FrameHue(byte[] rgba, int width, int height, float band = 0.1f)
	{
		if (rgba == null || width <= 0 || height <= 0 || rgba.Length < width * height * 4)
		{
			return -1f;
		}
		int bx = Math.Max(1, (int)(width * band));
		int by = Math.Max(1, (int)(height * band));
		float[] bins = new float[36];
		int bandPixels = 0;
		for (int y = 0; y < height; y++)
		{
			bool edgeRow = y < by || y >= height - by;
			for (int x = 0; x < width; x++)
			{
				if (!edgeRow && x >= bx && x < width - bx)
				{
					continue;
				}
				int i = (y * width + x) * 4;
				if (rgba[i + 3] < 128)
				{
					continue;
				}
				bandPixels++;
				ToHsv(rgba[i], rgba[i + 1], rgba[i + 2], out var hue, out var saturation, out var value);
				if (saturation < 0.25f || value < 0.25f)
				{
					continue;
				}
				bins[(int)(hue / 10f) % 36] += saturation;
			}
		}
		int best = 0;
		for (int b = 1; b < 36; b++)
		{
			if (bins[b] > bins[best])
			{
				best = b;
			}
		}
		if (bandPixels == 0 || bins[best] < bandPixels * 0.03f)
		{
			return -1f;
		}
		// Weighted circular mean of the best bin and its neighbours.
		double sx = 0.0;
		double sy = 0.0;
		for (int k = -1; k <= 1; k++)
		{
			int bin = (best + k + 36) % 36;
			double angle = (bin * 10 + 5) * Math.PI / 180.0;
			sx += Math.Cos(angle) * bins[bin];
			sy += Math.Sin(angle) * bins[bin];
		}
		double mean = Math.Atan2(sy, sx) * 180.0 / Math.PI;
		return (float)((mean < 0.0) ? (mean + 360.0) : mean);
	}

	/// <summary>True when a pixel keeps its colour: clearly coloured and close to the kind hue.</summary>
	internal static bool KeepsColour(byte r, byte g, byte b, float keepHue, float tolerance = 24f, float minSaturation = 0.2f)
	{
		if (keepHue < 0f)
		{
			return false;
		}
		ToHsv(r, g, b, out var hue, out var saturation, out var value);
		return saturation >= minSaturation && value >= 0.12f && HueDistance(hue, keepHue) <= tolerance;
	}

	/// <summary>
	/// A greyscale copy (alpha kept, slightly darkened by <paramref name="dim" />) in which pixels of the
	/// kind hue keep their colour. A negative <paramref name="keepHue" /> greys everything.
	/// </summary>
	internal static byte[] Greyscale(byte[] rgba, float keepHue, float dim = 0.82f, float tolerance = 24f)
	{
		if (rgba == null)
		{
			return null;
		}
		byte[] result = new byte[rgba.Length];
		for (int i = 0; i + 3 < rgba.Length; i += 4)
		{
			byte r = rgba[i];
			byte g = rgba[i + 1];
			byte b = rgba[i + 2];
			result[i + 3] = rgba[i + 3];
			if (KeepsColour(r, g, b, keepHue, tolerance))
			{
				result[i] = r;
				result[i + 1] = g;
				result[i + 2] = b;
				continue;
			}
			float luminance = (0.299f * r + 0.587f * g + 0.114f * b) * dim;
			byte grey = (byte)Math.Max(0, Math.Min(255, (int)(luminance + 0.5f)));
			result[i] = grey;
			result[i + 1] = grey;
			result[i + 2] = grey;
		}
		return result;
	}
}
