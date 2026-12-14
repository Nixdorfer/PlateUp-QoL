using System;
using Kitchen.Layouts;
using UnityEngine;

namespace RestaurantFreeBuild;

/// <summary>Host state pushed to every player (clients have no simulation and cannot read it).</summary>
[Serializable]
public class HostState
{
	public bool Ready;

	public int Revision;

	public bool Costs;

	/// <summary>Restaurant coins, -1 when unknown.</summary>
	public int Balance = -1;

	public bool CanUndoAll;

	public int UndoAllRefund;

	public bool Busy;

	/// <summary><see cref="LayoutDigest"/> of the applied layout.</summary>
	public string Digest = "";
}

[Serializable]
public class ApplyRequest
{
	/// <summary>Digest of the layout the draft was made on; the host rejects stale drafts.</summary>
	public string Base;

	/// <summary><see cref="EditOps.Encode"/> of the draft's changes.</summary>
	public string Ops;
}

/// <summary>
/// FreeBuild requests on the generic <see cref="NetChannel"/>. Host side: handlers validate and
/// queue <see cref="ConstructionJob"/>s. Player side: <see cref="State"/> mirrors the host.
/// </summary>
public static class FreeBuildService
{
	public const string StateTopic = "fb.state";

	public const string ApplyOp = "fb.apply";

	public const string UndoAllOp = "fb.undoall";

	public const string CostsOp = "fb.costs";

	public const string StateOp = "fb.getstate";

	/// <summary>Seconds after which a pushed state is considered stale.</summary>
	public const float StateTtl = 10f;

	private static bool Registered;

	public static HostState State { get; private set; } = new HostState();

	public static float StateReceived { get; private set; } = -100f;

	/// <summary>True when the host says building is possible now and the state is fresh.</summary>
	public static bool HostReady => State.Ready && Time.realtimeSinceStartup - StateReceived < StateTtl;

	public static void Register()
	{
		if (Registered)
		{
			return;
		}
		Registered = true;
		NetChannel.RegisterHandler(ApplyOp, HandleApply);
		NetChannel.RegisterHandler(UndoAllOp, HandleUndoAll);
		NetChannel.RegisterHandler(CostsOp, HandleCosts);
		NetChannel.RegisterHandler(StateOp, HandleGetState);
		NetChannel.Subscribe(StateTopic, OnState);
	}

	private static void OnState(string json)
	{
		try
		{
			HostState s = JsonUtility.FromJson<HostState>(json);
			if (s != null)
			{
				State = s;
				StateReceived = Time.realtimeSinceStartup;
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Bad host state: " + ex.Message);
		}
	}

	private static ConstructionSystem RequireSystem(NetRequest req)
	{
		ConstructionSystem cs = ConstructionSystem.Current;
		if (cs == null || !cs.Ready)
		{
			req.Reply(ok: false, null, "Стройка доступна хосту между днями. Зайди в ресторан и дождись загрузки.");
			return null;
		}
		if (cs.Busy)
		{
			req.Reply(ok: false, null, "Применяем планировку…");
			return null;
		}
		return cs;
	}

	private static void HandleApply(NetRequest req)
	{
		ConstructionSystem cs = RequireSystem(req);
		if (cs == null)
		{
			return;
		}
		ApplyRequest data = JsonUtility.FromJson<ApplyRequest>(req.Payload);
		LayoutBlueprint current = cs.Read();
		if (data == null || data.Base != LayoutDigest.Of(current))
		{
			req.Reply(ok: false, null, "err.conflict");
			return;
		}
		LayoutBlueprint next = new LayoutBlueprint(current);
		if (EditOps.Apply(next, EditOps.Decode(data.Ops), strict: true) == 0)
		{
			req.Reply(ok: false, null, "err.nothing");
			return;
		}
		string error = cs.Enqueue(new ConstructionJob
		{
			Layout = next,
			Paid = ConstructionCosts.Enabled,
			Request = req
		});
		if (error != null)
		{
			req.Reply(ok: false, null, error);
		}
	}

	private static void HandleUndoAll(NetRequest req)
	{
		ConstructionSystem cs = RequireSystem(req);
		if (cs == null)
		{
			return;
		}
		if (cs.Origin == null)
		{
			req.Reply(ok: false, null, "err.nothingTonight");
			return;
		}
		string error = cs.Enqueue(new ConstructionJob
		{
			Layout = new LayoutBlueprint(cs.Origin),
			UndoAll = true,
			Request = req
		});
		if (error != null)
		{
			req.Reply(ok: false, null, error);
		}
	}

	private static void HandleCosts(NetRequest req)
	{
		ConstructionSystem cs = ConstructionSystem.Current;
		if (cs != null && cs.Busy)
		{
			req.Reply(ok: false, null, "Применяем планировку…");
			return;
		}
		ConstructionCosts.Set(req.Payload == "on");
		req.Reply(ok: true, ConstructionCosts.Enabled ? "on" : "off");
	}

	private static void HandleGetState(NetRequest req)
	{
		ConstructionSystem cs = ConstructionSystem.Current;
		HostState s = (cs != null) ? cs.BuildState() : new HostState
		{
			Costs = ConstructionCosts.Enabled
		};
		string json = JsonUtility.ToJson(s);
		NetChannel.Push(StateTopic, json);
		req.Reply(ok: true, json);
	}

	/// <summary>Apply requests this player sent (self-test: a cancelled drag never sends one).</summary>
	public static int ApplyRequests { get; private set; }

	public static string RequestApply(EditSession session, Action<NetMessage> onReply)
	{
		ApplyRequests++;
		ApplyRequest r = new ApplyRequest
		{
			Base = session.BaselineDigest,
			Ops = EditOps.Encode(session.Ops())
		};
		return NetChannel.Send(ApplyOp, JsonUtility.ToJson(r), onReply);
	}

	public static string RequestUndoAll(Action<NetMessage> onReply) => NetChannel.Send(UndoAllOp, "", onReply);

	public static string RequestCosts(bool on, Action<NetMessage> onReply) => NetChannel.Send(CostsOp, on ? "on" : "off", onReply);

	public static string RequestState(Action<NetMessage> onReply = null)
	{
		return NetChannel.Send(StateOp, "", delegate(NetMessage m)
		{
			if (m.Ok)
			{
				OnState(m.Payload);
			}
			onReply?.Invoke(m);
		});
	}
}
