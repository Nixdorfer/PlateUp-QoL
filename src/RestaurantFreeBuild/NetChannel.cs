using System;
using System.Collections.Generic;
using System.Reflection;
using Controllers;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RestaurantFreeBuild;

/// <summary>
/// Generic client→host request channel ("carrier channel", see research multiplayer.md).
///
/// Any player calls <see cref="Send"/>; the host runs the handler registered for the op inside
/// its ECS update and answers with <see cref="NetRequest.Reply"/>. The host can broadcast
/// state to everyone with <see cref="Push"/>; players listen with <see cref="Subscribe"/>.
///
/// Transport: a singleton view of a custom ViewType that every player instantiates. Requests
/// travel as vanilla <c>NameplateView.ResponseData</c> (routed by our own HandleType marker),
/// replies/pushes as vanilla <c>AchievementDistributionView.ViewData</c>. Both carry JSON, so
/// no MessagePack formatter has to be patched. The host (and single player) talks to itself
/// in-process without the view. All players need the same mod version.
/// </summary>
public static class NetChannel
{
	public const string Key = "RestaurantFreeBuild.Channel.v1";

	public const float ReplyTimeout = 15f;

	public static readonly ViewType ViewType = (ViewType)StableId(Key);

	/// <summary>Random per process; identifies this game instance as the sender of requests.</summary>
	public static readonly string LocalSender = Guid.NewGuid().ToString("N").Substring(0, 12);

	private static readonly Dictionary<string, Action<NetRequest>> Handlers = new Dictionary<string, Action<NetRequest>>();

	private static readonly Dictionary<string, List<Action<string>>> Subscribers = new Dictionary<string, List<Action<string>>>();

	private static readonly Dictionary<string, (Action<NetMessage> callback, float sent)> Pending = new Dictionary<string, (Action<NetMessage>, float)>();

	internal static readonly Queue<NetMessage> Outbox = new Queue<NetMessage>();

	private static int Counter;

	private static bool ResolverInstalled;

	/// <summary>True when this game instance runs the simulation (host or single player).</summary>
	public static bool IsAuthority => NetHost.Current != null;

	/// <summary>True when requests can be delivered (authority, or the host's channel view exists).</summary>
	public static bool Connected => IsAuthority || ChannelView.Current != null;

	private static int StableId(string s)
	{
		unchecked
		{
			uint h = 2166136261u;
			foreach (char c in s)
			{
				h ^= c;
				h *= 16777619u;
			}
			return (int)((h & 0x3FFFFFFFu) | 0x40000000u);
		}
	}

	/// <summary>
	/// Mod assemblies are loaded from bytes; make sure the HandleType's assembly-qualified name
	/// resolves to this assembly when the host deserialises a request.
	/// </summary>
	public static void InstallAssemblyResolve()
	{
		if (ResolverInstalled)
		{
			return;
		}
		ResolverInstalled = true;
		Assembly me = typeof(NetChannel).Assembly;
		AppDomain.CurrentDomain.AssemblyResolve += (object s, ResolveEventArgs e) => (new AssemblyName(e.Name).Name == me.GetName().Name) ? me : null;
	}

	/// <summary>Registers a host-side handler. Handlers run on the host's main thread inside ECS update.</summary>
	public static void RegisterHandler(string op, Action<NetRequest> handler)
	{
		Handlers[op] = handler;
	}

	/// <summary>Listens to host pushes on a topic (called on every player, including the host).</summary>
	public static void Subscribe(string topic, Action<string> listener)
	{
		if (!Subscribers.TryGetValue(topic, out List<Action<string>> list))
		{
			list = new List<Action<string>>();
			Subscribers[topic] = list;
		}
		if (!list.Contains(listener))
		{
			list.Add(listener);
		}
	}

