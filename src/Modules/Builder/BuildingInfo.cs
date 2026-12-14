using System;
using System.Linq;
using Kitchen;
using Kitchen.Layouts;
using UnityEngine;

namespace RestaurantFreeBuild;

/// <summary>
/// Public, read-only size of the local restaurant (host and clients alike, from the local
/// <c>LayoutView</c> blueprint). Meant for other features such as a camera that frames the
/// building. Coordinates are layout tiles = world x/z of the restaurant (its view sits at the
/// world origin). <see cref="Changed"/> fires on the main thread whenever any value changes
/// (apply, undo all, another player's change, loading a restaurant, leaving it).
/// </summary>
public static class BuildingInfo
{
	private static string Signature = "";

	private static float LastPoll = -100f;

	/// <summary>True while a restaurant layout is known.</summary>
	public static bool Valid { get; private set; }

	/// <summary>Whole lot (indoor + outdoor tiles), inclusive tile coordinates.</summary>
	public static Lot Lot { get; private set; } = new Lot(0, 0, -1, -1);

	/// <summary>Bounding rectangle of the indoor tiles, inclusive tile coordinates.</summary>
	public static Lot Indoor { get; private set; } = new Lot(0, 0, -1, -1);

	/// <summary>Lot size in tiles (the X / Y numbers of the size panel).</summary>
	public static int Width => Valid ? Lot.Width : 0;

	public static int Height => Valid ? Lot.Height : 0;

	/// <summary>Indoor bounding box size in tiles.</summary>
	public static int IndoorWidth => Valid ? Indoor.Width : 0;

	public static int IndoorHeight => Valid ? Indoor.Height : 0;

	/// <summary>World-space bounds of the indoor area (tile edges, y = 0..3).</summary>
	public static Bounds IndoorWorldBounds => ToWorld(Indoor);

	/// <summary>World-space bounds of the whole lot (tile edges, y = 0..3).</summary>
	public static Bounds LotWorldBounds => ToWorld(Lot);

	/// <summary>Raised when the building size or position changes.</summary>
	public static event Action Changed;

	private static Bounds ToWorld(Lot l)
	{
		if (!Valid || l.IsEmpty)
		{
			return default(Bounds);
		}
		Vector3 min = new Vector3(l.MinX - 0.5f, 0f, l.MinY - 0.5f);
		Vector3 max = new Vector3(l.MaxX + 0.5f, 3f, l.MaxY + 0.5f);
		Bounds b = default(Bounds);
		b.SetMinMax(min, max);
		return b;
	}

	/// <summary>Recomputes from a blueprint (null = no restaurant) and fires <see cref="Changed"/> if needed.</summary>
	public static void Update(LayoutBlueprint bp)
	{
		bool valid = bp != null && bp.Tiles.Count > 0 && bp.Tiles.Values.Any(Editing.Interior);
		Lot lot = valid ? Shape.LotOf(bp) : new Lot(0, 0, -1, -1);
		Lot indoor = valid ? Shape.IndoorLot(bp) : new Lot(0, 0, -1, -1);
		string sig = valid + "|" + lot + "|" + indoor;
		if (sig == Signature)
		{
			return;
		}
		Signature = sig;
		Valid = valid;
		Lot = lot;
		Indoor = indoor;
		Debug.Log("[FreeBuild] Building size " + (valid ? ("lot " + lot + ", indoor " + indoor) : "unknown"));
		try
		{
			Changed?.Invoke();
		}
		catch (Exception ex)
		{
			Debug.LogException(ex);
		}
	}

	/// <summary>Cheap poll (once a second) of the local restaurant view; called from the per-frame tick.</summary>
	internal static void Poll()
	{
		if (Time.unscaledTime - LastPoll < 1f)
		{
			return;
		}
		LastPoll = Time.unscaledTime;
		LayoutView view = LayoutViews.FindRestaurant();
		Update(view?.Builder?.Blueprint);
	}
}
