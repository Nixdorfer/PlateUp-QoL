using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Builder;

/// <summary>
/// WP09 (design §I2, user U-I2 "两房连通统一地板，大房间为准"): pure rules of the merged-room floor. When an edit opens two or more
/// old rooms into one enclosed area, the whole area takes the floor of the old room with the most tiles (tie: smaller room id).
/// Ints only (room ids, room / floor types as ints), so it is tested offline (tests/Builder/PointerMathTests). Used by
/// <see cref="RoomPartition.Normalize"/> (tiles) and <see cref="RoomPartition.SyncDecor"/> (wallpaper / floor decor).
/// </summary>
public static class RoomMerge
{
	/// <summary>
	/// The dominant old room of an enclosed area given the old room id of each of its tiles: most tiles, tie = smaller id.
	/// Null when the area holds fewer than two old rooms (nothing was merged: the area keeps every tile's floor).
	/// </summary>
	public static int? Dominant(IEnumerable<int> oldIds)
	{
		Dictionary<int, int> counts = new Dictionary<int, int>();
		foreach (int id in oldIds)
		{
			counts[id] = counts.TryGetValue(id, out int n) ? n + 1 : 1;
		}
		if (counts.Count < 2)
		{
			return null;
		}
		return counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key).First().Key;
	}

	/// <summary>
	/// The most common value (floor / room type of the dominant room's tiles); a tie prefers <paramref name="preferred"/>, then the
	/// smaller value. <paramref name="preferred"/> when empty.
	/// </summary>
	public static int Majority(IEnumerable<int> values, int preferred)
	{
		Dictionary<int, int> counts = new Dictionary<int, int>();
		foreach (int v in values)
		{
			counts[v] = counts.TryGetValue(v, out int n) ? n + 1 : 1;
		}
		if (counts.Count == 0)
		{
			return preferred;
		}
		return counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key == preferred ? 0 : 1).ThenBy(c => c.Key).First().Key;
	}

	/// <summary>
	/// Plan of one enclosed area: <paramref name="tiles"/> = (old room id, current visual floor) per tile. Returns false when
	/// nothing merges (fewer than two old rooms); otherwise the dominant old room and the floor every tile of the area gets
	/// (majority floor of the dominant room's own tiles; tie = <paramref name="naturalFloor"/> of the dominant room).
	/// </summary>
	public static bool Plan(IReadOnlyList<(int oldId, int floor)> tiles, Func<int, int> naturalFloor, out int dominant, out int floor)
	{
		dominant = 0;
		floor = 0;
		int? d = Dominant(tiles.Select(t => t.oldId));
		if (!d.HasValue)
		{
			return false;
		}
		int dom = d.Value;
		dominant = dom;
		floor = Majority(tiles.Where(t => t.oldId == dom).Select(t => t.floor), naturalFloor(dom));
		return true;
	}

	/// <summary>
	/// Decor to keep for a merged room (per material): the dominant old room's decor (0 = none, i.e. the default look; then every
	/// other old room's decor of that material is dropped too). <paramref name="decorOf"/> = old room id → decor id (absent = none).
	/// </summary>
	public static int MergedDecor(int dominant, IReadOnlyDictionary<int, int> decorOf)
	{
		return decorOf != null && decorOf.TryGetValue(dominant, out int id) ? id : 0;
	}
}