	/// <summary>Sends a request to the host. Returns the request id, or null if the channel is down.</summary>
	public static string Send(string op, string payload, Action<NetMessage> onReply = null)
	{
		if (!Connected)
		{
			return null;
		}
		NetMessage msg = new NetMessage
		{
			Kind = NetMessage.Request,
			Id = LocalSender + ":" + (++Counter),
			Op = op,
			Payload = payload ?? "",
			Sender = LocalSender
		};
		Pending[msg.Id] = (onReply, Time.realtimeSinceStartup);
		if (IsAuthority)
		{
			NetHost.Current.Receive(msg);
		}
		else
		{
			if (Outbox.Count > 256)
			{
				Pending.Remove(msg.Id);
				return null;
			}
			Outbox.Enqueue(msg);
		}
		return msg.Id;
	}

	/// <summary>Host only: broadcasts a message on a topic to every player (delivered locally at once).</summary>
	public static void Push(string topic, string payload)
	{
		if (!IsAuthority)
		{
			return;
		}
		NetMessage msg = new NetMessage
		{
			Kind = NetMessage.PushKind,
			Op = topic,
			Payload = payload ?? "",
			Sender = LocalSender
		};
		DeliverPush(msg);
		NetHost.Current.QueueBroadcast(msg);
	}

	internal static void Dispatch(NetMessage req)
	{
		NetRequest request = new NetRequest(req);
		if (!Handlers.TryGetValue(req.Op ?? "", out Action<NetRequest> handler))
		{
			request.Reply(ok: false, null, "Unknown request: " + req.Op);
			return;
		}
		try
		{
			handler(request);
		}
		catch (Exception ex)
		{
			Debug.LogException(ex);
			if (!request.Replied)
			{
				request.Reply(ok: false, null, ex.Message);
			}
		}
	}

	internal static void DeliverReply(NetMessage reply)
	{
		if (reply.Sender != LocalSender || !Pending.TryGetValue(reply.Id ?? "", out (Action<NetMessage> callback, float sent) p))
		{
			return;
		}
		Pending.Remove(reply.Id);
		try
		{
			p.callback?.Invoke(reply);
		}
		catch (Exception ex)
		{
			Debug.LogException(ex);
		}
	}

	private static void DeliverPush(NetMessage push)
	{
		if (!Subscribers.TryGetValue(push.Op ?? "", out List<Action<string>> list))
		{
			return;
		}
		foreach (Action<string> listener in list.ToArray())
		{
			try
			{
				listener(push.Payload);
			}
			catch (Exception ex)
			{
				Debug.LogException(ex);
			}
		}
	}

	/// <summary>Called by the channel view when the host broadcasts a batch.</summary>
	internal static void DeliverBatch(string json)
	{
		NetBatch batch = NetBatch.Parse(json);
		if (batch == null)
		{
			return;
		}
		foreach (NetMessage m in batch.Items)
		{
			if (m.Kind == NetMessage.ReplyKind)
			{
				DeliverReply(m);
			}
			else if (m.Kind == NetMessage.PushKind && !IsAuthority)
			{
				DeliverPush(m);
			}
		}
	}

	/// <summary>Expires requests that never got an answer. Call once per frame.</summary>
	public static void Tick()
	{
		if (Pending.Count == 0)
		{
			return;
		}
		float now = Time.realtimeSinceStartup;
		List<string> expired = null;
		foreach (KeyValuePair<string, (Action<NetMessage> callback, float sent)> p in Pending)
		{
			if (now - p.Value.sent > ReplyTimeout)
			{
				(expired ?? (expired = new List<string>())).Add(p.Key);
			}
		}
		if (expired == null)
		{
			return;
		}
		foreach (string id in expired)
		{
			DeliverReply(new NetMessage
			{
				Kind = NetMessage.ReplyKind,
				Id = id,
				Sender = LocalSender,
				Ok = false,
				Error = "timeout"
			});
		}
	}

