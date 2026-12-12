using System;
using System.Runtime.Serialization;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using Unity.Entities;
using UnityEngine;

namespace RestaurantFreeBuild;

public static class SmokeTests
{
	public static void Run()
	{
		LayoutPosition layoutPosition = new LayoutPosition(0, 0);
		LayoutPosition layoutPosition2 = new LayoutPosition(1, 0);
		LayoutPosition layoutPosition3 = new LayoutPosition(-1, 0);
		LayoutBlueprint layoutBlueprint = new LayoutBlueprint();
		layoutBlueprint[layoutPosition] = new Room(1, RoomType.Dining);
		layoutBlueprint[layoutPosition2] = new Room(1, RoomType.Dining);
		layoutBlueprint[layoutPosition3] = new Room(2, RoomType.FrontEntrance);
		layoutBlueprint.Features.Add(new Feature(layoutPosition3, layoutPosition, FeatureType.FrontDoor));
		Editing.Set(layoutBlueprint, layoutPosition, layoutPosition2, (FeatureType)19001);
		if ((bool)AccessTools.Method(typeof(LayoutExtensions), "CanDirectReach").Invoke(null, new object[3] { layoutBlueprint, layoutPosition, layoutPosition2 }))
		{
			throw new Exception("Solid wall did not block reachability");
		}
		bool flag = false;
		try
		{
			Editing.Validate(layoutBlueprint);
		}
		catch (InvalidOperationException)
		{
			flag = true;
		}
		if (!flag)
		{
			throw new Exception("Isolated room was accepted");
		}
		Editing.Set(layoutBlueprint, layoutPosition, layoutPosition2, (FeatureType)19002);
		Editing.Validate(layoutBlueprint);
		if (!(bool)AccessTools.Method(typeof(LayoutExtensions), "CanDirectReach").Invoke(null, new object[3] { layoutBlueprint, layoutPosition, layoutPosition2 }))
		{
			throw new Exception("Passage did not restore reachability");
		}
		Editing.Set(layoutBlueprint, layoutPosition, layoutPosition2, FeatureType.Door);
		Editing.Validate(layoutBlueprint);
		if (layoutBlueprint.Features.Count != 2)
		{
			throw new Exception("Repeated edits duplicated edges");
		}
		Editing.Set(layoutBlueprint, layoutPosition, layoutPosition2, (FeatureType)19002);
		LayoutBlueprint layoutBlueprint2 = new LayoutBlueprint(layoutBlueprint);
		layoutBlueprint2.ID = 101;
		LayoutBlueprint layoutBlueprint3 = new LayoutBlueprint(layoutBlueprint);
		layoutBlueprint3.ID = 202;
		Editing.Set(layoutBlueprint3, layoutPosition, layoutPosition2, FeatureType.Door);
		if (!LayoutViews.SameTiles(layoutBlueprint2, layoutBlueprint3))
		{
			throw new Exception("View lookup depends on random blueprint IDs or edited features");
		}
		LayoutBlueprint layoutBlueprint4 = new LayoutBlueprint(layoutBlueprint2);
		layoutBlueprint4[layoutPosition2] = new Room(99, RoomType.Kitchen);
		if (LayoutViews.SameTiles(layoutBlueprint2, layoutBlueprint4))
		{
			throw new Exception("View lookup accepted a different restaurant");
		}
		GameObject gameObject = new GameObject("FreeBuild isolated resolver test");
		LayoutView layoutView = gameObject.AddComponent<LayoutView>();
		layoutView.Builder = (LayoutBuilder)FormatterServices.GetUninitializedObject(typeof(LayoutBuilder));
		layoutView.Builder.Blueprint = layoutBlueprint2;
		layoutView.IsInitialised = true;
		if (LayoutViews.Find(layoutBlueprint3, new LayoutView[1] { layoutView }) != layoutView)
		{
			throw new Exception("View resolution failed with different IDs");
		}
		gameObject.SetActive(value: false);
		if (LayoutViews.Find(layoutBlueprint3, new LayoutView[1] { layoutView }) != null)
		{
			throw new Exception("Inactive view accepted");
		}
		UnityEngine.Object.Destroy(gameObject);
		Debug.Log("[FreeBuild] RESOLVER TEST PASSED: changed IDs and features, different rooms, inactive view");
		LayoutBlueprint bp = new SerialisedLayoutBlueprint(layoutBlueprint).Deserialise();
		if (Editing.Find(bp, layoutPosition, layoutPosition2).Type != (FeatureType)19002)
		{
			throw new Exception("Layout serialization lost custom edge");
		}
		using (World world = new World("FreeBuild isolated test"))
		{
			EntityManager entityManager = world.EntityManager;
			Entity entity = entityManager.CreateEntity(typeof(SLayout));
			entityManager.AddBuffer<CLayoutRoomTile>(entity);
			entityManager.AddBuffer<CLayoutFeature>(entity);
			layoutBlueprint.ToEntity(entityManager, entity);
			LayoutBlueprint layoutBlueprint5 = new LayoutBlueprint();
			layoutBlueprint5.FromEntity(entityManager, entity);
			if (Editing.Find(layoutBlueprint5, layoutPosition, layoutPosition2).Type != (FeatureType)19002)
			{
				throw new Exception("ECS roundtrip lost passage");
			}
			Floors.Set(layoutBlueprint5, layoutPosition2, RoomType.Kitchen);
			if (layoutBlueprint5.HasFeature(layoutPosition2) != layoutBlueprint.HasFeature(layoutPosition2))
			{
				throw new Exception("Floor marker changed gameplay tile flags");
			}
			LayoutBlueprint layoutBlueprint6 = new SerialisedLayoutBlueprint(layoutBlueprint5).Deserialise();
			if (Floors.Get(layoutBlueprint6, layoutPosition2) != RoomType.Kitchen || layoutBlueprint6[layoutPosition2].Type != RoomType.Dining)
			{
				throw new Exception("Floor serialization changed room logic");
			}
			entityManager.GetBuffer<CLayoutRoomTile>(entity).Clear();
			entityManager.GetBuffer<CLayoutFeature>(entity).Clear();
			Editing.Set(layoutBlueprint5, layoutPosition, layoutPosition2, (FeatureType)19001);
			layoutBlueprint5.ToEntity(entityManager, entity);
			if (entityManager.GetBuffer<CLayoutRoomTile>(entity).Length != 3)
			{
				throw new Exception("ECS update duplicated tiles");
			}
			LayoutBlueprint bp2 = new LayoutBlueprint();
			bp2.FromEntity(entityManager, entity);
			if (Floors.Get(bp2, layoutPosition2) != RoomType.Kitchen)
			{
				throw new Exception("ECS did not retain floor paint");
			}
		}
		Debug.Log("[FreeBuild] TESTS PASSED: wall/passages, isolated-room rejection, edge replacement, ECS roundtrip");
		ConstructionCosts.RunTests();
		RoomTests.Run();
	}
}
