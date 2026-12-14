using System;

namespace PlateUpQoL.Builder;

/// <summary>
/// WP09 (design §I3, user U2 "上限 32 + 新开局外圈 +4；>32 只做实验开关"): pure rules of the lot size. Offline-tested
/// (tests/Builder/PointerMathTests); the game side reads them through <see cref="Shape.MaxSize"/> and <see cref="StartPadding"/>.
/// </summary>
public static class MapRules
{
	/// <summary>Largest lot of the vanilla room-layout texture (<c>LayoutMapGenerator.GenerateFor</c>: fixed 32×32 "_RoomLayout").</summary>
	public const int TextureLimit = 32;

	/// <summary>Default lot limit (F1 builder.map.maxSize; was the hard-coded 30).</summary>
	public const int DefaultMaxSize = 32;

	/// <summary>Choices of builder.map.maxSize; above <see cref="TextureLimit"/> = experimental (indoor / outdoor shading and the rain
	/// mask only cover the central 32×32 tiles: the vanilla shader maps the texture at a fixed scale).</summary>
	public static readonly string[] MaxSizeChoices = { "30", "32", "48", "64" };

	/// <summary>Rooms the vanilla decor map holds (<c>LayoutDecorMap</c>, FixedList): more rooms lose wallpaper / floor decor.</summary>
	public const int DecorRoomLimit = 15;

	/// <summary>Lot limit of a choice value (unknown / unparsable = <see cref="DefaultMaxSize"/>).</summary>
	public static int MaxSizeOf(string choice)
	{
		if (choice != null && int.TryParse(choice, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int v) && Array.IndexOf(MaxSizeChoices, choice) >= 0)
		{
			return v;
		}
		return DefaultMaxSize;
	}

	public static bool Experimental(int maxSize) => maxSize > TextureLimit;

	/// <summary>True when a lot is larger than the room-layout texture (experimental sizes only).</summary>
	public static bool BeyondTexture(int width, int height) => width > TextureLimit || height > TextureLimit;

	public static bool TooManyRooms(int rooms) => rooms > DecorRoomLimit;

	/// <summary>
	/// New-restaurant padding: <paramref name="pad"/> outdoor tiles on the left, right and back; the street side (min y) never
	/// moves. Capped by <paramref name="maxSize"/> (width split evenly, the odd tile to the right). Returns false when nothing grows.
	/// </summary>
	public static bool Pad(int minX, int minY, int maxX, int maxY, int pad, int maxSize, out int nMinX, out int nMinY, out int nMaxX, out int nMaxY)
	{
		nMinX = minX;
		nMinY = minY;
		nMaxX = maxX;
		nMaxY = maxY;
		if (pad <= 0 || maxX < minX || maxY < minY)
		{
			return false;
		}
		int width = maxX - minX + 1;
		int height = maxY - minY + 1;
		int growX = Math.Max(0, Math.Min(2 * pad, maxSize - width));
		int left = growX / 2;
		int right = growX - left;
		int back = Math.Max(0, Math.Min(pad, maxSize - height));
		nMinX = minX - left;
		nMaxX = maxX + right;
		nMaxY = maxY + back;
		return growX > 0 || back > 0;
	}
}
