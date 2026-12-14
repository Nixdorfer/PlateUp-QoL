using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cinemachine;
using Kitchen;
using RestaurantFreeBuild.CameraControl;
using RestaurantFreeBuild.Options;
using RestaurantFreeBuild.Pointer;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RestaurantFreeBuild.Crane;

/// <summary>
/// Phase of <c>--freebuild-selftest</c> (host, night, right before the camera modes phase): every
/// change of what the camera centres on reaches its target within ~100 ms (limit 150 ms incl. frame
/// slack), smoothly (eased, at least one in-between frame, no overshoot). Measured on the RENDERED
/// camera (Camera.main after Cinemachine, read at the end of each frame), so a Cinemachine brain blend
/// would show too. A watcher keeps recording every centring change until the end of the self-test, so
/// the day start out of build mode (last phase) is measured as well (<see cref="QuickDayStartCheck"/>).
/// </summary>
internal static partial class CraneSelfTest
{
	/// <summary>Arrival limit (target 100 ms + frame slack).</summary>
	private const float QuickLimitMs = 150f;

	private const float QuickPosTolerance = 0.1f;

	private const float QuickAngleTolerance = 0.5f;

	/// <summary>How long after a start the rendered pose is recorded (the last frame is the settled pose).</summary>
	private const float QuickWindow = 0.7f;

	private sealed class QuickFrame
	{
		public float Time;

		public float Dt;

		public Vector3 Position;

		public Quaternion Rotation;

		public float CentreToPlayer;

		/// <summary>Floor point in the middle of the screen (x, z; NaN when the centre ray misses the floor).</summary>
		public Vector3 Centre;

		public string Debug;
	}

	private sealed class QuickRecord
	{
		public int Number;

		public string Reason;

		public string Label;

		public float Start;

		/// <summary>Time of the trigger (frame the test queued the key / opened the editor, or the frame the day start left build mode).</summary>
		public float Trigger = float.NaN;

		public bool DayStart;

		public readonly List<QuickFrame> Frames = new List<QuickFrame>();

		public bool Done;
	}

	/// <summary>Records the rendered camera after every centring change (end of frame, after Cinemachine).</summary>
	private sealed class QuickWatch : MonoBehaviour
	{
		public static QuickWatch Instance;

		public readonly List<QuickRecord> Records = new List<QuickRecord>();

		/// <summary>Label of the next change (set by the test right before its trigger).</summary>
		public string NextLabel;

		/// <summary>Time of the next change's trigger (set by the test in the frame it queues the input).</summary>
		public float NextTrigger = float.NaN;

		private int LeftSeen = -1;

		/// <summary>Time of the frame the day start last left build mode.</summary>
		private float DayLeaveTime = float.NaN;

		private int Seen = -1;

		private int DayStarts;

		private IEnumerator Start()
		{
			WaitForEndOfFrame end = new WaitForEndOfFrame();
			while (true)
			{
				yield return end;
				try
				{
					Sample();
				}
				catch (System.Exception ex)
				{
					SelfTest.Line("WARN quick watch: " + ex.Message);
				}
			}
		}

