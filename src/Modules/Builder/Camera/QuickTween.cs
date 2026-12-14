using System;
using System.Collections.Generic;

namespace PlateUpQoL.Builder.CameraControl;

/// <summary>
/// Short, time-based ease-out used when the camera changes what it centres on (X, entering or leaving
/// a mode, the day start leaving build mode, the F8 editor opening on / closing back to the player):
/// the view reaches the new target in <see cref="Seconds"/> instead of gliding there with the slow
/// follow smoothing. The caller lerps from the pose it showed when the change started to the LIVE
/// target (which may move: a walking chef), with the weight returned by <see cref="Step"/>:
/// 1 - (1 - t / Seconds)^3. That curve is monotonic (no overshoot), ends with zero speed relative to
/// the target (the follow smoothing takes over without a jerk) and depends only on the elapsed time,
/// not on the frame rate. Pure (no Unity types): offline-tested in tests/PointerMathTests.
/// </summary>
public sealed class QuickTween
{
	/// <summary>Length of a centring change.</summary>
	public const float DefaultSeconds = 0.1f;

	/// <summary>Length of a change (F1 → Builder → Camera → camera move time; set by the settings binding, 0 = instant).</summary>
	public static float Setting = DefaultSeconds;

	public static float Seconds => Setting < 0.001f ? 0.001f : Setting;

	/// <summary>
	/// Longest frame time one step may consume (20 fps): below that the change is purely time-based; a
	/// single long frame (a hitch, e.g. the editor building its panels) does not skip the move in one frame.
	/// </summary>
	public const float MaxStep = 0.05f;

	/// <summary>The first step counts at most this much (30 fps), so time spent before the change started (a hitch right before it) is not part of it.</summary>
	public const float MaxFirstStep = 1f / 30f;

	private bool Fresh;

	/// <summary>Elapsed time of the running change.</summary>
	public float Elapsed { get; private set; }

	/// <summary>True while a change runs (until <see cref="Seconds"/> have passed).</summary>
	public bool Active { get; private set; }

	/// <summary>Current weight of the target (1 when idle), without advancing.</summary>
	public float Weight => Active ? Ease(Elapsed / Seconds) : 1f;

	/// <summary>Number of changes started (self-test).</summary>
	public int Starts { get; private set; }

	/// <summary>Starts (or restarts) a change. The caller stores the pose shown right now as the "from" pose.</summary>
	public void Start()
	{
		Elapsed = 0f;
		Active = true;
		Fresh = true;
		Starts++;
	}

	/// <summary>Stops a running change (the target pose is taken as is).</summary>
	public void Stop()
	{
		Active = false;
		Elapsed = Seconds;
	}

	/// <summary>Advances by <paramref name="dt"/> and returns the weight of the target (1 = arrived; 1 when idle).</summary>
	public float Step(float dt)
	{
		if (!Active)
		{
			return 1f;
		}
		if (dt > 0f && !float.IsNaN(dt))
		{
			Elapsed += Math.Min(dt, Fresh ? MaxFirstStep : MaxStep);
		}
		Fresh = false;
		float w = Ease(Elapsed / Seconds);
		if (Elapsed >= Seconds)
		{
			Active = false;
		}
		return w;
	}

	/// <summary>Cubic ease-out on [0, 1] (clamped).</summary>
	public static float Ease(float u)
	{
		if (!(u > 0f))
		{
			return 0f;
		}
		if (u >= 1f)
		{
			return 1f;
		}
		float v = 1f - u;
		return 1f - v * v * v;
	}

	/// <summary>Largest jump of the camera position allowed for a cut into the own camera: this share of the camera distance ...</summary>
	public const float CutShare = 0.05f;

	/// <summary>... but at least this many metres.</summary>
	public const float CutMetres = 0.3f;

	/// <summary>Largest jump of the camera angle allowed for a cut into the own camera (degrees).</summary>
	public const float CutDegrees = 1.5f;

	/// <summary>
	/// Game camera -> own camera may be a cut (no 2 s brain blend) only when the own camera starts where the
	/// rendered camera was last frame (for a quick change: where the change starts). A start elsewhere (the
	/// lot fit switching on, a zoom kept from before a scene change) keeps the game's blend: a cut there
	/// would be a one-frame pop.
	/// </summary>
	public static bool SeamlessCut(float positionJump, float angleJump, float distance)
	{
		if (float.IsNaN(positionJump) || float.IsNaN(angleJump))
		{
			return false;
		}
		float limit = Math.Max(CutMetres, CutShare * (distance > 0f ? distance : 0f));
		return positionJump <= limit && angleJump <= CutDegrees;
	}

