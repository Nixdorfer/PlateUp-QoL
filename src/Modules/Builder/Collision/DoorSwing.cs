using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using UnityEngine;

namespace PlateUpQoL.Builder.Collision;

/// <summary>
/// "Doors get out of the way" while door collision is off (behaviour of Doors Get Out Of My Way,
/// Workshop 3818556776, reimplemented): the chefs no longer touch door panels
/// (<see cref="CollisionRules"/>), and a door swings open, away from the chef, as soon as a chef comes
/// close, using the door's own hinge spring like vanilla's "open" state. While open (and briefly
/// after) the panel uses the game's see-through phase material. When the chef has left, the
/// hinge spring vanilla had set is put back. Switching door collision on releases every door.
/// Runs on every machine for every chef (local and remote), so all players see the same.
/// </summary>
public sealed class DoorSwing
{
	public const float RescanInterval = 1f;

	private const float OpenSpring = 10f;

	private const float OpenDamper = 3f;

	private const float ClosedHingeAngle = 8f;

	public sealed class Entry
	{
		public DoorController Door;

		public HingeJoint Hinge;

		public Rigidbody Body;

		public Transform Root;

		public Renderer[] Renderers;

		public Material Ghost;

		public Material[] Originals;

		public bool Ghosted;

		public DoorLatch Latch;

		/// <summary>Our open spring is written to the hinge.</summary>
		public bool Driving;

		public JointSpring Rest;

		public bool RestUse;

		public float Written;

		public bool HasPose;

		public Vector3 Centre;

		public Vector3 Normal;

		public Vector3 Arm;

		public bool AxisUp = true;

		public float OpenAngle = CollisionMath.DefaultOpenAngle;

		public float WakeUntil;

		public readonly List<Collider> Colliders = new List<Collider>();

		public bool CanSwing => Hinge != null && Body != null && !Body.isKinematic;
	}

	private static readonly Dictionary<DoorController, Entry> ByDoor = new Dictionary<DoorController, Entry>();

	public readonly List<Entry> Entries = new List<Entry>();

	private readonly List<PlayerView> Players = new List<PlayerView>();

	private float NextRescan;

	private bool Enabled;

	private Material SharedGhost;

	/// <summary>Self-test: extra pusher position (e.g. a fake chef), null = none.</summary>
	public static Vector3? TestPusher;

	public int OpenCount
	{
		get
		{
			int n = 0;
			foreach (Entry e in Entries)
			{
				n += e.Latch.Open ? 1 : 0;
			}
			return n;
		}
	}

	public int GhostCount
	{
		get
		{
			int n = 0;
			foreach (Entry e in Entries)
			{
				n += e.Ghosted ? 1 : 0;
			}
			return n;
		}
	}

	public void Update(bool enabled, float now)
	{
		if (!enabled)
		{
			if (Enabled || Entries.Count > 0)
			{
				ReleaseAll();
			}
			Enabled = false;
			return;
		}
		Enabled = true;
		if (now >= NextRescan)
		{
			Rescan(now);
		}
		foreach (Entry e in Entries)
		{
			if (e.Door == null || e.Root == null)
			{
				continue;
			}
			if (!e.HasPose)
			{
				TryCapturePose(e);
			}
			Vector3 centre = e.HasPose ? e.Centre : e.Root.position;
			float distance = NearestPlayer(centre, out Vector3 pusher);
			Entry entry = e;
			e.Latch.Update(distance, now, () => CollisionMath.SwingSign(pusher.x, pusher.z, entry.Centre.x, entry.Centre.z, entry.Normal.x, entry.Normal.z, entry.Arm.x, entry.Arm.z, entry.OpenAngle, entry.AxisUp));
			Drive(e, now);
			SetGhost(e, e.Latch.Ghost(now));
		}
	}

	/// <summary>Door colliders the chefs must not touch (panel, blocker, phaser).</summary>
	public void CollectColliders(List<Collider> list, float now)
	{
		// No doors in the scene must not mean three scene searches every 0.25 s.
		if (now >= NextRescan)
		{
			Rescan(now);
		}
		foreach (Entry e in Entries)
		{
			foreach (Collider c in e.Colliders)
			{
				if (c != null)
				{
					list.Add(c);
				}
			}
		}
	}