	/// <summary>Offline test: carrier types survive the game's MessagePack serializer with our HandleType.</summary>
	public static void RunTests()
	{
		NetBatch batch = new NetBatch();
		batch.Items.Add(new NetMessage { Kind = NetMessage.Request, Id = "a:1", Op = "x", Payload = "E,0,0,1,0,19001;F,1,1,1,1,3", Sender = "a" });
		string json = batch.ToJson();
		NetBatch back = NetBatch.Parse(json);
		if (back == null || back.Items.Count != 1 || back.Items[0].Payload != batch.Items[0].Payload || back.Items[0].Op != "x")
		{
			throw new Exception("Channel JSON roundtrip failed");
		}
		Kitchen.Serializers.MessagePackSerializer<List<INetworkData>> serializer = new Kitchen.Serializers.MessagePackSerializer<List<INetworkData>>();
		List<INetworkData> list = new List<INetworkData>
		{
			new CommandUpdate
			{
				Command = new ResponseUpdateCommand(new NameplateView.ResponseData { NewName = json }, typeof(FreeBuildRequestChannel), new ViewIdentifier { Identifier = 77 })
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
		if (cmd.HandleType != typeof(FreeBuildRequestChannel) || !(cmd.Data is NameplateView.ResponseData r) || r.NewName != json)
		{
			throw new Exception("Request carrier lost data or HandleType over the network serializer");
		}
		if (!(((EntityUpdate)result[1]).Data is AchievementDistributionView.ViewData v) || v.Achievement != json)
		{
			throw new Exception("Reply carrier lost data over the network serializer");
		}
	}
}

/// <summary>HandleType marker routing channel requests to <see cref="NetHost"/> (not to the vanilla nameplate handler).</summary>
public sealed class FreeBuildRequestChannel
{
}

public struct SFreeBuildChannel : IComponentData, IModComponent
{
}

[Serializable]
public class NetMessage
{
	public const string Request = "req";

	public const string ReplyKind = "rep";

	public const string PushKind = "push";

	public string Kind;

	public string Id;

	public string Op;

	public string Payload;

	public string Sender;

	public bool Ok;

	public string Error;
}

[Serializable]
public class NetBatch
{
	public string V = "fb1";

	public List<NetMessage> Items = new List<NetMessage>();

	public string ToJson() => JsonUtility.ToJson(this);

	public static NetBatch Parse(string json)
	{
		if (string.IsNullOrEmpty(json) || json[0] != '{')
		{
			return null;
		}
		try
		{
			NetBatch b = JsonUtility.FromJson<NetBatch>(json);
			return (b != null && b.V == "fb1" && b.Items != null) ? b : null;
		}
		catch (Exception)
		{
			return null;
		}
	}
}

/// <summary>A request as seen by a host-side handler. Reply now or later (e.g. after an ECS job).</summary>
public sealed class NetRequest
{
	private readonly NetMessage Message;

	public string Id => Message.Id;

	public string Op => Message.Op;

	public string Payload => Message.Payload;

	public string Sender => Message.Sender;

	public bool Replied { get; private set; }

	internal NetRequest(NetMessage message)
	{
		Message = message;
	}

	public void Reply(bool ok, string payload = null, string error = null)
	{
		if (Replied)
		{
			return;
		}
		Replied = true;
		NetMessage reply = new NetMessage
		{
			Kind = NetMessage.ReplyKind,
			Id = Message.Id,
			Op = Message.Op,
			Payload = payload ?? "",
			Sender = Message.Sender,
			Ok = ok,
			Error = error ?? ""
		};
		NetChannel.DeliverReply(reply);
		if (Message.Sender != NetChannel.LocalSender)
		{
			NetHost.Current?.QueueBroadcast(reply);
		}
	}
}

/// <summary>
/// Host side of the channel: creates the channel view entity, receives requests, runs the
/// handlers and broadcasts replies/pushes. Exists in every world; only acts where the world
/// simulates (has a PlayerManager).
/// </summary>
public class NetHost : ViewSystemBase, IModSystem, IHandleStateUpdates
{
	public static NetHost Current;

	private readonly Queue<NetMessage> Inbox = new Queue<NetMessage>();

	private readonly List<NetMessage> Broadcast = new List<NetMessage>();

	private EntityQuery Channel;

	private EntityQuery LinkedChannel;

	public Type HandleType => typeof(FreeBuildRequestChannel);

	protected override void Initialise()
	{
		base.Initialise();
		Channel = GetEntityQuery(typeof(SFreeBuildChannel));
		LinkedChannel = GetEntityQuery(typeof(SFreeBuildChannel), typeof(CLinkedView));
	}

	public void HandleStateUpdate(ViewIdentifier view_source, IResponseData status)
	{
		if (!(status is NameplateView.ResponseData data))
		{
			return;
		}
		NetBatch batch = NetBatch.Parse(data.NewName);
		if (batch == null)
		{
			return;
		}
		foreach (NetMessage m in batch.Items)
		{
			if (m.Kind == NetMessage.Request && Inbox.Count < 512)
			{
				Inbox.Enqueue(m);
			}
		}
	}

	internal void Receive(NetMessage msg)
	{
		if (Inbox.Count < 512)
		{
			Inbox.Enqueue(msg);
		}
	}

	internal void QueueBroadcast(NetMessage msg)
	{
		Broadcast.Add(msg);
		if (Broadcast.Count > 128)
		{
			Broadcast.RemoveAt(0);
		}
	}

	protected override void OnUpdate()
	{
		if (base.World.GetExistingSystem<PlayerManager>() == null)
		{
			return;
		}
		Current = this;
		if (Channel.CalculateEntityCount() == 0)
		{
			Entity e = base.EntityManager.CreateEntity(typeof(SFreeBuildChannel), typeof(CDoNotPersist), typeof(CPersistThroughSceneChanges));
			base.EntityManager.AddComponentData(e, new CRequiresView
			{
				Type = NetChannel.ViewType,
				ViewMode = ViewMode.World
			});
			base.EntityManager.AddComponentData(e, new CPosition(Vector3.zero));
		}
		int budget = 64;
		while (Inbox.Count > 0 && budget-- > 0)
		{
			NetChannel.Dispatch(Inbox.Dequeue());
		}
		if (Broadcast.Count == 0)
		{
			return;
		}
		using NativeArray<CLinkedView> views = LinkedChannel.ToComponentDataArray<CLinkedView>(Allocator.Temp);
		if (views.Length == 0)
		{
			return;
		}
		NetBatch batch = new NetBatch();
		batch.Items.AddRange(Broadcast);
		Broadcast.Clear();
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
		base.OnDestroy();
	}
}

/// <summary>Every player's end of the channel (the host has one too).</summary>
public class ChannelView : ResponsiveObjectView<AchievementDistributionView.ViewData, NameplateView.ResponseData>
{
	public static ChannelView Current;

	public override Type ResponseType => typeof(FreeBuildRequestChannel);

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
		if (Current != this || NetChannel.Outbox.Count == 0)
		{
			return false;
		}
		NetBatch batch = new NetBatch();
		while (NetChannel.Outbox.Count > 0 && batch.Items.Count < 32)
		{
			batch.Items.Add(NetChannel.Outbox.Dequeue());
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
			NetChannel.DeliverBatch(data.Achievement);
		}
	}
}

/// <summary>Supplies the prefab for the channel's custom ViewType on every player.</summary>
[HarmonyPatch(typeof(LocalViewRouter), "GetPrefab")]
public static class ChannelPrefabPatch
{
	private static GameObject Template;

	public static bool Prefix(ViewType view_type, ref GameObject __result)
	{
		if (view_type != NetChannel.ViewType)
		{
			return true;
		}
		if (Template == null)
		{
			Template = new GameObject("FreeBuild Channel (template)");
			Template.AddComponent<ChannelView>();
			UnityEngine.Object.DontDestroyOnLoad(Template);
		}
		__result = Template;
		return false;
	}
}
