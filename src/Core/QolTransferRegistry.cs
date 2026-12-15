using System;
using System.Collections;
using System.Reflection;
using Kitchen;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Core;

/// <summary>
/// Vanilla <see cref="ResolveTransfers"/> collects its accept / send resolvers once, in PostInitialisation, from the world's systems
/// at that moment. Mod systems are created later, so an acceptance made by a mod <c>TransferAcceptSystem</c> is never resolved
/// ("Failed to find both resolvers for ... (=> TakeFromProvider)/... (=> )" every frame; batch test b4r2: no buffet plate trip
/// ever completed). <see cref="Ensure"/> adds the system to the resolver's table when it is missing (also after a re-initialisation
/// cleared it). Called by the system itself before it makes acceptances.
/// </summary>
internal static class QolTransferRegistry
{
	private static FieldInfo _accept;

	private static bool _failed;

	/// <summary>True when <paramref name="system"/> is (now) a registered accept resolver of its world's ResolveTransfers.</summary>
	public static bool Ensure(ComponentSystemBase system)
	{
		if (_failed || system == null || !(system is IAcceptTransfers acceptor))
		{
			return false;
		}
		try
		{
			ResolveTransfers resolver = system.World?.GetExistingSystem<ResolveTransfers>();
			if (resolver == null)
			{
				return false;
			}
			_accept ??= typeof(ResolveTransfers).GetField("AcceptTransfers", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
			if (_accept == null || !(_accept.GetValue(resolver) is IDictionary table))
			{
				_failed = true;
				Debug.LogWarning("[QoL] ResolveTransfers.AcceptTransfers not found: mod transfer acceptances cannot resolve");
				return false;
			}
			SystemReference key = system;
			if (!table.Contains(key))
			{
				table[key] = acceptor;
				Debug.Log("[QoL] registered transfer acceptor " + system.GetType().Name + " with ResolveTransfers");
			}
			return true;
		}
		catch (Exception ex)
		{
			_failed = true;
			Debug.LogWarning("[QoL] registering a transfer acceptor failed: " + ex.Message);
			return false;
		}
	}
}
