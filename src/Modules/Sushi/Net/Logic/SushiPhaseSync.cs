using System;
using PlateUpQoL.Sushi.Logic;

namespace PlateUpQoL.Sushi.Net.Logic;

/// <summary>
/// Client side of <c>sushi.phase</c> (pure, offline tested): the client moves its copy of the loops itself every frame
/// (extrapolation at the host's speeds while the host says they run) and pulls them towards the host's phases when a push
/// arrives. A small difference (the push's travel time, frame jitter) is corrected smoothly over <see cref="SoftSeconds"/>
/// (plates never jump back, U5 "smooth"); a difference above <see cref="HardSnap"/> tiles (a stall, a late join) is applied at
/// once. Phases apply only to the same track (hash) and the same loop count; a repeated push is ignored.
/// </summary>
public sealed class SushiPhaseSync
{
	/// <summary>A difference above this (tiles of arc length) is applied at once.</summary>
	public const float HardSnap = 0.5f;

	/// <summary>Time over which a small difference is corrected.</summary>
	public const float SoftSeconds = 0.3f;

	/// <summary>Without a push for this long the loops stop (host gone or paused).</summary>
	public const float StaleSeconds = 2.5f;

	public bool Running { get; private set; }

	public float Slow { get; private set; } = SushiSpeeds.DefaultSlow;

	public float FastMul { get; private set; } = SushiSpeeds.DefaultFastMul;

	public long LastSeq { get; private set; } = -1;

	/// <summary>Seconds since the last accepted push.</summary>
	public float SinceLast { get; private set; } = float.MaxValue;

	public int Received { get; private set; }

	public int Ignored { get; private set; }

	public int HardSnaps { get; private set; }

	private float[] _error = new float[0];

	private SushiRunLayout _layout;

	/// <summary>Forgets everything (another game, another track).</summary>
	public void Reset()
	{
		Running = false;
		LastSeq = -1;
		SinceLast = float.MaxValue;
		_error = new float[0];
		_layout = null;
	}

	/// <summary>Signed shortest way from <paramref name="from"/> to <paramref name="to"/> on a loop of <paramref name="length"/>, in (-length/2, length/2].</summary>
	public static float ShortestDelta(float length, float from, float to)
	{
		if (!(length > 0f))
		{
			return 0f;
		}
		float d = (to - from) % length;
		if (d > length / 2f)
		{
			d -= length;
		}
		else if (d <= -length / 2f)
		{
			d += length;
		}
		return d;
	}

	/// <summary>
	/// A host push for <paramref name="layout"/> (the client's running copy of the track whose hash is <paramref name="trackHash"/>).
	/// False when ignored (older push, other track, other loop count).
	/// </summary>
	public bool Receive(SushiPhaseMessage m, SushiRunLayout layout, uint trackHash)
	{
		if (m == null || layout == null)
		{
			Ignored++;
			return false;
		}
		// QolNet delivers pushes in order: only the same push twice is ignored (a restarted host counts from 1 again)
		if (m.Seq == LastSeq)
		{
			Ignored++;
			return false;
		}
		if (m.TrackHash != trackHash || m.Phases == null || m.Phases.Length != layout.Loops.Count)
		{
			Ignored++;
			return false;
		}
		Bind(layout);
		LastSeq = m.Seq;
		SinceLast = 0f;
		Received++;
		Running = m.Running;
		if (m.Slow > 0f)
		{
			Slow = m.Slow;
		}
		if (m.FastMul > 0f)
		{
			FastMul = m.FastMul;
		}
		for (int i = 0; i < layout.Loops.Count; i++)
		{
			SushiRunLoop loop = layout.Loops[i];
			float d = ShortestDelta(loop.Loop.Length, loop.Phase, m.Phases[i]);
			if (Math.Abs(d) > HardSnap)
			{
				loop.Phase = loop.Loop.Wrap(m.Phases[i]);
				_error[i] = 0f;
				HardSnaps++;
			}
			else
			{
				_error[i] = d;
			}
		}
		return true;
	}

	/// <summary>One client frame: moves the loops while running and applies part of the pending correction.</summary>
	public void Tick(SushiRunLayout layout, float dt)
	{
		if (layout == null || !(dt > 0f))
		{
			return;
		}
		Bind(layout);
		if (SinceLast < float.MaxValue)
		{
			SinceLast += dt;
		}
		if (SinceLast > StaleSeconds)
		{
			Running = false;
		}
		if (Running)
		{
			layout.Advance(dt, Slow, FastMul);
		}
		float k = Math.Min(1f, dt / SoftSeconds);
		for (int i = 0; i < _error.Length && i < layout.Loops.Count; i++)
		{
			if (_error[i] == 0f)
			{
				continue;
			}
			float c = Math.Abs(_error[i]) < 1e-4f ? _error[i] : _error[i] * k;
			layout.Loops[i].Advance(c);
			_error[i] -= c;
		}
	}

	/// <summary>Pending correction of a loop (tests).</summary>
	public float Error(int loop) => loop >= 0 && loop < _error.Length ? _error[loop] : 0f;

	private void Bind(SushiRunLayout layout)
	{
		if (!ReferenceEquals(layout, _layout) || _error.Length != layout.Loops.Count)
		{
			_layout = layout;
			_error = new float[layout.Loops.Count];
		}
	}
}
