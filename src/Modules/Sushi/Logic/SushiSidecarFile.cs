using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PlateUpQoL.Core.Settings;
using PlateUpQoL.Sushi.Geometry;

namespace PlateUpQoL.Sushi.Logic;

/// <summary>
/// The belt side file (design §H 存档 "旁路"): <c>PlateUpQoL/sushi/restaurant-&lt;seed&gt;.json</c>, written by the host in
/// BeforeSaving and read in AfterLoading, never inside the save (no new save component: the proxies and carriers are
/// CDoNotPersist). One snapshot per saved day (the save of a day restores that day's belt; the closest earlier day otherwise),
/// the last <see cref="Keep" /> days kept, like the desks side file. Food on the belt is never stored (vanilla empties every
/// holder overnight).
/// </summary>
public sealed class SushiSidecarFile
{
	public const int Format = 1;

	public const int Keep = 4;

	public sealed class Snapshot
	{
		public int Day;

		/// <summary><see cref="SushiCodec" /> text of the applied track.</summary>
		public string Track = SushiCodec.Prefix;
	}

	public string Fingerprint = "";

	public readonly List<Snapshot> Snapshots = new List<Snapshot>();

	public static string FileNameFor(string fingerprint)
	{
		StringBuilder sb = new StringBuilder();
		foreach (char ch in fingerprint ?? "")
		{
			sb.Append(char.IsLetterOrDigit(ch) && ch < 128 || ch == '-' || ch == '_' ? ch : '_');
		}
		if (sb.Length == 0)
		{
			sb.Append("unknown");
		}
		return "restaurant-" + sb + ".json";
	}

	/// <summary>Replaces the snapshot of the same day and keeps the <see cref="Keep" /> latest days.</summary>
	public void Put(int day, SushiTrack track)
	{
		Snapshots.RemoveAll(s => s.Day == day);
		Snapshots.Add(new Snapshot { Day = day, Track = SushiCodec.Encode(track ?? new SushiTrack()) });
		Snapshots.Sort((a, b) => b.Day.CompareTo(a.Day));
		while (Snapshots.Count > Keep)
		{
			Snapshots.RemoveAt(Snapshots.Count - 1);
		}
	}

	/// <summary>
	/// The track saved for <paramref name="day" />, else the latest earlier day (a reload of an older save must not get a belt
	/// built later), else null. A snapshot that does not decode counts as missing.
	/// </summary>
	public SushiTrack Pick(int day)
	{
		Snapshot best = null;
		foreach (Snapshot s in Snapshots)
		{
			if (s.Day <= day && (best == null || s.Day > best.Day))
			{
				best = s;
			}
		}
		if (best == null)
		{
			return null;
		}
		return SushiCodec.TryDecode(best.Track, out SushiTrack t, out _) ? t : null;
	}

	public string ToJson()
	{
		List<object> snaps = new List<object>();
		foreach (Snapshot s in Snapshots)
		{
			snaps.Add(new Dictionary<string, object>
			{
				["day"] = (long)s.Day,
				["track"] = s.Track ?? SushiCodec.Prefix
			});
		}
		Dictionary<string, object> root = new Dictionary<string, object>
		{
			["format"] = (long)Format,
			["fingerprint"] = Fingerprint ?? "",
			["snapshots"] = snaps
		};
		return MiniJson.Serialize(root, pretty: true);
	}

	/// <summary>Parses <see cref="ToJson" /> output; null when it is not a sushi side file of a known format.</summary>
	public static SushiSidecarFile FromJson(string json)
	{
		if (!MiniJson.TryParseObject(json, out Dictionary<string, object> root))
		{
			return null;
		}
		if (!root.TryGetValue("format", out object f) || !(f is long fmt) || fmt != Format)
		{
			return null;
		}
		SushiSidecarFile file = new SushiSidecarFile
		{
			Fingerprint = root.TryGetValue("fingerprint", out object fp) ? fp as string ?? "" : ""
		};
		if (root.TryGetValue("snapshots", out object list) && list is List<object> items)
		{
			foreach (object o in items)
			{
				if (o is Dictionary<string, object> d && d.TryGetValue("day", out object dv) && dv is long day && d.TryGetValue("track", out object tv) && tv is string track)
				{
					file.Snapshots.Add(new Snapshot { Day = (int)day, Track = track });
				}
			}
		}
		file.Snapshots.Sort((a, b) => b.Day.CompareTo(a.Day));
		return file;
	}

	public override string ToString() => Fingerprint + ": " + Snapshots.Count + " snapshots" + (Snapshots.Count > 0 ? " (days " + string.Join(",", Snapshots.ConvertAll(s => s.Day.ToString(CultureInfo.InvariantCulture))) + ")" : "");
}
