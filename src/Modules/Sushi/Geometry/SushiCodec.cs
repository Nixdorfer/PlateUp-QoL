using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Sushi.Geometry;

/// <summary>
/// Compact ASCII form of a track for the save sidecar and the <c>sushi.track</c> channel:
/// <c>SU1:x,y,IO,s;x,y,IO,s;...</c> where IO = entry and exit heading letters (NESW) and s = side + speed
/// (<c>r</c>/<c>l</c> slow, <c>R</c>/<c>L</c> fast). Pieces in stable order, so equal tracks give equal strings.
/// </summary>
public static class SushiCodec
{
	public const string Prefix = "SU1:";

	public static string Encode(SushiTrack track)
	{
		StringBuilder sb = new StringBuilder(Prefix);
		bool first = true;
		foreach (SushiPiece p in track.Pieces)
		{
			if (!first)
			{
				sb.Append(';');
			}
			first = false;
			sb.Append(p.Tile.X.ToString(CultureInfo.InvariantCulture)).Append(',');
			sb.Append(p.Tile.Y.ToString(CultureInfo.InvariantCulture)).Append(',');
			sb.Append(p.In.Letter()).Append(p.Out.Letter()).Append(',');
			char s = p.Side == SushiSide.Right ? 'r' : 'l';
			sb.Append(p.Speed == SushiSpeed.Fast ? char.ToUpperInvariant(s) : s);
		}
		return sb.ToString();
	}

	/// <summary>Parses <see cref="Encode" /> output. False (and an empty track) on any malformed or invalid piece.</summary>
	public static bool TryDecode(string text, out SushiTrack track, out string error)
	{
		track = new SushiTrack();
		error = null;
		if (text == null || !text.StartsWith(Prefix, StringComparison.Ordinal))
		{
			error = "missing " + Prefix;
			return false;
		}
		string body = text.Substring(Prefix.Length);
		if (body.Length == 0)
		{
			return true;
		}
		HashSet<SushiPiece> seen = new HashSet<SushiPiece>();
		string[] items = body.Split(';');
		for (int i = 0; i < items.Length; i++)
		{
			string[] f = items[i].Split(',');
			if (f.Length != 4 || !int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) || !int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y) || f[2].Length != 2 || f[3].Length != 1 || !SushiDirs.TryParse(f[2][0], out SushiDir din) || !SushiDirs.TryParse(f[2][1], out SushiDir dout))
			{
				error = "bad piece #" + i + " '" + items[i] + "'";
				track = new SushiTrack();
				return false;
			}
			char s = f[3][0];
			SushiSide side;
			switch (char.ToLowerInvariant(s))
			{
			case 'r':
				side = SushiSide.Right;
				break;
			case 'l':
				side = SushiSide.Left;
				break;
			default:
				error = "bad side #" + i + " '" + items[i] + "'";
				track = new SushiTrack();
				return false;
			}
			SushiPiece p = new SushiPiece(new SushiTile(x, y), din, dout, side, char.IsUpper(s) ? SushiSpeed.Fast : SushiSpeed.Slow);
			if (!p.IsValid || !seen.Add(p))
			{
				error = (p.IsValid ? "duplicate" : "invalid") + " piece #" + i + " '" + items[i] + "'";
				track = new SushiTrack();
				return false;
			}
			track.Add(p);
		}
		return true;
	}

	public static SushiTrack Decode(string text)
	{
		if (!TryDecode(text, out SushiTrack t, out string error))
		{
			throw new FormatException(error);
		}
		return t;
	}
}
