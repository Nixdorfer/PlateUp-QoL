using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using PlateUpQoL.Sushi.Geometry;
using PlateUpQoL.Sushi.Geometry.Game;
using Unity.Entities;

namespace PlateUpQoL.Sushi.SelfTest;

/// <summary>
/// Where the sushi self-tests lay their 8-tile test ring on a random night-0 restaurant. Rings 2 x 4 / 4 x 2 first (a 3 x 3
/// ring encloses its middle tile, which the belt rules refuse unless that tile is blocked anyway), then 3 x 3. When no free
/// spot passes the full belt rules, a spot that passes the hard rules apart from occupancy is cleared: the appliances on the
/// ring and on the tiles around it are removed (the test's own fresh run; run.sh restores the saves afterwards), then the
/// full rules are checked again on the live restaurant.
/// </summary>
internal static class SushiTestSpots
{
	public static readonly (int w, int h)[] Shapes = { (2, 4), (4, 2), (3, 3) };

	/// <summary>Rings tried per run when clearing (each clearing re-reads the live restaurant).</summary>
	public const int MaxClears = 6;

	public static IEnumerable<(SushiTrack track, int x0, int y0, int x1, int y1)> Candidates(SushiSite site)
	{
		List<SushiTile> indoor = site.Tiles.Where(site.Indoor).OrderBy(t => t.Y).ThenBy(t => t.X).ToList();
		foreach ((int w, int h) in Shapes)
		{
			foreach (SushiTile t in indoor)
			{
				yield return (SushiDraft.Rectangle(t.X, t.Y, t.X + w - 1, t.Y + h - 1, clockwise: false, SushiSide.Right), t.X, t.Y, t.X + w - 1, t.Y + h - 1);
			}
		}
	}

	/// <summary>The ring passes every rule except "occupied" (no walls / doors / entrance / street / outdoors).</summary>
	public static bool HardOkIgnoringAppliances(SushiTrack track, SushiSite site)
	{
		SushiValidation v = SushiRules.Validate(track, site, new SushiRuleOptions { CheckReachability = false, CheckAppliances = false });
		return v.DoorsToHatch.Count == 0 && v.Problems.All(p => p.Code == SushiProblemCode.Occupied);
	}

	/// <summary>The ring's tiles and the 8 tiles around each of them.</summary>
	public static HashSet<SushiTile> Area(SushiTrack track)
	{
		HashSet<SushiTile> area = new HashSet<SushiTile>();
		foreach (SushiTile t in track.Tiles)
		{
			for (int dx = -1; dx <= 1; dx++)
			{
				for (int dy = -1; dy <= 1; dy++)
				{
					area.Add(new SushiTile(t.X + dx, t.Y + dy));
				}
			}
		}
		return area;
	}

	/// <summary>Occupied tiles a clearing of this ring would empty.</summary>
	public static int Cost(SushiTrack track, SushiSite site) => Area(track).Count(t => site.Indoor(t) && site.Occupied(t));

	/// <summary>Removes every appliance (default layer, not the belt's own) on the ring and around it; returns how many.</summary>
	public static int Clear(EntityManager em, TileManager tiles, SushiTrack track, Func<Entity, bool> own)
	{
		int n = 0;
		foreach (SushiTile t in Area(track))
		{
			IntVector3 at = new IntVector3(t.X, 0, t.Y);
			Entity e = tiles.GetOccupant(at, SushiSiteReader.BlockingLayer);
			if (e == Entity.Null || !em.Exists(e) || own(e) || em.HasComponent<CPlayer>(e))
			{
				continue;
			}
			if (em.HasComponent<CItemHolder>(e))
			{
				Entity held = em.GetComponentData<CItemHolder>(e).HeldItem;
				if (held != Entity.Null && em.Exists(held))
				{
					em.DestroyEntity(held);
				}
			}
			tiles.SetOccupant(at, Entity.Null);
			em.DestroyEntity(e);
			n++;
		}
		return n;
	}

	/// <summary>Why no ring fitted: the first problem of every candidate, counted by rule (FAIL detail).</summary>
	public static string Why(SushiSite site)
	{
		Dictionary<string, int> count = new Dictionary<string, int>();
		int total = 0;
		foreach ((SushiTrack track, _, _, _, _) in Candidates(site))
		{
			total++;
			SushiValidation v = SushiRules.Validate(track, site);
			string k = v.Ok ? "ok-but-no-side-tile" : v.First.Code.ToString();
			count[k] = count.TryGetValue(k, out int c) ? c + 1 : 1;
		}
		return total + " candidates, " + site.Tiles.Count(site.Indoor) + " indoor tiles: " + string.Join(", ", count.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + " " + kv.Value));
	}
}
