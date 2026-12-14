using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Builder;

public static class ConstructionCosts
{
	/// <summary>F1 → Builder → Layout editor → Charge for construction (host value; was PlayerPrefs FreeBuild.Costs).</summary>
	public static bool Enabled => global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.ChargeCosts?.Value ?? false;

	public static void Toggle()
	{
		Set(!Enabled);
	}

	public static void Set(bool enabled)
	{
		global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.ChargeCosts?.Set(enabled);
	}

	/// <summary>Gives coins back (used by "Undo all" for tonight's construction spending).</summary>
	public static void Refund(EntityManager em, int amount)
	{
		if (amount <= 0)
		{
			return;
		}
		using EntityQuery entityQuery = em.CreateEntityQuery(typeof(SMoney));
		if (entityQuery.CalculateEntityCount() != 1)
		{
			return;
		}
		SMoney singleton = entityQuery.GetSingleton<SMoney>();
		singleton.Amount += amount;
		entityQuery.SetSingleton(singleton);
	}

	public static int Price(FeatureType type)
	{
		return type switch
		{
			FeatureType.Hatch => 20, 
			FeatureType.Door => 20, 
			(FeatureType)19001 => 10, 
			_ => 5, 
		};
	}

	public static FeatureType Edge(LayoutBlueprint bp, LayoutPosition a, LayoutPosition b)
	{
		Feature feature = Editing.Find(bp, a, b);
		if (feature != null)
		{
			return feature.Type;
		}
		if (bp[a].ID != bp[b].ID)
		{
			return (FeatureType)19001;
		}
		return (FeatureType)19002;
	}

	/// <summary>Floor paint per tile.</summary>
	public const int FloorPrice = 2;

	/// <summary>Outdoor tile made indoor (priced like building a wall).</summary>
	public const int IndoorTilePrice = 10;

	/// <summary>Indoor tile made outdoor (priced like a removal).</summary>
	public const int OutdoorTilePrice = 5;

	/// <summary>Moving the entrance (priced like a door).</summary>
	public const int EntrancePrice = 20;

	/// <summary>Every tile added to the lot when enlarging the building (priced like floor); shrinking is free.</summary>
	public const int LandTilePrice = 2;

	/// <summary>
	/// Net price of turning <paramref name="before"/> into <paramref name="after"/>: changed interior
	/// edges (by the new edge type), floor paint, indoor/outdoor tiles, lot growth and the entrance.
	/// Outer walls are free: they follow the indoor area.
	/// </summary>
	public static int Quote(LayoutBlueprint before, LayoutBlueprint after)
	{
		if (before == null || after == null)
		{
			return 0;
		}
		int num = 0;
		checked
		{
			foreach (KeyValuePair<LayoutPosition, Room> t in after.Tiles)
			{
				bool had = before.Tiles.TryGetValue(t.Key, out Room old);
				bool was = had && Editing.Interior(old);
				bool now = Editing.Interior(t.Value);
				if (!had)
				{
					num += LandTilePrice;
				}
				if (now && !was)
				{
					num += IndoorTilePrice;
				}
				else if (was && !now)
				{
					num += OutdoorTilePrice;
				}
				else if (now && Floors.Get(before, t.Key) != Floors.Get(after, t.Key))
				{
					num += FloorPrice;
				}
			}
			foreach (KeyValuePair<LayoutPosition, Room> t in before.Tiles)
			{
				if (Editing.Interior(t.Value) && !after.Tiles.ContainsKey(t.Key))
				{
					num += OutdoorTilePrice;
				}
			}
			foreach (EditTarget e in EditOps.InteriorEdges(after))
			{
				FeatureType type = Edge(after, e.A, e.B);
				if (Editing.EditableEdge(before, e.A, e.B))
				{
					if (Edge(before, e.A, e.B) != type)
					{
						num += Price(type);
					}
				}
				else if (type != Editing.Passage)
				{
					num += Price(type);
				}
			}
			bool hasB = Shape.TryEntrance(before, out LayoutPosition bi, out LayoutPosition bo);
			bool hasA = Shape.TryEntrance(after, out LayoutPosition ai, out LayoutPosition ao);
			if (hasA && (!hasB || bi != ai || bo != ao))
			{
				num += EntrancePrice;
			}
			return num;
		}
	}