		private void Sample()
		{
			PointerCamera cam = PointerCamera.Instance;
			Camera main = Camera.main;
			if (cam == null || main == null)
			{
				return;
			}
			if (Seen < 0)
			{
				Seen = cam.QuickStarts;
				DayStarts = CraneFeature.LeftAtDayStart;
			}
			if (CraneFeature.LeftAtDayStart != LeftSeen)
			{
				if (LeftSeen >= 0)
				{
					DayLeaveTime = Time.unscaledTime - Mathf.Min(Time.unscaledDeltaTime, QuickTween.MaxFirstStep);
				}
				LeftSeen = CraneFeature.LeftAtDayStart;
			}
			if (cam.QuickStarts != Seen)
			{
				Seen = cam.QuickStarts;
				bool day = CraneFeature.LeftAtDayStart != DayStarts;
				DayStarts = CraneFeature.LeftAtDayStart;
				QuickRecord rec = new QuickRecord
				{
					Number = Records.Count + 1,
					Reason = cam.QuickReason,
					Label = day ? "day-start" : (NextLabel ?? cam.QuickReason),
					Start = cam.QuickStartTime,
					Trigger = day ? DayLeaveTime : NextTrigger,
					DayStart = day
				};
				NextLabel = null;
				NextTrigger = float.NaN;
				// The pose shown right before the change (last frame).
				if (Last != null)
				{
					rec.Frames.Add(Last);
				}
				Records.Add(rec);
			}
			QuickFrame f = new QuickFrame
			{
				Time = Time.unscaledTime,
				Dt = Time.unscaledDeltaTime,
				Position = main.transform.position,
				Rotation = main.transform.rotation,
				CentreToPlayer = ScreenCentreOffset(cam.CentreTarget),
				Centre = ScreenCentrePoint(),
				Debug = cam.QuickDebug
			};
			foreach (QuickRecord r in Records)
			{
				if (!r.Done)
				{
					r.Frames.Add(f);
					r.Done = f.Time - r.Start > QuickWindow;
				}
			}
			Last = f;
		}

		private QuickFrame Last;
	}

