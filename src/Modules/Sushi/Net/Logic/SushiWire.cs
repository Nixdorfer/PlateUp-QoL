using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PlateUpQoL.Sushi.Geometry;

namespace PlateUpQoL.Sushi.Net.Logic;

/// <summary>Loop phases pushed by the host on <c>sushi.phase</c> (2 Hz while the belt runs; design §H "联机").</summary>
public sealed class SushiPhaseMessage
{
	/// <summary>Host push counter (a client ignores an older one).</summary>
	public long Seq;

	/// <summary>The loops move now (day, module on).</summary>
	public bool Running;

	public float Slow;

	public float FastMul;

	/// <summary><see cref="SushiWire.Hash"/> of the host's running track: phases only apply to the same track.</summary>
	public uint TrackHash;

	/// <summary>Phase (arc length, tiles) of every loop, in the running layout's loop order.</summary>
	public float[] Phases = new float[0];
}

/// <summary>The host's answer to a client's <c>sushi.site</c> request: the restaurant as the belt rules see it, plus the coins.</summary>
public sealed class SushiSiteSnapshot
{
	public SushiSite Site;

	/// <summary>Restaurant coins, null when unknown.</summary>
	public int? Balance;

	/// <summary>The host's running track when the snapshot was taken.</summary>
	public uint TrackHash;
}

/// <summary>
/// Wire formats of the WP16 sushi topics (pure C#, offline tested). Every payload starts with a versioned prefix; a decode of
/// anything else fails (another mod version: the caller ignores it). Numbers use the invariant culture.
/// <list type="bullet">
/// <item><c>sushi.track</c> (host push): <c>st1|SU1:…</c> (<see cref="SushiCodec"/>).</item>
/// <item><c>sushi.phase</c> (host push): <c>sp1|seq|running|slow|fastMul|hash|p0,p1,…</c>.</item>
/// <item><c>sushi.apply</c> (client request): <c>sa1|baseHash|SU1:…</c>; reply payload <c>sr1|net|doors|SU1:…</c> (coins charged, doors turned into hatches, the applied track).</item>
/// <item><c>sushi.site</c> (client request, empty payload): reply <c>ss1|balance|hash|entrance|x0,y0,w,h|cells|edges|street</c>.</item>
/// </list>
/// </summary>
public static class SushiWire
{
	public const string TrackPrefix = "st1|";

	public const string PhasePrefix = "sp1|";

	public const string ApplyPrefix = "sa1|";

	public const string ApplyResultPrefix = "sr1|";

	public const string SitePrefix = "ss1|";

	/// <summary>Largest site a snapshot carries (cells); a bigger bounding box is refused (no snapshot).</summary>
	public const int MaxSiteCells = 80 * 80;

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	// ---------------------------------------------------------------- hash

	/// <summary>FNV-1a of the canonical track text (equal tracks, equal hash; the empty track hashes too).</summary>
	public static uint Hash(SushiTrack track) => Fnv1a(SushiCodec.Encode(track ?? new SushiTrack()));

	public static uint Fnv1a(string s)
	{
		unchecked
		{
			uint h = 2166136261u;
			foreach (char c in s ?? "")
			{
				h ^= c;
				h *= 16777619u;
			}
			return h;
		}
	}

	public static string Hex(uint v) => v.ToString("x8", Inv);

	public static bool TryHex(string s, out uint v) => uint.TryParse(s, NumberStyles.HexNumber, Inv, out v);

	private static string F(float v) => v.ToString("0.####", Inv);

	private static bool TryF(string s, out float v) => float.TryParse(s, NumberStyles.Float, Inv, out v) && !float.IsNaN(v) && !float.IsInfinity(v);

	// ---------------------------------------------------------------- sushi.track

	public static string EncodeTrack(SushiTrack track) => TrackPrefix + SushiCodec.Encode(track ?? new SushiTrack());

	public static bool TryDecodeTrack(string payload, out SushiTrack track)
	{
		track = null;
		if (payload == null || !payload.StartsWith(TrackPrefix, StringComparison.Ordinal))
		{
			return false;
		}
		return SushiCodec.TryDecode(payload.Substring(TrackPrefix.Length), out track, out _);
	}

	// ---------------------------------------------------------------- sushi.phase

	public static string EncodePhase(SushiPhaseMessage m)
	{
		StringBuilder sb = new StringBuilder(PhasePrefix);
		sb.Append(m.Seq.ToString(Inv)).Append('|');
		sb.Append(m.Running ? '1' : '0').Append('|');
		sb.Append(F(m.Slow)).Append('|');
		sb.Append(F(m.FastMul)).Append('|');
		sb.Append(Hex(m.TrackHash)).Append('|');
		float[] phases = m.Phases ?? new float[0];
		for (int i = 0; i < phases.Length; i++)
		{
			if (i > 0)
			{
				sb.Append(',');
			}
			sb.Append(F(phases[i]));
		}
		return sb.ToString();
	}

