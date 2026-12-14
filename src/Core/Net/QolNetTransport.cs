using System;
using System.Collections.Generic;
using Controllers;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Core.Net;

/// <summary>
/// Unity / ECS transport of <see cref="QolNet"/> (moved from Builder's NetChannel, batch 3 WP01). A host singleton entity with the
/// custom ViewType <see cref="QolChannels.Net"/> gets a <see cref="QolNetView"/> on every player; client requests travel as vanilla
/// <c>NameplateView.ResponseData</c> (routed by the <see cref="QolNetRequestChannel"/> HandleType), replies / pushes as vanilla
/// <c>AchievementDistributionView.ViewData</c>. Both carry the JSON of a <see cref="QolNetBatch"/>, so no MessagePack formatter has
/// to be patched. The host (and single player) talks to itself in-process without the view. Core is never switched off: the
/// channel always runs; <see cref="QolNet"/> gates each handler / listener by its module.
/// </summary>
public static class QolNetTransport
{
	private static bool _installed;

	private static int _tickFrame = -1;

	/// <summary>Wires the runtime hooks and patches the view prefab (Core/Main → QolSettingsRuntime.Init). Idempotent.</summary>
	public static void Install()
	{
		if (_installed)
		{
			return;
		}
		_installed = true;
		AssemblyResolve.Install();
		QolNet.Clock = () => Time.realtimeSinceStartup;
		QolNet.ViewConnected = () => QolNetView.Current != null;
		QolNet.LogException = Debug.LogException;
		try
		{
			new Harmony(QolInfo.HarmonyPrefix + "core.net").CreateClassProcessor(typeof(QolNetPrefabPatch)).Patch();
		}
		catch (Exception ex)
		{
			Debug.LogError("[QoL/Core] Net channel patch failed: " + ex);
		}
	}

	/// <summary>Reply timeouts; once per frame (QolUiHost.Update; extra calls in the same frame are ignored).</summary>
	public static void Tick()
	{
		if (_tickFrame == Time.frameCount)
		{
			return;
		}
		_tickFrame = Time.frameCount;
		QolNet.Tick();
	}

	/// <summary>In-game self-test: carrier types survive the game's MessagePack serializer with our HandleType.</summary>
	public static void RunCarrierTests()
	{
		QolNetBatch batch = new QolNetBatch();
		batch.Items.Add(new QolNetMessage { Kind = QolNetMessage.Request, Id = "a:1", Op = "x", Payload = "E,0,0,1,0,19001;F,1,1,1,1,3 \"q\\ 中\n\u0001", Sender = "a", Error = null });
		string json = batch.ToJson();
		QolNetBatch back = QolNetBatch.Parse(json);
		if (back == null || back.Items.Count != 1 || back.Items[0].Payload != batch.Items[0].Payload || back.Items[0].Op != "x")
		{
			throw new Exception("Channel JSON roundtrip failed");
		}
		Kitchen.Serializers.MessagePackSerializer<List<INetworkData>> serializer = new Kitchen.Serializers.MessagePackSerializer<List<INetworkData>>();
		List<INetworkData> list = new List<INetworkData>
		{
			new CommandUpdate
			{
				Command = new ResponseUpdateCommand(new NameplateView.ResponseData { NewName = json }, typeof(QolNetRequestChannel), new ViewIdentifier { Identifier = 77 })
			},
			new EntityUpdate
			{
				Identifier = new ViewIdentifier { Identifier = 78 },
				Type = MessageType.ViewUpdate,
				Data = new AchievementDistributionView.ViewData { Achievement = json }
			}
		};
		List<INetworkData> result = serializer.Deserialize(serializer.Serialize(list));
		ResponseUpdateCommand cmd = (ResponseUpdateCommand)((CommandUpdate)result[0]).Command;
		if (cmd.HandleType != typeof(QolNetRequestChannel) || !(cmd.Data is NameplateView.ResponseData r) || r.NewName != json)
		{
			throw new Exception("Request carrier lost data or HandleType over the network serializer");
		}
		if (!(((EntityUpdate)result[1]).Data is AchievementDistributionView.ViewData v) || v.Achievement != json)
		{
			throw new Exception("Reply carrier lost data over the network serializer");
		}
	}
}

/// <summary>HandleType marker routing channel requests to <see cref="QolNetHost"/> (not to the vanilla nameplate handler).</summary>
public sealed class QolNetRequestChannel
{
}

/// <summary>The channel singleton (never saved, survives scene changes).</summary>
public struct SQolNetChannel : IComponentData, IModComponent
{
}

/// <summary>
/// Host side of the channel: creates the channel view entity, receives requests, runs the handlers and broadcasts replies / pushes.
/// Exists in every world; only acts where the world simulates (has a PlayerManager).
/// </summary>
public class QolNetHost : ViewSystemBase, IModSystem, IHandleStateUpdates, IQolNetHost
{
	public static QolNetHost Current;

	private const int MaxInbox = 512;

	private const int MaxBroadcast = 128;

	private const int DispatchPerFrame = 64;

	private readonly Queue<QolNetMessage> _inbox = new Queue<QolNetMessage>();