	private static Vector3 ScreenCentrePoint()
	{
		Camera main = Camera.main;
		if (main == null)
		{
			return new Vector3(float.NaN, 0f, float.NaN);
		}
		Ray ray = main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
		if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float enter) || enter <= 0f)
		{
			return new Vector3(float.NaN, 0f, float.NaN);
		}
		return ray.GetPoint(enter);
	}

	private static QuickWatch Watch
	{
		get
		{
			if (QuickWatch.Instance == null)
			{
				GameObject go = new GameObject("FreeBuild SelfTest QuickWatch");
				Object.DontDestroyOnLoad(go);
				QuickWatch.Instance = go.AddComponent<QuickWatch>();
			}
			return QuickWatch.Instance;
		}
	}

	/// <summary>Result of one recorded change.</summary>
	private struct QuickResult
	{
		public bool Ok;

		public bool Moved;

		public float ReachMs;

		/// <summary>Arrival measured from the trigger (input / day start), NaN when the trigger is unknown.</summary>
		public float FromTriggerMs;

		public string Detail;
	}

	/// <summary>
	/// Judges one record: total move (from the pose before the change to the settled pose), arrival time
	/// (first frame whose screen-centre floor point is within 0.1 m of the settled one and whose angle is
	/// within 0.5 deg, from the frame the change started on; the camera distance is not part of it, since
	/// the game camera itself may still be settling, e.g. at the day start), monotonic approach of the
	/// whole pose (no overshoot), at least one in-between frame and no single frame doing most of the move
	/// (no pop).
	/// </summary>
	private static QuickResult Judge(QuickRecord rec, bool wantPlayer)
	{
		QuickResult res = default(QuickResult);
		List<QuickFrame> fr = rec.Frames;
		if (fr.Count < 3 || !rec.Done)
		{
			res.Detail = "frames=" + fr.Count + " done=" + rec.Done;
			return res;
		}
		QuickFrame first = fr[0];
		QuickFrame last = fr[fr.Count - 1];
		// Centring changes are judged on the floor point in the middle of the screen (the game camera's own
		// distance may change meanwhile: at the day start vanilla re-frames its target group); editor
		// changes (height and tilt) on the whole camera position.
		bool whole = rec.Reason == "editor-open" || rec.Reason == "editor-close";
		System.Func<QuickFrame, Vector3> at = whole ? (System.Func<QuickFrame, Vector3>)(q => q.Position) : (q => new Vector3(q.Centre.x, 0f, q.Centre.z));
		float totalPos = Vector3.Distance(at(first), at(last));
		float totalAng = Quaternion.Angle(first.Rotation, last.Rotation);
		res.Moved = totalPos > 0.3f || totalAng > 2f;
		float reach = float.NaN;
		float prevPos = float.PositiveInfinity;
		float prevAng = float.PositiveInfinity;
		bool monotonic = true;
		int between = 0;
		float maxStep = 0f;
		float worstDt = 0f;
		for (int i = 1; i < fr.Count; i++)
		{
			QuickFrame f = fr[i];
			float dp = Vector3.Distance(at(f), at(last));
			float da = Quaternion.Angle(f.Rotation, last.Rotation);
			if (dp > prevPos + 0.02f || da > prevAng + 0.2f)
			{
				monotonic = false;
			}
			prevPos = dp;
			prevAng = da;
			float fracPos = totalPos > 1e-3f ? dp / totalPos : 0f;
			float fracAng = totalAng > 1e-3f ? da / totalAng : 0f;
			float frac = Mathf.Max(fracPos, fracAng);
			if (frac > 0.02f && frac < 0.98f)
			{
				between++;
			}
			float stepPos = totalPos > 1e-3f ? Vector3.Distance(at(f), at(fr[i - 1])) / totalPos : 0f;
			float stepAng = totalAng > 1e-3f ? Quaternion.Angle(f.Rotation, fr[i - 1].Rotation) / totalAng : 0f;
			if (f.Time - rec.Start < 0.25f)
			{
				maxStep = Mathf.Max(maxStep, Mathf.Max(stepPos, stepAng));
				worstDt = Mathf.Max(worstDt, f.Dt);
			}
			float dc = FlatDistance(f.Centre, last.Centre);
			if (float.IsNaN(reach) && !float.IsNaN(dc) && dc < QuickPosTolerance && da < QuickAngleTolerance)
			{
				reach = (f.Time - rec.Start) * 1000f;
			}
		}
		res.ReachMs = reach;
		// Also from the trigger itself (key, F8, the day start leaving build mode): a change that starts
		// late (e.g. the editor's set-up holding the view) counts as late, not only the tween's own time.
		float fromTrigger = float.IsNaN(rec.Trigger) || float.IsNaN(reach) ? float.NaN : reach + (rec.Start - rec.Trigger) * 1000f;
		res.FromTriggerMs = fromTrigger;
		bool triggerOk = !float.IsNaN(rec.Trigger) && !float.IsNaN(fromTrigger) && fromTrigger <= QuickLimitMs;
		// One frame may do most of the move only when the frame itself is long (a 30 fps frame is a third of the change).
		bool noPop = between >= 1 && (maxStep <= 0.8f || worstDt > 0.045f);
		bool centred = !wantPlayer || last.CentreToPlayer < 0.3f;
		res.Ok = res.Moved && !float.IsNaN(reach) && reach <= QuickLimitMs && triggerOk && monotonic && noPop && centred;
		res.Detail = rec.Label + "(" + rec.Reason + ") " + (whole ? "camera" : "centre") + " move=" + totalPos.ToString("0.00") + "m/" + totalAng.ToString("0.0") + "deg reached=" + (float.IsNaN(reach) ? "never" : reach.ToString("0") + "ms") + " from-trigger=" + (float.IsNaN(fromTrigger) ? "unknown" : fromTrigger.ToString("0") + "ms") + " monotonic=" + monotonic + " between=" + between + " maxStep=" + maxStep.ToString("0.00") + " dt=" + (worstDt * 1000f).ToString("0") + "ms centre-to-player=" + last.CentreToPlayer.ToString("0.00") + " frames=" + fr.Count;
		return res;
	}

	/// <summary>Waits for the change started by the last trigger to be recorded and judges it.</summary>
	private static IEnumerator QuickExpect(string check, int recordsBefore, bool wantPlayer, bool mustMove = true)
	{
		QuickWatch w = Watch;
		float end = Time.realtimeSinceStartup + 3f;
		while (Time.realtimeSinceStartup < end && (w.Records.Count <= recordsBefore || !w.Records[w.Records.Count - 1].Done))
		{
			yield return null;
		}
		if (w.Records.Count <= recordsBefore)
		{
			SelfTest.Check(check, ok: false, "no centring change recorded (starts=" + PointerCamera.Instance?.QuickStarts + ")");
			yield break;
		}
		QuickRecord rec = w.Records[w.Records.Count - 1];
		QuickResult res = Judge(rec, wantPlayer);
		bool extra = w.Records.Count == recordsBefore + 1;
		string open = rec.Reason == "editor-open" ? (" (F8 -> change start " + (PointerCamera.Instance.EditOpenDelay * 1000f).ToString("0") + "ms: the editor builds its panels first)") : "";
		SelfTest.Check(check, (res.Ok || (!mustMove && !res.Moved)) && extra, res.Detail + open + (extra ? "" : (" changes=" + (w.Records.Count - recordsBefore))));
	}

	/// <summary>Brain blend the game uses for camera switches (diagnostics) and the override for the own camera.</summary>
	private static string BrainInfo()
	{
		Camera main = Camera.main;
		CinemachineBrain brain = main != null ? main.GetComponent<CinemachineBrain>() : null;
		if (brain == null)
		{
			return "no brain";
		}
		return "cuts=" + PointerCamera.BlendCuts + " default blend=" + brain.m_DefaultBlend.m_Style + " " + brain.m_DefaultBlend.m_Time.ToString("0.00") + "s custom=" + (brain.m_CustomBlends != null) + " active blend=" + (brain.ActiveBlend != null);
	}

	private const float WalkHold = 0.3f;

	/// <summary>True while the Cinemachine brain blends two cameras (a hand-back at the same pose must be a cut).</summary>
	private static bool BrainBlending()
	{
		Camera main = Camera.main;
		CinemachineBrain brain = main != null ? main.GetComponent<CinemachineBrain>() : null;
		return brain != null && brain.ActiveBlend != null;
	}

	/// <summary>Walks the chef (real WASD) until it stands at least <paramref name="distance"/> from the map-centred focus.</summary>
	private static IEnumerator WalkAway(PointerCamera cam, float distance)
	{
		return WalkAway(() => cam.VanillaFocus, distance);
	}

	/// <summary>Walks the chef (real WASD) until it stands at least <paramref name="distance"/> from <paramref name="from"/>.</summary>
	private static IEnumerator WalkAway(System.Func<Vector3> from, float distance)
	{
		Key[] keys = new Key[4] { Key.D, Key.A, Key.S, Key.W };
		int k = 0;
		for (int i = 0; i < 16 && k < keys.Length; i++)
		{
			if (!LocalPlayer(out PlayerView view, out _))
			{
				yield break;
			}
			float d = FlatDistance(LocalPlayers.Position(view), from());
			if (d >= distance)
			{
				yield break;
			}
			yield return Keys(WalkHold, keys[k]);
			yield return Wait(0.2f);
			LocalPlayer(out view, out _);
			if (view == null || FlatDistance(LocalPlayers.Position(view), from()) <= d + 0.05f)
			{
				// Not getting farther (wall or towards the middle): try the next direction.
				k++;
			}
		}
	}

	/// <summary>
	/// Puts the chef back where the phase found it: leaving build mode leaves the chef where the crane
	/// was, so build mode is entered, the crane (mouse) is put over <paramref name="home"/> and build mode
	/// is left again (the later camera modes phase needs the chef where the earlier phases left it).
	/// </summary>
	private static IEnumerator ReturnHome(int id, Vector3 home)
	{
		if (!LocalPlayer(out PlayerView view, out _) || FlatDistance(LocalPlayers.Position(view), home) < 0.4f)
		{
			yield break;
		}
		PointerOptions.SetCentre(CameraMode.Build, CentreSetting.Map);
		yield return Keys(0f, Key.Tab);
		yield return WaitCrane(id, crane: true, 3f);
		for (int i = 0; i < 4; i++)
		{
			Camera main = Camera.main;
			if (main == null)
			{
				break;
			}
			Vector3 sp = main.WorldToScreenPoint(home);
			yield return MouseAt(new Vector2(Mathf.Clamp(sp.x, 2f, Screen.width - 2f), Mathf.Clamp(sp.y, 2f, Screen.height - 2f)));
			yield return Wait(0.4f);
		}
		yield return Keys(0f, Key.Tab);
		yield return WaitCrane(id, crane: false, 3f);
		yield return MouseAt(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
		yield return Wait(0.5f);
	}

	/// <summary>
	/// Walks the chef (real WASD, short steps along the larger world axis) back to <paramref name="target"/>,
	/// so the later phases find it where this phase found it (the build-mode camera checks need
	/// the chef away from the lot edge).
	/// </summary>
	private static IEnumerator WalkTo(Vector3 target)
	{
		bool preferX = true;
		for (int i = 0; i < 40; i++)
		{
			if (!LocalPlayer(out PlayerView view, out _))
			{
				yield break;
			}
			Vector3 p = LocalPlayers.Position(view);
			float dx = target.x - p.x;
			float dz = target.z - p.z;
			float d = Mathf.Sqrt(dx * dx + dz * dz);
			if (d < 0.4f || d > 4f)
			{
				yield break;
			}
			bool alongX = Mathf.Abs(dx) > 0.3f && (preferX || Mathf.Abs(dz) <= 0.3f);
			Key key = alongX ? (dx > 0f ? Key.D : Key.A) : (dz > 0f ? Key.W : Key.S);
			yield return Keys(Mathf.Clamp((alongX ? Mathf.Abs(dx) : Mathf.Abs(dz)) * 0.08f, 0.05f, 0.3f), key);
			yield return Wait(0.15f);
			LocalPlayer(out view, out _);
			if (view == null || FlatDistance(LocalPlayers.Position(view), target) > d - 0.05f)
			{
				// Blocked (wall) or overshooting on this axis: try the other one.
				preferX = !preferX;
			}
		}
	}

	/// <summary>Timed centring changes driven by the real keys (X, Tab) and the editor (F8 enter / exit).</summary>
	public static IEnumerator QuickTransitions()
	{
		SelfTest.Line("PHASE quick centring changes (~100 ms, eased, rendered camera)");
		PointerCamera cam = PointerCamera.Instance;
		if (!NetChannel.IsAuthority || CraneModeSystem.Current == null || !CraneHost.Preparation || cam == null)
		{
			SelfTest.Line("INFO quick centring phase needs the host at night; skipped (prep=" + CraneHost.Preparation + " cam=" + (cam != null) + ")");
			yield break;
		}
		List<string> pure = QuickTween.SelfCheck();
		SelfTest.Check("offline.quick-tween", pure.Count == 0 && QuickTween.Seconds <= 0.1f, string.Join(",", pure));
		QuickWatch w = Watch;
		SelfTest.Line("INFO camera brain: " + BrainInfo() + " screen=" + Screen.width + "x" + Screen.height);
		if (EditMode.IsActive)
		{
			EditMode.Exit(null);
			yield return Wait(0.5f);
		}
		bool? oldFeature = PointerOptions.TestCentred;
		PointerOptions.TestCentred = true;
		cam.SetZoomTarget(1f);
		if (!LocalPlayer(out PlayerView view, out int id))
		{
			SelfTest.Check("cam.quick.local-player", ok: false, "no local player view");
			yield break;
		}
		yield return MouseAt(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
		if (HostCrane(id) == true)
		{
			CraneHost.RequestToggle(id);
			yield return WaitCrane(id, crane: false, 3f);
		}
		LocalPlayer(out view, out id);
		Vector3 home = view != null ? LocalPlayers.Position(view) : Vector3.zero;
		PointerOptions.SetCentre(CameraMode.Normal, CentreSetting.Map);
		PointerOptions.SetCentre(CameraMode.Build, CentreSetting.Map);
		PointerOptions.SetCentre(CameraMode.Editor, CentreSetting.Player);
		yield return Wait(1f);
		yield return WalkAway(cam, 2.5f);
		yield return Wait(1f);
		LocalPlayer(out view, out id);
		float away = view != null ? FlatDistance(LocalPlayers.Position(view), cam.VanillaFocus) : 0f;
		SelfTest.Line("INFO quick: chef " + away.ToString("0.00") + " m from the map-centred focus; own camera live=" + cam.OwnCameraLive);
		// 1. X in normal play: map -> player (own camera goes live: Cinemachine must cut, not blend).
		int n = w.Records.Count;
		w.NextLabel = "x-to-player";
		w.NextTrigger = Time.unscaledTime;
		yield return Keys(0f, Key.X);
		yield return QuickExpect("cam.quick.x-map-to-player", n, wantPlayer: true);
		yield return Wait(0.3f);
		// 2. X again: player -> map (same short change; own camera hands back to the game camera).
		n = w.Records.Count;
		w.NextLabel = "x-to-map";
		w.NextTrigger = Time.unscaledTime;
		yield return Keys(0f, Key.X);
		yield return QuickExpect("cam.quick.x-player-to-map", n, wantPlayer: false);
		yield return Wait(0.5f);
		SelfTest.Check("cam.quick.map-hands-back-to-game-camera", !cam.OwnCameraLive && !BrainBlending(), "own live=" + cam.OwnCameraLive + " " + BrainInfo());
		// 2b. The own camera going live away from the rendered pose keeps the game's blend (no pop).
		yield return OffsetStart(cam);
		// 3. Zoomed in (own camera already live): X map -> player moves only the focus.
		cam.SetZoomTarget(0.7f);
		yield return Wait(1.2f);
		n = w.Records.Count;
		w.NextLabel = "x-to-player-zoomed";
		w.NextTrigger = Time.unscaledTime;
		yield return Keys(0f, Key.X);
		yield return QuickExpect("cam.quick.x-map-to-player-zoomed", n, wantPlayer: true);
		// Steady follow afterwards: the chef walks, the view keeps up smoothly (unchanged follow).
		yield return FollowSmooth(cam);
		yield return Keys(0f, Key.X);
		cam.SetZoomTarget(1f);
		yield return Wait(1.2f);
		// 4. Leaving build mode into player-centred normal play (Tab): crane view -> chef.
		yield return Keys(0f, Key.Tab);
		yield return WaitCrane(id, crane: true, 3f);
		yield return Wait(0.8f);
		PointerOptions.SetCentre(CameraMode.Normal, CentreSetting.Player);
		// Leaving build mode leaves the chef where the crane is: crane (mouse) well off the middle of the
		// view, so the way from the build-mode view to the chef is long.
		yield return Keys(0.6f, Key.D);
		yield return MouseAt(new Vector2(Screen.width * 0.25f, Screen.height * 0.5f));
		yield return Wait(0.8f);
		n = w.Records.Count;
		w.NextLabel = "build-exit-to-player";
		w.NextTrigger = Time.unscaledTime;
		yield return Keys(0f, Key.Tab);
		yield return QuickExpect("cam.quick.build-exit-to-player", n, wantPlayer: true);
		yield return WaitCrane(id, crane: false, 3f);
		yield return MouseAt(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
		yield return Wait(0.5f);
		// The editor's building-centred view frames the whole lot: X there only measures a move when the
		// chef is not standing near the lot centre (leaving build mode put it where the crane was, which
		// can be right there).
		if (BuildingInfo.Valid)
		{
			Vector3 lotCentre = BuildingInfo.LotWorldBounds.center;
			yield return WalkAway(() => lotCentre, 1.5f);
			LocalPlayer(out view, out id);
			SelfTest.Line("INFO quick: chef " + (view != null ? FlatDistance(LocalPlayers.Position(view), lotCentre).ToString("0.00") : "-") + " m from the lot centre before F8");
			yield return Wait(0.5f);
		}
		// 5. F8 with the editor on the player: top-down view over the chef.
		n = w.Records.Count;
		w.NextLabel = "editor-open-player";
		w.NextTrigger = Time.unscaledTime;
		EditMode.RequestEnter();
		yield return QuickExpect("cam.quick.editor-open-on-player", n, wantPlayer: true);
		yield return Wait(0.5f);
		// 6. X in the editor: whole lot, then back on the player.
		n = w.Records.Count;
		w.NextLabel = "editor-x-to-lot";
		w.NextTrigger = Time.unscaledTime;
		yield return Keys(0f, Key.X);
		yield return QuickExpect("cam.quick.editor-x-to-lot", n, wantPlayer: false);
		yield return Wait(0.3f);
		n = w.Records.Count;
		w.NextLabel = "editor-x-to-player";
		w.NextTrigger = Time.unscaledTime;
		yield return Keys(0f, Key.X);
		yield return QuickExpect("cam.quick.editor-x-to-player", n, wantPlayer: true);
		yield return Wait(0.3f);
		// 7. F8 closed back into player-centred normal play.
		n = w.Records.Count;
		w.NextLabel = "editor-close-to-player";
		w.NextTrigger = Time.unscaledTime;
		EditMode.Exit(null);
		yield return QuickExpect("cam.quick.editor-close-to-player", n, wantPlayer: true);
		yield return Wait(0.5f);
		yield return SelfTest.Shot("39-quick-centring-done");
		LocalPlayer(out view, out id);
		Vector3 before = view != null ? LocalPlayers.Position(view) : Vector3.zero;
		yield return ReturnHome(id, home);
		yield return WalkTo(home);
		LocalPlayer(out view, out id);
		SelfTest.Line("INFO quick: chef walked back " + (view != null ? FlatDistance(LocalPlayers.Position(view), before).ToString("0.00") : "-") + " m, " + (view != null ? FlatDistance(LocalPlayers.Position(view), home).ToString("0.00") : "-") + " m from where the phase found it, " + (view != null ? FlatDistance(LocalPlayers.Position(view), cam.VanillaFocus).ToString("0.00") : "-") + " m from the map-centred focus; " + BrainInfo());
		PointerOptions.TestCentred = oldFeature;
	}

	/// <summary>
	/// The own camera going live somewhere else than the rendered camera (the lot fit switching on, a zoom
	/// kept from before a scene change; simulated by a shown zoom of 1.6 with the target 1) must not cut
	/// (a one-frame pop of metres): the game's blend stays, the rendered camera moves only centimetres per
	/// frame, and the own camera hands back once the zoom is 1 again.
	/// </summary>
	private static IEnumerator OffsetStart(PointerCamera cam)
	{
		Camera main = Camera.main;
		if (main == null || cam.OwnCameraLive)
		{
			SelfTest.Check("cam.quick.offset-start-keeps-blend", ok: false, "precondition: main=" + (main != null) + " own live=" + cam.OwnCameraLive);
			yield break;
		}
		int kept = PointerCamera.BlendKept;
		WaitForEndOfFrame end = new WaitForEndOfFrame();
		yield return end;
		Vector3 prev = main.transform.position;
		float maxStep = 0f;
		bool live = false;
		cam.TestSetShownZoom(1.6f);
		float until = Time.realtimeSinceStartup + 1.5f;
		while (Time.realtimeSinceStartup < until)
		{
			yield return end;
			Vector3 p = main.transform.position;
			maxStep = Mathf.Max(maxStep, Vector3.Distance(p, prev));
			prev = p;
			live |= cam.OwnCameraLive;
		}
		yield return Wait(0.3f);
		bool ok = live && PointerCamera.BlendKept > kept && maxStep < 0.5f && !cam.OwnCameraLive && !BrainBlending();
		SelfTest.Check("cam.quick.offset-start-keeps-blend", ok, "own went live=" + live + " start jump=" + cam.LastStartJump + " kept blends=" + (PointerCamera.BlendKept - kept) + " largest rendered step=" + maxStep.ToString("0.000") + "m own live now=" + cam.OwnCameraLive + " " + BrainInfo());
	}

	/// <summary>Player-centred, the chef walks for a second: the centre stays close and no frame jumps.</summary>
	private static IEnumerator FollowSmooth(PointerCamera cam)
	{
		yield return Wait(0.3f);
		Camera main = Camera.main;
		if (main == null)
		{
			yield break;
		}
		List<float> steps = new List<float>();
		float worstLag = 0f;
		Vector3 prev = main.transform.position;
		Key[] keys = new Key[2] { Key.A, Key.D };
		foreach (Key key in keys)
		{
			InputSystem.QueueStateEvent(KeyboardDevice, new KeyboardState(key));
			float end = Time.realtimeSinceStartup + 0.7f;
			while (Time.realtimeSinceStartup < end)
			{
				yield return new WaitForEndOfFrame();
				Vector3 p = main.transform.position;
				if (Time.unscaledDeltaTime > 0f)
				{
					steps.Add(Vector3.Distance(p, prev) / Time.unscaledDeltaTime);
				}
				prev = p;
				worstLag = Mathf.Max(worstLag, ScreenCentreOffset(cam.CentreTarget));
			}
			InputSystem.QueueStateEvent(KeyboardDevice, new KeyboardState());
			yield return Wait(0.3f);
		}
		steps.Sort();
		float median = steps.Count > 0 ? steps[steps.Count / 2] : 0f;
		float max = steps.Count > 0 ? steps[steps.Count - 1] : 0f;
		// Speeds in m/s: a smooth follow never moves much faster than the chef walks.
		SelfTest.Check("cam.quick.follow-smooth-after", steps.Count > 10 && max < 12f && worstLag < 1.5f, "camera speed median=" + median.ToString("0.0") + " max=" + max.ToString("0.0") + " m/s worst centre lag=" + worstLag.ToString("0.00") + " m frames=" + steps.Count);
	}

	/// <summary>After the camera modes phase: the day start left build mode into player-centred normal play quickly.</summary>
	public static void QuickDayStartCheck()
	{
		QuickWatch w = QuickWatch.Instance;
		if (w == null)
		{
			SelfTest.Line("INFO quick day-start check skipped: watcher not running");
			return;
		}
		List<QuickRecord> day = w.Records.Where(r => r.DayStart).ToList();
		if (day.Count == 0)
		{
			SelfTest.Check("cam.quick.day-start-to-player", ok: false, "no centring change at the day start; records=" + string.Join(",", w.Records.Select(r => r.Label)));
			return;
		}
		QuickRecord rec = day[day.Count - 1];
		QuickResult res = Judge(rec, wantPlayer: true);
		QuickFrame end = rec.Frames[rec.Frames.Count - 1];
		for (int i = 0; i < rec.Frames.Count && i < 40; i++)
		{
			QuickFrame f = rec.Frames[i];
			SelfTest.Line("INFO day-start trace " + ((f.Time - rec.Start) * 1000f).ToString("0") + "ms camera left=" + Vector3.Distance(f.Position, end.Position).ToString("0.000") + " centre left=" + FlatDistance(f.Centre, end.Centre).ToString("0.000") + " " + f.Debug);
		}
		SelfTest.Check("cam.quick.day-start-to-player", res.Ok, res.Detail);
		foreach (QuickRecord r in w.Records)
		{
			QuickResult x = Judge(r, wantPlayer: false);
			SelfTest.Line("INFO quick change #" + r.Number + " " + x.Detail);
		}
	}
}