	private void Rescan(float now)
	{
		NextRescan = now + RescanInterval;
		Players.Clear();
		foreach (PlayerView p in Object.FindObjectsOfType<PlayerView>())
		{
			if (p != null && p.isActiveAndEnabled)
			{
				Players.Add(p);
			}
		}
		HashSet<DoorController> live = new HashSet<DoorController>();
		foreach (DoorController door in Object.FindObjectsOfType<DoorController>())
		{
			if (door == null || door.Door == null || !door.Door.activeInHierarchy)
			{
				continue;
			}
			live.Add(door);
			if (!ByDoor.ContainsKey(door))
			{
				Entry e = Create(door);
				ByDoor[door] = e;
				Entries.Add(e);
			}
		}
		for (int i = Entries.Count - 1; i >= 0; i--)
		{
			Entry e = Entries[i];
			if (e.Door == null || !live.Contains(e.Door))
			{
				Release(e);
				Entries.RemoveAt(i);
				if (e.Door != null)
				{
					ByDoor.Remove(e.Door);
				}
			}
		}
		List<DoorController> dead = new List<DoorController>();
		foreach (DoorController d in ByDoor.Keys)
		{
			if (d == null)
			{
				dead.Add(d);
			}
		}
		foreach (DoorController d in dead)
		{
			ByDoor.Remove(d);
		}
		if (SharedGhost == null)
		{
			foreach (PhaseWhenStuck p in Object.FindObjectsOfType<PhaseWhenStuck>())
			{
				if (p != null && p.PhaseMaterial != null)
				{
					SharedGhost = p.PhaseMaterial;
					break;
				}
			}
		}
	}

	private static Entry Create(DoorController door)
	{
		Entry e = new Entry
		{
			Door = door,
			Root = door.transform,
			Hinge = door.Hinge,
			OpenAngle = CollisionMath.OpenAngle(door.TargetPosition)
		};
		if (e.Hinge != null)
		{
			e.Body = e.Hinge.GetComponentInParent<Rigidbody>();
		}
		if (e.Body == null)
		{
			e.Body = door.Door.GetComponentInParent<Rigidbody>();
		}
		PhaseWhenStuck phaser = door.GetComponentInChildren<PhaseWhenStuck>(includeInactive: true);
		e.Ghost = phaser != null ? phaser.PhaseMaterial : null;
		if (door.ReplaceRenderersDuringPhasing != null && door.ReplaceRenderersDuringPhasing.Count > 0)
		{
			e.Renderers = door.ReplaceRenderersDuringPhasing.ToArray();
		}
		else if (phaser != null && phaser.ReplaceRenderersDuringPhasing != null && phaser.ReplaceRenderersDuringPhasing.Count > 0)
		{
			e.Renderers = phaser.ReplaceRenderersDuringPhasing.ToArray();
		}
		else
		{
			e.Renderers = door.Door.GetComponentsInChildren<Renderer>(includeInactive: true);
		}
		e.Originals = new Material[e.Renderers.Length];
		HashSet<Collider> seen = new HashSet<Collider>();
		void Add(Collider c)
		{
			if (c != null && !c.isTrigger && seen.Add(c))
			{
				e.Colliders.Add(c);
			}
		}
		Add(door.Collider);
		if (phaser != null)
		{
			Add(phaser.Collider);
		}
		foreach (Collider c in door.Door.GetComponentsInChildren<Collider>(includeInactive: true))
		{
			Add(c);
		}
		return e;
	}

	private static void TryCapturePose(Entry e)
	{
		Vector3 axis = e.Hinge != null ? e.Hinge.transform.TransformDirection(e.Hinge.axis) : e.Root.up;
		if (axis.sqrMagnitude < 1e-4f)
		{
			axis = Vector3.up;
		}
		Vector3 normal = e.Root.forward;
		normal.y = 0f;
		if (normal.sqrMagnitude < 1e-4f)
		{
			normal = e.Root.right;
			normal.y = 0f;
		}
		if (normal.sqrMagnitude < 1e-4f)
		{
			return;
		}
		Vector3 pivot = e.Hinge != null ? e.Hinge.transform.TransformPoint(e.Hinge.anchor) : e.Root.position;
		Vector3 centre = e.Door.Door.transform.position;
		bool first = true;
		Bounds bounds = default(Bounds);
		foreach (Renderer r in e.Renderers)
		{
			if (r == null)
			{
				continue;
			}
			if (first)
			{
				bounds = r.bounds;
				first = false;
			}
			else
			{
				bounds.Encapsulate(r.bounds);
			}
		}
		if (!first)
		{
			centre = bounds.center;
		}
		if (e.Hinge != null && Mathf.Abs(e.Hinge.angle) > ClosedHingeAngle)
		{
			// The door is open right now: turn the panel centre back to where the closed door has it.
			centre = pivot + Quaternion.AngleAxis(0f - e.Hinge.angle, axis.normalized) * (centre - pivot);
		}
		centre.y = 0f;
		Vector3 arm = centre - pivot;
		arm.y = 0f;
		e.Centre = centre;
		e.Normal = normal.normalized;
		e.Arm = arm;
		e.AxisUp = axis.y >= 0f;
		e.HasPose = true;
	}

