using System;
using Controllers;
using HarmonyLib;
using Kitchen;
using UnityEngine;

namespace PlateUpQoL.Builder.Pointer;

/// <summary>
/// Facing pointer: for the local keyboard + mouse chef, rotation follows the mouse pointer and
/// WASD moves in the input direction regardless of facing (strafing / walking backwards).
/// Vanilla only moves along the chef's forward and only when facing within 60 degrees of the
/// input, so the whole movement step is replaced for that player. Gamepad players, other players'
/// views, captured input (e.g. using an appliance) and an open menu keep vanilla behaviour.
/// Position and rotation are client-authoritative in PlateUp (PlayerView.ResponseData), so this
/// local change is what the host sees too.
/// </summary>
public static class FacingPatch
{
	/// <summary>Accessors in their own class: a renamed field only disables this feature (caught in Prefix).</summary>
	private static class Refs
	{
		public static readonly AccessTools.FieldRef<PlayerMovementComponent, Transform> RootRef = AccessTools.FieldRefAccess<PlayerMovementComponent, Transform>("RootTransform");

		public static readonly AccessTools.FieldRef<PlayerWalkingComponent, Rigidbody> BodyRef = AccessTools.FieldRefAccess<PlayerWalkingComponent, Rigidbody>("Rigidbody");

		public static readonly AccessTools.FieldRef<PlayerWalkingComponent, Animator> AnimatorRef = AccessTools.FieldRefAccess<PlayerWalkingComponent, Animator>("Animator");

		public static readonly AccessTools.FieldRef<PlayerWalkingComponent, float> RotationSpeedRef = AccessTools.FieldRefAccess<PlayerWalkingComponent, float>("RotationSpeed");

		public static readonly AccessTools.FieldRef<PlayerWalkingComponent, float> DeadzoneRef = AccessTools.FieldRefAccess<PlayerWalkingComponent, float>("MovementDeadzone");
	}

	private static readonly int AnimHashMovementSpeed = Animator.StringToHash("MovementSpeed");

	private static bool Broken;

	public static Rigidbody Body(PlayerMovementComponent movement)
	{
		if (movement is PlayerWalkingComponent walking)
		{
			try
			{
				return Refs.BodyRef(walking);
			}
			catch
			{
				return null;
			}
		}
		return null;
	}

	public static Transform Root(PlayerMovementComponent movement)
	{
		try
		{
			return movement != null ? Refs.RootRef(movement) : null;
		}
		catch
		{
			return null;
		}
	}

	public static bool Prefix(PlayerWalkingComponent __instance, bool __0, int __1, CInputData __2, float __3, float __4)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return true;
		bool isMyPlayer = __0;
		int playerId = __1;
		if (Broken || !isMyPlayer || __2.IsCaptured || !LocalPointer.TryGetFacingTarget(playerId, out var target))
		{
			return true;
		}
		try
		{
			Step(__instance, playerId, target, __3, __4);
			return false;
		}
		catch (Exception ex)
		{
			Broken = true;
			Debug.LogError("[FreeBuild] Facing pointer disabled after an error: " + ex);
			return true;
		}
	}

	private static void Step(PlayerWalkingComponent walking, int playerId, Vector3 target, float speedFactor, float baseSpeed)
	{
		Transform root = Refs.RootRef(walking);
		Rigidbody body = Refs.BodyRef(walking);
		Animator animator = Refs.AnimatorRef(walking);
		if (Mathf.Abs(root.position.y) > 0.001f)
		{
			Vector3 p = root.position;
			p.y = 0f;
			root.position = p;
		}
		UnityEngine.Camera main = UnityEngine.Camera.main;
		Vector3 up = Vector3.ProjectOnPlane(main != null ? main.transform.forward : Vector3.forward, Vector3.up).normalized;
		Vector3 right = Vector3.ProjectOnPlane(main != null ? main.transform.right : Vector3.right, Vector3.up).normalized;
		Vector3 move = Vector3.zero;
		bool stop = false;
		BaseInputSource source = InputSourceIdentifier.DefaultInputSource;
		if (source != null && source.GetCurrentInputData(playerId, out var input))
		{
			move = up * input.Movement.y + right * input.Movement.x;
			stop = input.StopMoving == ButtonState.Held || input.StopMoving == ButtonState.Pressed;
		}
		Vector3 look = target - root.position;
		look.y = 0f;
		if (look.sqrMagnitude > 0.0025f)
		{
			Quaternion to = Quaternion.LookRotation(look, Vector3.up);
			root.rotation = Quaternion.RotateTowards(root.rotation, to, Refs.RotationSpeedRef(walking) * speedFactor * Time.deltaTime);
		}
		bool moving = false;
		if (move.magnitude > Refs.DeadzoneRef(walking) && !stop)
		{
			moving = true;
			Vector3 force = move.normalized * (baseSpeed * speedFactor * Time.deltaTime);
			force.y = 0f;
			body.AddForce(force);
		}
		walking.IsMoving = moving;
		if (animator != null)
		{
			animator.SetFloat(AnimHashMovementSpeed, moving ? 1 : 0);
		}
	}
}
