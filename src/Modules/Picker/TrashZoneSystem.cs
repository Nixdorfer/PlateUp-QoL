using Kitchen;
using KitchenData;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker;

public class TrashZoneSystem : GenericSystemBase, IModSystem
{
	private EntityQuery _appliances;

	private EntityQuery _money;

	protected override void Initialise()
	{
		base.Initialise();
		_appliances = GetEntityQuery(new QueryHelper().All(typeof(CAppliance), typeof(CPosition)));
		_money = GetEntityQuery(typeof(SMoney));
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Picker) return;
		if (!TrashZone.DeleteRequested)
		{
			return;
		}
		TrashZone.DeleteRequested = false;
		if (!TrashZone.IsSet)
		{
			return;
		}
		DeleteInZone(base.EntityManager, _appliances, _money, TrashZone.Corner, TrashZone.Size, NativeMenu.IsRefundEnabled, out var _);
	}

	/// <summary>
	/// Removes every sellable appliance whose position lies in the square zone, optionally refunding its purchase cost.
	/// Used for the local player and, on the host, for trash requests from other players. Returns the number removed.
	/// </summary>
	public static int DeleteInZone(EntityManager em, EntityQuery appliances, EntityQuery money, Vector3 corner, float size, bool refund, out int refundAmount)
	{
		refundAmount = 0;
		if (!ApplianceRegistry.IsReady)
		{
			ApplianceRegistry.Build();
		}
		int removed = 0;
		using (NativeArray<Entity> entities = appliances.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity entity in entities)
			{
				Vector3 position = em.GetComponentData<CPosition>(entity).Position;
				if (!TrashZone.Contains(corner, size, position))
				{
					continue;
				}
				Appliance appliance = ApplianceRegistry.GetAnyByID(em.GetComponentData<CAppliance>(entity).ID);
				if (!(appliance == null) && !appliance.PreventSale && !appliance.IsNonInteractive)
				{
					if (refund)
					{
						refundAmount += appliance.PurchaseCost;
					}
					em.DestroyEntity(entity);
					removed++;
				}
			}
		}
		if (refundAmount > 0 && money.CalculateEntityCount() == 1)
		{
			SMoney singleton = money.GetSingleton<SMoney>();
			singleton.Amount += refundAmount;
			money.SetSingleton(singleton);
		}
		return removed;
	}
}