	private float NearestPlayer(Vector3 centre, out Vector3 pusher)
	{
		float best = -1f;
		pusher = centre;
		foreach (PlayerView p in Players)
		{
			if (p == null || !p.isActiveAndEnabled)
			{
				continue;
			}
			Consider(p.transform.position, centre, ref best, ref pusher);
		}
		if (TestPusher.HasValue)
		{
			Consider(TestPusher.Value, centre, ref best, ref pusher);
		}
		return best;
	}

	private static void Consider(Vector3 pos, Vector3 centre, ref float best, ref Vector3 pusher)
	{
		float dx = pos.x - centre.x;
		float dz = pos.z - centre.z;
		float d = Mathf.Sqrt(dx * dx + dz * dz);
		if (best < 0f || d < best)
		{
			best = d;
			pusher = pos;
		}
	}

	private static void Drive(Entry e, float now)
	{
		if (!e.CanSwing)
		{
			return;
		}
		if (e.Latch.Open)
		{
			float target = e.Latch.Sign * e.OpenAngle;
			if (!e.Driving)
			{
				e.Rest = e.Hinge.spring;
				e.RestUse = e.Hinge.useSpring;
				e.Driving = true;
				Write(e, target);
			}
			else if (Mathf.Abs(e.Hinge.spring.targetPosition - e.Written) > 0.5f || !e.Hinge.useSpring || Mathf.Abs(e.Written - target) > 0.5f)
			{
				Write(e, target);
			}
		}
		else if (e.Driving)
		{
			RestoreSpring(e);
			e.WakeUntil = now + 3f;
		}
		if (e.Driving || now < e.WakeUntil)
		{
			e.Body.WakeUp();
		}
	}

	private static void Write(Entry e, float target)
	{
		JointSpring s = e.Hinge.spring;
		s.spring = OpenSpring;
		s.damper = OpenDamper;
		s.targetPosition = target;
		e.Hinge.spring = s;
		e.Hinge.useSpring = true;
		e.Written = target;
		e.Body.WakeUp();
	}

	private static void RestoreSpring(Entry e)
	{
		e.Driving = false;
		if (e.Hinge != null)
		{
			e.Hinge.spring = e.Rest;
			e.Hinge.useSpring = e.RestUse;
		}
		if (e.Body != null)
		{
			e.Body.WakeUp();
		}
	}

	/// <summary>Vanilla changed the hinge spring (open / close for the day): remember it as the rest state and keep the door open.</summary>
	internal static void OnVanillaSpring(DoorController door)
	{
		if (door == null || !ByDoor.TryGetValue(door, out Entry e) || !e.Driving || e.Hinge == null)
		{
			return;
		}
		e.Rest = e.Hinge.spring;
		e.RestUse = e.Hinge.useSpring;
		Write(e, e.Latch.Sign * e.OpenAngle);
	}

	private void SetGhost(Entry e, bool on)
	{
		Material ghost = e.Ghost != null ? e.Ghost : SharedGhost;
		if (on && ghost != null)
		{
			for (int i = 0; i < e.Renderers.Length; i++)
			{
				Renderer r = e.Renderers[i];
				if (r == null || r.sharedMaterial == ghost)
				{
					continue;
				}
				// Also re-applies after vanilla's own phasing restored the material meanwhile.
				e.Originals[i] = r.sharedMaterial;
				r.sharedMaterial = ghost;
			}
			e.Ghosted = true;
		}
		else if (!on && e.Ghosted)
		{
			Unghost(e);
		}
	}

	private static void Unghost(Entry e)
	{
		for (int i = 0; i < e.Renderers.Length; i++)
		{
			Renderer r = e.Renderers[i];
			if (r != null && e.Originals[i] != null)
			{
				r.sharedMaterial = e.Originals[i];
			}
			e.Originals[i] = null;
		}
		e.Ghosted = false;
	}

	private static void Release(Entry e)
	{
		if (e.Driving)
		{
			RestoreSpring(e);
		}
		if (e.Ghosted)
		{
			Unghost(e);
		}
		e.Latch = default(DoorLatch);
	}

	/// <summary>Door collision back on (or shutting down): every door gets vanilla's spring and material back.</summary>
	public void ReleaseAll()
	{
		foreach (Entry e in Entries)
		{
			Release(e);
			if (e.Door != null)
			{
				ByDoor.Remove(e.Door);
			}
		}
		Entries.Clear();
		NextRescan = 0f;
	}
}

/// <summary>Keeps <see cref="DoorSwing"/> in step when vanilla switches a door's hinge spring.</summary>
[HarmonyPatch(typeof(DoorController), nameof(DoorController.SetSpring))]
public static class DoorSpringPatch
{
	public static void Postfix(DoorController __instance)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		DoorSwing.OnVanillaSpring(__instance);
	}
}