	public static int? Balance(EntityManager em)
	{
		using EntityQuery entityQuery = em.CreateEntityQuery(typeof(SMoney));
		return (entityQuery.CalculateEntityCount() == 1) ? new int?(entityQuery.GetSingleton<SMoney>().Amount) : ((int?)null);
	}

	public static void Commit(EntityManager em, int cost, Action apply)
	{
		if (cost < 0)
		{
			throw new ArgumentOutOfRangeException("cost");
		}
		if (cost == 0)
		{
			apply();
			return;
		}
		using EntityQuery entityQuery = em.CreateEntityQuery(typeof(SMoney));
		if (entityQuery.CalculateEntityCount() != 1)
		{
			throw new InvalidOperationException("Баланс ресторана ещё не готов.");
		}
		SMoney singleton = entityQuery.GetSingleton<SMoney>();
		if (singleton.Amount < cost)
		{
			throw new InvalidOperationException("Недостаточно монет. Нужно: " + cost);
		}
		singleton.Amount -= cost;
		entityQuery.SetSingleton(singleton);
		checked
		{
			try
			{
				apply();
			}
			catch
			{
				singleton = entityQuery.GetSingleton<SMoney>();
				singleton.Amount += cost;
				entityQuery.SetSingleton(singleton);
				throw;
			}
		}
	}

	public static void RunTests()
	{
		LayoutPosition layoutPosition = new LayoutPosition(0, 0);
		LayoutPosition layoutPosition2 = new LayoutPosition(1, 0);
		LayoutBlueprint layoutBlueprint = new LayoutBlueprint();
		layoutBlueprint[layoutPosition] = new Room(1, RoomType.Dining);
		layoutBlueprint[layoutPosition2] = new Room(1, RoomType.Dining);
		LayoutBlueprint layoutBlueprint2 = new LayoutBlueprint(layoutBlueprint);
		Editing.Set(layoutBlueprint2, layoutPosition, layoutPosition2, FeatureType.Door);
		Floors.Set(layoutBlueprint2, layoutPosition, RoomType.Kitchen);
		if (Quote(layoutBlueprint, layoutBlueprint2) != 22 || Quote(layoutBlueprint, layoutBlueprint) != 0)
		{
			throw new Exception("Incorrect net construction price");
		}
		Editing.Set(layoutBlueprint2, layoutPosition, layoutPosition2, (FeatureType)19002);
		Floors.Set(layoutBlueprint2, layoutPosition, RoomType.Dining);
		if (Quote(layoutBlueprint, layoutBlueprint2) != 0)
		{
			throw new Exception("Reverted draft charged");
		}
		using (World world = new World("FreeBuild isolated economy test"))
		{
			EntityManager entityManager = world.EntityManager;
			Entity entity = entityManager.CreateEntity(typeof(SMoney));
			entityManager.SetComponentData(entity, new SMoney
			{
				Amount = 30
			});
			bool ran = false;
			Commit(entityManager, 22, delegate
			{
				ran = true;
			});
			if (!ran || Balance(entityManager) != 8)
			{
				throw new Exception("Construction charge failed");
			}
			ran = false;
			bool flag = false;
			try
			{
				Commit(entityManager, 20, delegate
				{
					ran = true;
				});
			}
			catch (InvalidOperationException)
			{
				flag = true;
			}
			if (!flag || ran || Balance(entityManager) != 8)
			{
				throw new Exception("Unaffordable construction accepted");
			}
			try
			{
				Commit(entityManager, 5, delegate
				{
					throw new InvalidOperationException("Simulated rebuild failure");
				});
			}
			catch (InvalidOperationException)
			{
			}
			if (Balance(entityManager) != 8)
			{
				throw new Exception("Failed rebuild not refunded");
			}
			Commit(entityManager, 0, delegate
			{
			});
			if (Balance(entityManager) != 8)
			{
				throw new Exception("Free mode charged");
			}
			Commit(entityManager, 8, delegate
			{
			});
			int? num = Balance(entityManager);
			if (num.GetValueOrDefault() != 0 || !num.HasValue)
			{
				throw new Exception("Exact balance purchase failed");
			}
		}
		Debug.Log("[FreeBuild] ECONOMY TEST PASSED: net edits, debit, insufficient funds, failure refund, free mode, exact balance");
	}
}