	/// <summary>Inverse of the smoothstep 3u^2 - 2u^3 on [0, 1] (bisection), to hand a quick blend back to the slow editor blend without a jump.</summary>
	public static float InverseSmoothStep(float s)
	{
		if (!(s > 0f))
		{
			return 0f;
		}
		if (s >= 1f)
		{
			return 1f;
		}
		double lo = 0.0;
		double hi = 1.0;
		for (int i = 0; i < 30; i++)
		{
			double mid = (lo + hi) * 0.5;
			double v = mid * mid * (3.0 - 2.0 * mid);
			if (v < s)
			{
				lo = mid;
			}
			else
			{
				hi = mid;
			}
		}
		return (float)((lo + hi) * 0.5);
	}

	/// <summary>Pure checks (offline tests and the in-game self-test): list of failed rules.</summary>
	public static List<string> SelfCheck()
	{
		List<string> fails = new List<string>();
		if (Ease(0f) != 0f || Ease(1f) != 1f || Ease(-1f) != 0f || Ease(2f) != 1f)
		{
			fails.Add("ease ends");
		}
		float prev = 0f;
		for (int i = 1; i <= 1000; i++)
		{
			float e = Ease(i / 1000f);
			if (e < prev || e > 1f)
			{
				fails.Add("ease monotonic / no overshoot at " + i);
				break;
			}
			prev = e;
		}
		if (Math.Abs(Ease(0.5f) - 0.875f) > 1e-5f)
		{
			fails.Add("ease half way = 0.875");
		}
		foreach (float fps in new float[5] { 30f, 60f, 90f, 144f, 240f })
		{
			QuickTween q = new QuickTween();
			q.Start();
			float dt = 1f / fps;
			float first = q.Step(dt);
			int steps = 1;
			while (q.Active && steps < 1000)
			{
				q.Step(dt);
				steps++;
			}
			float arrival = steps * dt;
			if (arrival > Seconds + dt + 1e-4f || arrival < Seconds - 1e-4f)
			{
				fails.Add("arrival at " + fps + " fps = " + arrival);
			}
			if (!(first > 0f) || first > Ease(dt / Seconds) + 1e-5f)
			{
				fails.Add("first step at " + fps + " fps = " + first);
			}
		}
		QuickTween a = new QuickTween();
		QuickTween b = new QuickTween();
		a.Start();
		b.Start();
		float wa = 0f;
		for (int i = 0; i < 3; i++)
		{
			wa = a.Step(1f / 60f);
		}
		b.Step(1f / 60f);
		float wb = b.Step(1f / 30f);
		if (Math.Abs(wa - wb) > 1e-4f)
		{
			fails.Add("frame rate independent: " + wa + " vs " + wb);
		}
		// A hitch does not skip the move: the first step counts at most 1/30 s, later ones at most 1/20 s.
		QuickTween h = new QuickTween();
		h.Start();
		float h1 = h.Step(0.08f);
		float h2 = h.Step(0.2f);
		if (Math.Abs(h1 - Ease(MaxFirstStep / Seconds)) > 1e-4f || Math.Abs(h2 - Ease((MaxFirstStep + MaxStep) / Seconds)) > 1e-4f || h1 > 0.8f)
		{
			fails.Add("hitch capped: " + h1 + ", " + h2);
		}
		QuickTween idle = new QuickTween();
		if (idle.Step(0.016f) != 1f || idle.Active)
		{
			fails.Add("idle weight 1");
		}
		// Moving target (walking chef): lands exactly on the target, monotonic towards it while it stands.
		QuickTween m = new QuickTween();
		m.Start();
		float from = 0f;
		float target = 4f;
		float shown = from;
		float last = float.MaxValue;
		while (m.Active)
		{
			target += 0.05f;
			shown = from + (target - from) * m.Step(1f / 60f);
			if (Math.Abs(target - shown) > last + 1e-4f)
			{
				fails.Add("approach monotonic");
				break;
			}
			last = Math.Abs(target - shown);
		}
		if (Math.Abs(shown - target) > 1e-5f)
		{
			fails.Add("lands on the moving target");
		}
		m.Start();
		if (!m.Active || m.Elapsed != 0f || m.Starts != 2)
		{
			fails.Add("restart");
		}
		m.Stop();
		if (m.Active || m.Step(0.01f) != 1f)
		{
			fails.Add("stop");
		}
		for (int i = 0; i <= 20; i++)
		{
			float x = i / 20f;
			float s = x * x * (3f - 2f * x);
			if (Math.Abs(InverseSmoothStep(s) - x) > 1e-4f)
			{
				fails.Add("inverse smoothstep at " + x);
				break;
			}
		}
		// Cut into the own camera only from where the view was (no pop): small jumps cut, a lot-fit or kept-zoom start blends.
		if (!SeamlessCut(0f, 0f, 20f) || !SeamlessCut(0.9f, 1f, 20f) || SeamlessCut(1.1f, 0f, 20f) || SeamlessCut(0f, 2f, 20f) || !SeamlessCut(0.3f, 0f, 1f) || SeamlessCut(0.31f, 0f, 1f) || SeamlessCut(float.NaN, 0f, 20f) || SeamlessCut(6f, 0f, 20f))
		{
			fails.Add("seamless cut limits");
		}
		return fails;
	}
}
