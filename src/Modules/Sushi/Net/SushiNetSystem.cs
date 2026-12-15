using System;
using Kitchen;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Net;
using PlateUpQoL.Sushi.Ecs;
using PlateUpQoL.Sushi.Geometry;
using PlateUpQoL.Sushi.Geometry.Game;
using PlateUpQoL.Sushi.Logic;
using PlateUpQoL.Sushi.Net.Logic;
using PlateUpQoL.Sushi.Runtime;
using Unity.Entities;

namespace PlateUpQoL.Sushi.Net;

/// <summary>
/// Host: publishes the belt to every player (WP16) and answers the clients' site requests. <c>sushi.track</c> on every change of
/// the applied track and every <see cref="TrackRepeat"/> s (late joiners); <c>sushi.phase</c> every <see cref="PhasePeriod"/> s while
/// the loops run, every <see cref="IdlePeriod"/> s otherwise (and at once when they start / stop). Module off: nothing is pushed
/// (QolNet would drop it anyway), site requests are refused by QolNet before they get here.
/// </summary>
[UpdateAfter(typeof(SushiMoveSystem))]
public class SushiNetSystem : GameSystemBase, IModSystem
{
	public const float TrackRepeat = 3f;

	public const float PhasePeriod = 0.5f;

	public const float IdlePeriod = 2f;

	private int _trackVersion = -1;

	private string _trackPayload;

	private uint _trackHash;

	private float _nextTrack;

	private float _nextPhase;

	private bool _wasRunning;

	private long _seq;

	/// <summary>Pushes since start (self-test).</summary>
	public static int TrackPushes { get; private set; }

	public static int PhasePushes { get; private set; }

	/// <summary>The last phase payload pushed (self-test).</summary>
	public static string LastPhase { get; private set; }

	protected override void OnUpdate()
	{
		bool on = QolGate.Sushi;
		try
		{
			AnswerSites(on);
			if (!on || !QolNet.IsAuthority || !HasSingleton<SKitchenMarker>())
			{
				_trackVersion = -1;
				return;
			}
			float now = UnityEngine.Time.realtimeSinceStartup;
			if (_trackVersion != SushiHost.Version || now >= _nextTrack)
			{
				if (_trackVersion != SushiHost.Version)
				{
					_trackVersion = SushiHost.Version;
					_trackPayload = SushiWire.EncodeTrack(SushiHost.Track);
					_trackHash = SushiWire.Hash(SushiHost.Track);
					_nextPhase = 0f;
				}
				_nextTrack = now + TrackRepeat;
				QolNet.Push(QolNetTopics.SushiTrack, _trackPayload);
				TrackPushes++;
			}
			SushiRunLayout layout = SushiHost.Layout;
			bool running = SushiHost.IsDay && !layout.IsEmpty;
			if (running != _wasRunning || now >= _nextPhase)
			{
				_wasRunning = running;
				_nextPhase = now + (running ? PhasePeriod : IdlePeriod);
				float[] phases = new float[layout.Loops.Count];
				for (int i = 0; i < phases.Length; i++)
				{
					phases[i] = layout.Loops[i].Phase;
				}
				LastPhase = SushiWire.EncodePhase(new SushiPhaseMessage
				{
					Seq = ++_seq,
					Running = running,
					Slow = SushiHost.SlowSpeed,
					FastMul = SushiHost.FastMul,
					TrackHash = _trackHash,
					Phases = phases
				});
				QolNet.Push(QolNetTopics.SushiPhase, LastPhase);
				PhasePushes++;
			}
		}
		catch (Exception ex)
		{
			SushiModule.WarnOnce("net", ex);
		}
	}

	private void AnswerSites(bool on)
	{
		if (SushiNet.SiteRequests.Count == 0)
		{
			return;
		}
		string payload = null;
		if (on && HasSingleton<SKitchenMarker>())
		{
			SushiSite site = SushiSiteReader.ReadLive(EntityManager, TileManager, e => SushiEcs.IsOwn(EntityManager, e));
			int? balance = TryGetSingleton(out SMoney money) ? money.Amount : (int?)null;
			payload = SushiWire.EncodeSite(new SushiSiteSnapshot { Site = site, Balance = balance, TrackHash = SushiWire.Hash(SushiHost.Track) });
		}
		foreach (QolNetRequest r in SushiNet.SiteRequests)
		{
			if (payload != null)
			{
				r.Reply(ok: true, payload);
			}
			else
			{
				r.Reply(ok: false, null, on ? SushiApplyRules.KeyFailed : QolNet.ModuleOffError);
			}
		}
		SushiNet.SiteRequests.Clear();
	}
}
