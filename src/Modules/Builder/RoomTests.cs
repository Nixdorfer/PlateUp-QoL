using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;
using Unity.Entities;
using UnityEngine;

namespace RestaurantFreeBuild;

public static class RoomTests
{
	public static LayoutBlueprint Fixture()
	{
		LayoutBlueprint layoutBlueprint = new LayoutBlueprint();
		RoomType[] array = new RoomType[6]
		{
			RoomType.Dining,
			RoomType.Unassigned,
			RoomType.Kitchen,
			RoomType.Storage,
			RoomType.Dining,
			RoomType.Kitchen
		};
		for (int i = 0; i < 6; i++)
		{
			for (int j = 0; j < 4; j++)
			{
				int num = i / 2 * 2 + j / 2;
				layoutBlueprint[new LayoutPosition(i, j)] = new Room(100 + num, array[num]);
			}
		}
		layoutBlueprint[new LayoutPosition(-1, 0)] = new Room(200, RoomType.FrontEntrance);
		layoutBlueprint[new LayoutPosition(-1, 1)] = new Room(201, RoomType.NoRoom);
		layoutBlueprint[new LayoutPosition(-1, 2)] = new Room(202, RoomType.Garden);
		layoutBlueprint.Features.Add(new Feature(new LayoutPosition(-1, 0), new LayoutPosition(0, 0), FeatureType.FrontDoor));
		int[] array2 = new int[2] { 1, 3 };
		foreach (int num2 in array2)
		{
			int[] array3 = new int[2] { 0, 2 };
			foreach (int y in array3)
			{
				layoutBlueprint.Features.Add(new Feature(new LayoutPosition(num2, y), new LayoutPosition(num2 + 1, y), FeatureType.Door));
			}
		}
		layoutBlueprint.Features.Add(new Feature(new LayoutPosition(0, 1), new LayoutPosition(0, 2), FeatureType.Door));
		return layoutBlueprint;
	}

	public static void Run()
	{
		LayoutBlueprint layoutBlueprint = Fixture();
		Editing.Validate(layoutBlueprint);
		if (layoutBlueprint.Tiles.Count((KeyValuePair<LayoutPosition, Room> t) => Editing.Interior(t.Value)) != 24 || (from r in layoutBlueprint.Tiles.Values.Where(Editing.Interior)
			select r.ID).Distinct().Count() != 6)
		{
			throw new Exception("Indoor room classification lost side rooms or included exterior tiles");
		}
		LayoutBlueprint layoutBlueprint2 = new LayoutBlueprint(layoutBlueprint);
		LayoutPosition layoutPosition = new LayoutPosition(0, 2);
		LayoutPosition layoutPosition2 = new LayoutPosition(1, 2);
		if (Floors.Get(layoutBlueprint2, layoutPosition) != RoomType.Dining)
		{
			throw new Exception("Unassigned room has incorrect natural floor");
		}
		Floors.Set(layoutBlueprint2, layoutPosition, RoomType.Dining);
		if (layoutBlueprint2.Features.Any((Feature f) => Floors.Marker(f)))
		{
			throw new Exception("Painting the existing side-room floor created a charged edit");
		}
		Editing.Set(layoutBlueprint2, layoutPosition, layoutPosition2, FeatureType.Door);
		Floors.Set(layoutBlueprint2, layoutPosition, RoomType.Kitchen);
		Editing.Validate(layoutBlueprint2);
		if (ConstructionCosts.Quote(layoutBlueprint, layoutBlueprint2) != 22)
		{
			throw new Exception("Side-room construction cost incorrect");
		}
		LayoutBuilder layoutBuilder = (LayoutBuilder)FormatterServices.GetUninitializedObject(typeof(LayoutBuilder));
		layoutBuilder.Blueprint = layoutBlueprint2;
		Room __ = layoutBlueprint2[layoutPosition2];
		FloorRenderPatch.Prefix(layoutBuilder, layoutPosition2, ref __);
		if (__.ID != layoutBlueprint2[layoutPosition2].ID || __.Type != RoomType.Unassigned)
		{
			throw new Exception("Unpainted side room decoration was replaced");
		}
		LayoutBlueprint layoutBlueprint3 = new SerialisedLayoutBlueprint(layoutBlueprint2).Deserialise();
		if (!LayoutNetwork.SamePlan(layoutBlueprint2, layoutBlueprint3) || layoutBlueprint3[layoutPosition].Type != RoomType.Unassigned)
		{
			throw new Exception("Side-room serialization lost room identity or edits");
		}
		using (World world = new World("FreeBuild six-room regression"))
		{
			EntityManager entityManager = world.EntityManager;
			Entity entity = entityManager.CreateEntity(typeof(SLayout));
			entityManager.AddBuffer<CLayoutRoomTile>(entity);
			entityManager.AddBuffer<CLayoutFeature>(entity);
			layoutBlueprint3.ToEntity(entityManager, entity);
			LayoutBlueprint layoutBlueprint4 = new LayoutBlueprint();
			layoutBlueprint4.FromEntity(entityManager, entity);
			if (!LayoutNetwork.SamePlan(layoutBlueprint3, layoutBlueprint4))
			{
				throw new Exception("Side-room ECS roundtrip failed");
			}
		}
		Editing.Set(layoutBlueprint2, new LayoutPosition(0, 1), layoutPosition, (FeatureType)19001);
		bool flag = false;
		try
		{
			Editing.Validate(layoutBlueprint2);
		}
		catch (InvalidOperationException)
		{
			flag = true;
		}
		if (!flag)
		{
			throw new Exception("Isolated extra rooms were accepted");
		}
		bool flag2 = false;
		try
		{
			Editing.Set(layoutBlueprint, new LayoutPosition(-1, 2), layoutPosition, (FeatureType)19002);
		}
		catch (InvalidOperationException)
		{
			flag2 = true;
		}
		if (!flag2)
		{
			throw new Exception("Exterior garden became editable");
		}
		Debug.Log("[FreeBuild] MULTIROOM TEST PASSED: unassigned/storage and repeated kitchen/dining rooms, exterior exclusion, floor defaults, costs, room identity, serialization, ECS and isolation");
	}
}
