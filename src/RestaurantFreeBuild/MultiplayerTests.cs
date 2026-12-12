using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Serializers;
using Unity.Entities;
using UnityEngine;

namespace RestaurantFreeBuild;

public static class MultiplayerTests
{
	public static void Run(LayoutBlueprint original, LayoutPrefabSet prefabs)
	{
		bool isHost = NetworkRole.IsHost;
		GameObject gameObject = new GameObject("FreeBuild isolated network client");
		GameObject gameObject2 = new GameObject("FreeBuild isolated late join");
		gameObject.transform.position = new Vector3(600f, 0f, 600f);
		gameObject2.transform.position = new Vector3(700f, 0f, 700f);
		NetworkRouter networkRouter = null;
		try
		{
			LayoutView layoutView = gameObject.AddComponent<LayoutView>();
			layoutView.Builder = new LayoutBuilder(new LayoutBlueprint(original), prefabs, gameObject.transform);
			layoutView.Builder.Build();
			layoutView.IsInitialised = true;
			LayoutView layoutView2 = gameObject2.AddComponent<LayoutView>();
			AccessTools.Field(typeof(LayoutView), "Prefabs").SetValue(layoutView2, prefabs);
			MessagePackSerializer<List<INetworkData>> messagePackSerializer = new MessagePackSerializer<List<INetworkData>>();
			networkRouter = new NetworkRouter(new List<INetworkTransport>(), null, messagePackSerializer);
			AccessTools.Field(typeof(NetworkRouter), "IsValid").SetValue(networkRouter, true);
			AccessTools.Field(typeof(NetworkRouter), "IsInNetworkedMode").SetValue(networkRouter, true);
			MessageQueue messageQueue = (MessageQueue)AccessTools.Field(typeof(NetworkRouter), "PendingMessages").GetValue(networkRouter);
			LayoutBlueprint layoutBlueprint = new LayoutBlueprint(original);
			Editing.Set(layoutBlueprint, new LayoutPosition(0, 1), new LayoutPosition(1, 1), (FeatureType)19001);
			Editing.Set(layoutBlueprint, new LayoutPosition(2, 2), new LayoutPosition(3, 2), (FeatureType)19002);
			Floors.Set(layoutBlueprint, new LayoutPosition(4, 0), RoomType.Kitchen);
			Editing.Validate(layoutBlueprint);
			using (World world = new World("FreeBuild isolated network host"))
			{
				EntityManager entityManager = world.EntityManager;
				Entity layout = entityManager.CreateEntity();
				Entity entity = entityManager.CreateEntity(typeof(CLayoutView), typeof(CLinkedView));
				entityManager.SetComponentData(entity, new CLayoutView
				{
					Layout = layout
				});
				entityManager.SetComponentData(entity, new CLinkedView
				{
					Identifier = new ViewIdentifier
					{
						Identifier = 702
					},
					DoNotUpdate = true
				});
				NetworkRole.IsHost = false;
				bool flag = false;
				try
				{
					LayoutNetwork.Broadcast(entityManager, layout, layoutBlueprint, networkRouter);
				}
				catch (InvalidOperationException)
				{
					flag = true;
				}
				if (!flag || messageQueue.Count != 0)
				{
					throw new Exception("Guest was allowed to broadcast construction");
				}
				NetworkRole.IsHost = true;
				LayoutNetwork.Broadcast(entityManager, layout, layoutBlueprint, networkRouter);
				byte[] data = messagePackSerializer.Serialize(messageQueue.GetAllMessages());
				List<INetworkData> list = messagePackSerializer.Deserialize(data);
				if (list.Count != 1)
				{
					throw new Exception("Network broadcast did not target exactly the layout view");
				}
				EntityUpdate entityUpdate = (EntityUpdate)(object)list[0];
				if (entityUpdate.Identifier.Identifier != 702 || entityUpdate.Type != MessageType.ViewUpdate)
				{
					throw new Exception("Wrong network view routing");
				}
				LayoutView.InitialViewData initialViewData = (LayoutView.InitialViewData)(object)entityUpdate.Data;
				if (!LayoutNetwork.SamePlan(layoutBlueprint, initialViewData.Floorplan))
				{
					throw new Exception("Network serialization lost walls or floor");
				}
				MethodInfo methodInfo = AccessTools.Method(typeof(LayoutView), "UpdateData", new Type[1] { typeof(LayoutView.InitialViewData) });
				NetworkRole.IsHost = false;
				methodInfo.Invoke(layoutView, new object[1] { initialViewData });
				if (!LayoutNetwork.SamePlan(layoutView.Builder.Blueprint, layoutBlueprint))
				{
					throw new Exception("Client did not rebuild received plan");
				}
				int childCount = gameObject.transform.childCount;
				methodInfo.Invoke(layoutView, new object[1] { initialViewData });
				if (gameObject.transform.childCount != childCount)
				{
					throw new Exception("Duplicate network packet rebuilt geometry twice");
				}
				messageQueue.RollUpMessages();
				NetworkRole.IsHost = true;
				LayoutNetwork.Broadcast(entityManager, layout, original, networkRouter);
				messageQueue.RollUpMessages();
				list = messagePackSerializer.Deserialize(messagePackSerializer.Serialize(messageQueue.GetAllMessages()));
				LayoutView.InitialViewData initialViewData2 = (LayoutView.InitialViewData)(object)((EntityUpdate)(object)list.Last()).Data;
				if (!LayoutNetwork.SamePlan(initialViewData2.Floorplan, original))
				{
					throw new Exception("Retained update does not contain latest undo plan");
				}
				NetworkRole.IsHost = false;
				methodInfo.Invoke(layoutView, new object[1] { initialViewData2 });
				if (!LayoutNetwork.SamePlan(layoutView.Builder.Blueprint, original))
				{
					throw new Exception("Client did not apply undo");
				}
				methodInfo.Invoke(layoutView2, new object[1] { initialViewData2 });
				if (!layoutView2.IsInitialised || !LayoutNetwork.SamePlan(layoutView2.Builder.Blueprint, original))
				{
					throw new Exception("Late join did not build latest layout");
				}
			}
			Debug.Log("[FreeBuild] NETWORK TEST PASSED: host authority, stock packet serialization, client rebuild, duplicate, undo and late join");
		}
		finally
		{
			NetworkRole.IsHost = isHost;
			gameObject.SetActive(value: false);
			gameObject2.SetActive(value: false);
			UnityEngine.Object.Destroy(gameObject);
			UnityEngine.Object.Destroy(gameObject2);
			networkRouter?.Dispose();
		}
	}
}
