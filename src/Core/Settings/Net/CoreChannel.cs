using System;
using System.Collections.Generic;
using Controllers;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Core.Settings.Net;

/// <summary>
/// The Core channel (key <see cref="Key"/>), modelled 1:1 on Picker's PickerNet: a host singleton
/// entity with a custom ViewType gets a view on every machine; a client's view sends requests as a
/// vanilla <c>NameplateView.ResponseData</c> (routed by <see cref="CoreChannelView.ResponseType"/> to
/// <see cref="CoreRequestHandler"/>), the host broadcasts a vanilla <c>AchievementDistributionView.ViewData</c>.
/// Payloads are JSON objects with an "op". Carries cfg.* (SettingsSync) and, later, desk.* (WP-6) through
/// <see cref="RegisterHostOp"/> / <see cref="RegisterClientOp"/>. Core is never disabled, so no QolGate here.
/// Needs the merged assembly's AssemblyResolve (Core/Net/AssemblyResolve, WP-1) for HandleType lookup.
/// </summary>
public sealed class CoreRequestChannel
{
}

public struct SQolCoreChannel : IComponentData, IModComponent
{
}

public static class CoreChannel
{
	public const string Key = global::PlateUpQoL.Core.Net.QolChannels.CoreKey;

	public static readonly ViewType ChannelViewType = (ViewType)global::PlateUpQoL.Core.Net.QolChannels.Core;

	private static readonly List<(string prefix, Func<string, List<string>> handler)> HostOps = new List<(string, Func<string, List<string>>)>();

	private static readonly List<(string prefix, Action<string> handler)> ClientOps = new List<(string, Action<string>)>();

	private static readonly List<Func<IEnumerable<string>>> JoinHandlers = new List<Func<IEnumerable<string>>>();

	/// <summary>This machine's channel view appeared (true) or went away (false). Main thread.</summary>
	public static event Action<bool> ChannelChanged;

	/// <summary>Host broadcasts queued from outside the handler system (flushed next frame).</summary>
	internal static readonly Queue<string> HostOutbox = new Queue<string>();

	public static bool Simulates(World world) => world != null && world.IsCreated && world.GetExistingSystem<PlayerManager>() != null;

	public static bool IsClient => Session.NetworkedPlayState == Platforms.NetworkedPlayState.Client;

	/// <summary>Host: requests whose op starts with <paramref name="opPrefix"/> ("desk.") go to <paramref name="handler"/>; it returns broadcasts.</summary>
	public static void RegisterHostOp(string opPrefix, Func<string, List<string>> handler) => HostOps.Add((opPrefix, handler));

	/// <summary>Everyone: broadcasts whose op starts with <paramref name="opPrefix"/> go to <paramref name="handler"/>.</summary>
	public static void RegisterClientOp(string opPrefix, Action<string> handler) => ClientOps.Add((opPrefix, handler));

	/// <summary>Host: a client's channel view appeared (it joined): <paramref name="handler"/> returns what it must get again (broadcasts).</summary>
	public static void RegisterJoinHandler(Func<IEnumerable<string>> handler) => JoinHandlers.Add(handler);

	internal static void RaiseChannelChanged(bool available)
	{
		try
		{
			ChannelChanged?.Invoke(available);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/Core] Channel change handler failed: " + ex.Message);
		}
	}

	/// <summary>Host: queue a broadcast.</summary>
	public static void Broadcast(string payload)
	{
		if (HostOutbox.Count < 64)
		{
			HostOutbox.Enqueue(payload);
		}
	}

	internal static List<string> DispatchHost(string text)
	{
		if (!SettingsSync.TryDecode(text, out _, out string op))
		{
			return null;
		}
		if (op.StartsWith("cfg.", StringComparison.Ordinal))
		{
			return SettingsSync.HostHandle(text);
		}
		if (op == ChannelEnvelope.OpHello)
		{
			// A late joiner: the replayed last update is only one message, so resend every module's state
			// and end the frame with a settings snapshot.
			List<string> replies = new List<string>();
			foreach (Func<IEnumerable<string>> handler in JoinHandlers)
			{
				try
				{
					IEnumerable<string> more = handler();
					if (more != null)
					{
						replies.AddRange(more);
					}
				}
				catch (Exception ex)
				{
					Debug.LogWarning("[QoL/Core] Join handler failed: " + ex.Message);
				}
			}
			SettingsSync.RequestSnapshot();
			return replies;
		}
		foreach ((string prefix, Func<string, List<string>> handler) in HostOps)
		{
			if (op.StartsWith(prefix, StringComparison.Ordinal))
			{
				return handler(text);
			}
		}
		return null;
	}

	internal static void DispatchClient(string text)
	{
		if (!SettingsSync.TryDecode(text, out _, out string op))
		{
			return;
		}
		if (op.StartsWith("cfg.", StringComparison.Ordinal))
		{
			// The host applies its own values directly; only clients take snapshots.
			if (IsClient)
			{
				SettingsSync.ClientReceive(text);
			}
			return;
		}
		foreach ((string prefix, Action<string> handler) in ClientOps)
		{
			if (op.StartsWith(prefix, StringComparison.Ordinal))
			{
				handler(text);
			}
		}
	}
}

/// <summary>Host: keeps the channel entity alive (survives scene changes, never saved).</summary>
public class EnsureCoreChannel : GenericSystemBase, IModSystem
{
	private EntityQuery _channel;

	protected override void Initialise()
	{
		base.Initialise();
		_channel = GetEntityQuery(typeof(SQolCoreChannel));
	}