	private readonly List<QolNetMessage> _broadcast = new List<QolNetMessage>();

	private EntityQuery _channel;

	private EntityQuery _linkedChannel;

	public Type HandleType => typeof(QolNetRequestChannel);

	protected override void Initialise()
	{
		base.Initialise();
		_channel = GetEntityQuery(typeof(SQolNetChannel));
		_linkedChannel = GetEntityQuery(typeof(SQolNetChannel), typeof(CLinkedView));
	}

	public void HandleStateUpdate(ViewIdentifier view_source, IResponseData status)
	{
		if (!(status is NameplateView.ResponseData data))
		{
			return;
		}
		QolNetBatch batch = QolNetBatch.Parse(data.NewName);
		if (batch == null)
		{
			return;
		}
		foreach (QolNetMessage m in batch.Items)
		{
			if (m.Kind == QolNetMessage.Request && _inbox.Count < MaxInbox)
			{
				_inbox.Enqueue(m);
			}
		}
	}

	public void Receive(QolNetMessage msg)
	{
		if (_inbox.Count < MaxInbox)
		{
			_inbox.Enqueue(msg);
		}
	}

	public void QueueBroadcast(QolNetMessage msg)
	{
		_broadcast.Add(msg);
		if (_broadcast.Count > MaxBroadcast)
		{
			_broadcast.RemoveAt(0);
		}
	}

	protected override void OnUpdate()
	{
		if (base.World.GetExistingSystem<PlayerManager>() == null)
		{
			return;
		}
		Current = this;
		QolNet.Host = this;
		if (_channel.CalculateEntityCount() == 0)
		{
			Entity e = base.EntityManager.CreateEntity(typeof(SQolNetChannel), typeof(CDoNotPersist), typeof(CPersistThroughSceneChanges));
			base.EntityManager.AddComponentData(e, new CRequiresView
			{
				Type = (ViewType)QolChannels.Net,
				ViewMode = ViewMode.World
			});
			base.EntityManager.AddComponentData(e, new CPosition(Vector3.zero));
		}
		int budget = DispatchPerFrame;
		while (_inbox.Count > 0 && budget-- > 0)
		{
			QolNet.Dispatch(_inbox.Dequeue());
		}
		if (_broadcast.Count == 0)
		{
			return;
		}
		using NativeArray<CLinkedView> views = _linkedChannel.ToComponentDataArray<CLinkedView>(Allocator.Temp);
		if (views.Length == 0)
		{
			return;
		}
		QolNetBatch batch = new QolNetBatch();
		batch.Items.AddRange(_broadcast);
		_broadcast.Clear();
		SendUpdate(views[0].Identifier, new AchievementDistributionView.ViewData
		{
			Achievement = batch.ToJson()
		});
	}

	protected override void OnDestroy()
	{
		if (Current == this)
		{
			Current = null;
		}
		if (QolNet.Host == this)
		{
			QolNet.Host = null;
		}
		base.OnDestroy();
	}
}

/// <summary>Every player's end of the channel (the host has one too).</summary>
public class QolNetView : ResponsiveObjectView<AchievementDistributionView.ViewData, NameplateView.ResponseData>
{
	public static QolNetView Current;

	/// <summary>Most messages in one client → host frame.</summary>
	public const int BatchSize = 32;

	public override Type ResponseType => typeof(QolNetRequestChannel);

	public override void Initialise()
	{
		base.Initialise();
		Current = this;
	}

	protected override void OnDestroy()
	{
		if (Current == this)
		{
			Current = null;
		}
		base.OnDestroy();
	}

	public override bool HasStateUpdate(out IResponseData state)
	{
		state = null;
		if (Current != this)
		{
			return false;
		}
		QolNetBatch batch = QolNet.TakeOutgoing(BatchSize);
		if (batch == null || batch.Items.Count == 0)
		{
			return false;
		}
		state = new NameplateView.ResponseData
		{
			NewName = batch.ToJson()
		};
		return true;
	}

	protected override void UpdateData(AchievementDistributionView.ViewData data)
	{
		if (!string.IsNullOrEmpty(data.Achievement))
		{
			QolNet.DeliverBatch(data.Achievement);
		}
	}
}

/// <summary>Supplies the prefab for the channel's custom ViewType on every player (Core Harmony instance, see <see cref="QolNetTransport.Install"/>).</summary>
[HarmonyPatch(typeof(LocalViewRouter), "GetPrefab")]
internal static class QolNetPrefabPatch
{
	private static GameObject _template;

	[HarmonyPrefix]
	[QolGateExempt("Core net channel: Core is never switched off; answers only for its own ViewType (vanilla has none for it).")]
	private static bool Prefix(ViewType view_type, ref GameObject __result)
	{
		if (view_type != (ViewType)QolChannels.Net)
		{
			return true;
		}
		if (_template == null)
		{
			_template = new GameObject("PlateUpQoL Net Channel (template)");
			_template.AddComponent<QolNetView>();
			UnityEngine.Object.DontDestroyOnLoad(_template);
		}
		__result = _template;
		return false;
	}
}