	public static bool TryDecodePhase(string payload, out SushiPhaseMessage m)
	{
		m = null;
		if (payload == null || !payload.StartsWith(PhasePrefix, StringComparison.Ordinal))
		{
			return false;
		}
		string[] f = payload.Substring(PhasePrefix.Length).Split('|');
		if (f.Length != 6 || !long.TryParse(f[0], NumberStyles.Integer, Inv, out long seq) || (f[1] != "0" && f[1] != "1") || !TryF(f[2], out float slow) || !TryF(f[3], out float mul) || !TryHex(f[4], out uint hash))
		{
			return false;
		}
		List<float> phases = new List<float>();
		if (f[5].Length > 0)
		{
			foreach (string p in f[5].Split(','))
			{
				if (!TryF(p, out float v))
				{
					return false;
				}
				phases.Add(v);
			}
		}
		m = new SushiPhaseMessage { Seq = seq, Running = f[1] == "1", Slow = slow, FastMul = mul, TrackHash = hash, Phases = phases.ToArray() };
		return true;
	}

	// ---------------------------------------------------------------- sushi.apply

	public static string EncodeApply(uint baseHash, SushiTrack track) => ApplyPrefix + Hex(baseHash) + "|" + SushiCodec.Encode(track ?? new SushiTrack());

	public static bool TryDecodeApply(string payload, out uint baseHash, out SushiTrack track)
	{
		baseHash = 0;
		track = null;
		if (payload == null || !payload.StartsWith(ApplyPrefix, StringComparison.Ordinal))
		{
			return false;
		}
		string body = payload.Substring(ApplyPrefix.Length);
		int bar = body.IndexOf('|');
		return bar > 0 && TryHex(body.Substring(0, bar), out baseHash) && SushiCodec.TryDecode(body.Substring(bar + 1), out track, out _);
	}

	public static string EncodeApplyResult(int net, int doors, SushiTrack applied) => ApplyResultPrefix + net.ToString(Inv) + "|" + doors.ToString(Inv) + "|" + SushiCodec.Encode(applied ?? new SushiTrack());

	public static bool TryDecodeApplyResult(string payload, out int net, out int doors, out SushiTrack applied)
	{
		net = 0;
		doors = 0;
		applied = null;
		if (payload == null || !payload.StartsWith(ApplyResultPrefix, StringComparison.Ordinal))
		{
			return false;
		}
		string[] f = payload.Substring(ApplyResultPrefix.Length).Split(new[] { '|' }, 3);
		return f.Length == 3 && int.TryParse(f[0], NumberStyles.Integer, Inv, out net) && int.TryParse(f[1], NumberStyles.Integer, Inv, out doors) && SushiCodec.TryDecode(f[2], out applied, out _);
	}

	// ---------------------------------------------------------------- sushi.site

	private static readonly SushiEdgeKind[] Kinds = { SushiEdgeKind.Open, SushiEdgeKind.Wall, SushiEdgeKind.Hatch, SushiEdgeKind.Door, SushiEdgeKind.FrontDoor };

	private const string KindLetters = "owhdf";