	protected override void OnUpdate()
	{
		if (!CoreChannel.Simulates(base.World) || !_channel.IsEmptyIgnoreFilter)
		{
			return;
		}
		Entity entity = base.EntityManager.CreateEntity(typeof(SQolCoreChannel), typeof(CDoNotPersist), typeof(CPersistThroughSceneChanges));
		base.EntityManager.AddComponentData(entity, new CRequiresView
		{
			Type = CoreChannel.ChannelViewType,
			ViewMode = ViewMode.World
		});
		base.EntityManager.AddComponentData(entity, new CPosition(Vector3.zero));
		SettingsSync.ResetHost();
	}
}

/// <summary>Everyone: prefab of the channel's custom ViewType. Patched by the Core Harmony instance (nixdorfer.plateup.qol.core).</summary>
[HarmonyPatch(typeof(LocalViewRouter), "GetPrefab")]
internal static class CoreChannelPrefabPatch
{
	private static GameObject _prefab;

	[HarmonyPrefix]
	[QolGateExempt("Core channel: Core is never switched off; answers only for its own ViewType")]
	private static bool Prefix(ViewType view_type, ref GameObject __result)
	{
		if (view_type != CoreChannel.ChannelViewType)
		{
			return true;
		}
		if (_prefab == null)
		{
			_prefab = new GameObject("PlateUpQoLCoreChannel (template)");
			_prefab.AddComponent<CoreChannelView>();
			UnityEngine.Object.DontDestroyOnLoad(_prefab);
		}
		__result = _prefab;
		return false;
	}
}

/// <summary>Everyone (host included): the local end of the channel.</summary>
public class CoreChannelView : ResponsiveObjectView<AchievementDistributionView.ViewData, NameplateView.ResponseData>
{
	public static CoreChannelView Current;

	private static readonly Queue<string> Outbox = new Queue<string>();

	private bool _initialised;

	public override Type ResponseType => typeof(CoreRequestChannel);

	public static bool IsAvailable => Current != null;

	/// <summary>Client → host. False when there is no channel (single player never needs it).</summary>
	public static bool Send(string payload)
	{
		if (Current == null || Outbox.Count > 64)
		{
			return false;
		}
		Outbox.Enqueue(payload);
		return true;
	}

	public override void Initialise()
	{
		base.Initialise();
		_initialised = true;
		SetCurrent(this);
	}

	public override void Remove()
	{
		if (Current == this)
		{
			SetCurrent(null);
		}
		base.Remove();
	}

	protected override void OnDestroy()
	{
		if (Current == this)
		{
			SetCurrent(null);
		}
		base.OnDestroy();
	}

	private static void SetCurrent(CoreChannelView view)
	{
		if (Current != view)
		{
			Outbox.Clear();
			// New / no channel: the previous host's values no longer apply.
			SettingsSync.ResetClient();
			if (view != null && CoreChannel.IsClient)
			{
				// Ask the host for everything a late joiner misses (desk snapshot, settings snapshot).
				Outbox.Enqueue(ChannelEnvelope.Hello());
			}
			Current = view;
			CoreChannel.RaiseChannelChanged(view != null);
			return;
		}
		Current = view;
	}

	public override bool HasStateUpdate(out IResponseData state)
	{
		if (_initialised && Current == this && Outbox.Count > 0)
		{
			state = new NameplateView.ResponseData
			{
				NewName = Outbox.Dequeue()
			};
			return true;
		}
		state = null;
		return false;
	}

	protected override void UpdateData(AchievementDistributionView.ViewData data)
	{
		if (string.IsNullOrEmpty(data.Achievement))
		{
			return;
		}
		try
		{
			CoreChannel.DispatchClient(data.Achievement);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[QoL/Core] Channel message failed: " + ex.Message);
		}
	}
}

/// <summary>Host: receives requests, applies them, broadcasts snapshots / replies.</summary>
public class CoreRequestHandler : ViewSystemBase, IModSystem, IHandleStateUpdates
{
	private const int MaxPerFrame = 16;

	private readonly Queue<string> _inbox = new Queue<string>();

	private EntityQuery _channel;

	public Type HandleType => typeof(CoreRequestChannel);

	public void HandleStateUpdate(ViewIdentifier view_source, IResponseData status)
	{
		if (status is NameplateView.ResponseData data && !string.IsNullOrEmpty(data.NewName) && _inbox.Count < 256)
		{
			_inbox.Enqueue(data.NewName);
		}
	}

	protected override void Initialise()
	{
		base.Initialise();
		_channel = GetEntityQuery(typeof(SQolCoreChannel), typeof(CLinkedView));
	}

	protected override void OnUpdate()
	{
		if (!TryView(out ViewIdentifier view))
		{
			return;
		}
		int handled = 0;
		while (_inbox.Count > 0 && handled++ < MaxPerFrame)
		{
			string text = _inbox.Dequeue();
			try
			{
				List<string> replies = CoreChannel.DispatchHost(text);
				if (replies != null)
				{
					foreach (string reply in replies)
					{
						Send(view, reply);
					}
				}
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[QoL/Core] Request failed: " + ex.Message);
			}
		}
		int queued = 0;
		while (CoreChannel.HostOutbox.Count > 0 && queued++ < MaxPerFrame)
		{
			Send(view, CoreChannel.HostOutbox.Dequeue());
		}
		// Last update of the frame is a snapshot whenever anything host-controlled changed (late joiners get it replayed).
		if (SettingsSync.SnapshotPending)
		{
			Send(view, SettingsSync.EncodeSnapshot());
		}
	}

	private bool TryView(out ViewIdentifier view)
	{
		using NativeArray<CLinkedView> views = _channel.ToComponentDataArray<CLinkedView>(Allocator.Temp);
		view = views.Length > 0 ? views[0].Identifier : default;
		return views.Length > 0;
	}

	private void Send(ViewIdentifier view, string payload)
	{
		SendUpdate(view, new AchievementDistributionView.ViewData
		{
			Achievement = payload
		});
	}
}