	/// <summary>
	/// Site snapshot. Cells (row by row from (x0, y0), x fastest, comma separated): empty = not part of the site, else
	/// <c>i</c>/<c>o</c> (indoor / outdoor) + <c>*</c> when occupied + the room id (base 10, may be negative). Edges: explicit
	/// edges <c>ax,ay,bx,by,k</c> (k = o w h d f) separated by ';'. Street path: <c>x,y</c> separated by ';'. Null when the site
	/// is bigger than <see cref="MaxSiteCells"/>.
	/// </summary>
	public static string EncodeSite(SushiSiteSnapshot snap)
	{
		SushiSite site = snap?.Site ?? new SushiSite();
		StringBuilder sb = new StringBuilder(SitePrefix);
		sb.Append(snap?.Balance.HasValue == true ? snap.Balance.Value.ToString(Inv) : "-").Append('|');
		sb.Append(Hex(snap?.TrackHash ?? 0)).Append('|');
		if (site.EntranceInside.HasValue && site.EntranceOutside.HasValue)
		{
			SushiTile a = site.EntranceInside.Value;
			SushiTile b = site.EntranceOutside.Value;
			sb.Append(a.X.ToString(Inv)).Append(',').Append(a.Y.ToString(Inv)).Append(',').Append(b.X.ToString(Inv)).Append(',').Append(b.Y.ToString(Inv));
		}
		else
		{
			sb.Append('-');
		}
		sb.Append('|');
		int x0 = 0, y0 = 0, w = 0, h = 0;
		if (site.TileCount > 0)
		{
			int x1 = int.MinValue, y1 = int.MinValue;
			x0 = int.MaxValue;
			y0 = int.MaxValue;
			foreach (SushiTile t in site.Tiles)
			{
				x0 = Math.Min(x0, t.X);
				y0 = Math.Min(y0, t.Y);
				x1 = Math.Max(x1, t.X);
				y1 = Math.Max(y1, t.Y);
			}
			w = x1 - x0 + 1;
			h = y1 - y0 + 1;
		}
		if ((long)w * h > MaxSiteCells)
		{
			return null;
		}
		sb.Append(x0.ToString(Inv)).Append(',').Append(y0.ToString(Inv)).Append(',').Append(w.ToString(Inv)).Append(',').Append(h.ToString(Inv)).Append('|');
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				if (x + y > 0)
				{
					sb.Append(',');
				}
				if (site.TryGet(new SushiTile(x0 + x, y0 + y), out SushiSiteTile info))
				{
					sb.Append(info.Indoor ? 'i' : 'o');
					if (info.Occupied)
					{
						sb.Append('*');
					}
					sb.Append(info.Room.ToString(Inv));
				}
			}
		}
		sb.Append('|');
		bool first = true;
		foreach (KeyValuePair<SushiEdge, SushiEdgeKind> e in site.ExplicitEdges)
		{
			if (!first)
			{
				sb.Append(';');
			}
			first = false;
			sb.Append(e.Key.A.X.ToString(Inv)).Append(',').Append(e.Key.A.Y.ToString(Inv)).Append(',').Append(e.Key.B.X.ToString(Inv)).Append(',').Append(e.Key.B.Y.ToString(Inv)).Append(',').Append(KindLetters[Array.IndexOf(Kinds, e.Value)]);
		}
		sb.Append('|');
		first = true;
		foreach (SushiTile t in site.StreetPath)
		{
			if (!first)
			{
				sb.Append(';');
			}
			first = false;
			sb.Append(t.X.ToString(Inv)).Append(',').Append(t.Y.ToString(Inv));
		}
		return sb.ToString();
	}

	public static bool TryDecodeSite(string payload, out SushiSiteSnapshot snap)
	{
		snap = null;
		try
		{
			return DecodeSite(payload, out snap);
		}
		catch (Exception)
		{
			snap = null;
			return false;
		}
	}

	private static bool TryInts(string s, int count, out int[] values)
	{
		values = null;
		string[] f = s.Split(',');
		if (f.Length != count)
		{
			return false;
		}
		values = new int[count];
		for (int i = 0; i < count; i++)
		{
			if (!int.TryParse(f[i], NumberStyles.Integer, Inv, out values[i]))
			{
				return false;
			}
		}
		return true;
	}

	private static bool DecodeSite(string payload, out SushiSiteSnapshot snap)
	{
		snap = null;
		if (payload == null || !payload.StartsWith(SitePrefix, StringComparison.Ordinal))
		{
			return false;
		}
		string[] f = payload.Substring(SitePrefix.Length).Split('|');
		if (f.Length != 7)
		{
			return false;
		}
		int? balance = null;
		if (f[0] != "-")
		{
			if (!int.TryParse(f[0], NumberStyles.Integer, Inv, out int b))
			{
				return false;
			}
			balance = b;
		}
		if (!TryHex(f[1], out uint hash) || !TryInts(f[3], 4, out int[] box) || box[2] < 0 || box[3] < 0 || (long)box[2] * box[3] > MaxSiteCells)
		{
			return false;
		}
		SushiSite site = new SushiSite();
		int w = box[2], h = box[3];
		string[] cells = w * h == 0 ? new string[0] : f[4].Split(',');
		if (cells.Length != w * h)
		{
			return false;
		}
		for (int i = 0; i < cells.Length; i++)
		{
			string c = cells[i];
			if (c.Length == 0)
			{
				continue;
			}
			if (c[0] != 'i' && c[0] != 'o')
			{
				return false;
			}
			bool occupied = c.Length > 1 && c[1] == '*';
			string room = c.Substring(occupied ? 2 : 1);
			if (!int.TryParse(room, NumberStyles.Integer, Inv, out int roomId))
			{
				return false;
			}
			site.SetTile(new SushiTile(box[0] + i % w, box[1] + i / w), c[0] == 'i', roomId, occupied);
		}
		if (f[5].Length > 0)
		{
			foreach (string e in f[5].Split(';'))
			{
				string[] p = e.Split(',');
				if (p.Length != 5 || p[4].Length != 1 || KindLetters.IndexOf(p[4][0]) < 0 || !TryInts(string.Join(",", p, 0, 4), 4, out int[] v))
				{
					return false;
				}
				site.SetEdge(new SushiTile(v[0], v[1]), new SushiTile(v[2], v[3]), Kinds[KindLetters.IndexOf(p[4][0])]);
			}
		}
		if (f[2] != "-")
		{
			if (!TryInts(f[2], 4, out int[] en))
			{
				return false;
			}
			site.SetEntrance(new SushiTile(en[0], en[1]), new SushiTile(en[2], en[3]));
		}
		if (f[6].Length > 0)
		{
			foreach (string s in f[6].Split(';'))
			{
				if (!TryInts(s, 2, out int[] v))
				{
					return false;
				}
				site.StreetPath.Add(new SushiTile(v[0], v[1]));
			}
		}
		snap = new SushiSiteSnapshot { Site = site, Balance = balance, TrackHash = hash };
		return true;
	}
}
