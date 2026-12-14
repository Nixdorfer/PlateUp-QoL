using System;
using System.Collections.Generic;
using PlateUpQoL.Picker.Logic;
using HarmonyLib;
using Kitchen;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Picker.FreeBuy;

/// <summary>
/// Batch 3 C2 (user U6): the blueprint desk (Blueprint Desk: CApplianceDeskIterate + CGrantsExtraBlueprint) keeps its
/// vanilla day (rotating, Act locks it, locked at night); the letter it hands out at night costs half (rounded up,
/// duplicator copies too, the random prices card's price too; a free grant stays free) on nights the shop window
/// replaces the roll (free purchase, the renovation shop's night) with the host setting
/// <c>picker.nightShop.deskHalfPrice</c> on.
/// <para>Hooks: HandleNewShop.OnUpdate Prefix collects tonight's desk grants into a <see cref="DeskHalfPriceLedger" />
/// (the desks' CGrantsExtraBlueprint with an ID, × (1 + duplicators) when it can be duplicated); while that update runs,
/// a Prefix on PostHelpers.CreateBlueprintLetter(EntityManager, Vector3, int, float, int, bool) halves the price
/// multiplier of the ledger's letters. HandleNewShop runs the CGrantsExtraBlueprint loop before any shop request, so the
/// desks' letters are the first of their appliance in that update. A Finalizer clears the ledger (early return on
/// blockers, exceptions). Module off / setting off / a roll night: nothing changes (exact vanilla).</para>
/// </summary>
public static class DeskHalfPrice
{
	/// <summary>The ledger of the HandleNewShop update now running (null outside it, or when nothing is halved).</summary>
	internal static DeskHalfPriceLedger Active;

	/// <summary>Letters halved since start (self-test).</summary>
	internal static int Halved { get; private set; }

	/// <summary>Appliance and price (after halving) of each halved letter since start (self-test).</summary>
	internal static readonly List<KeyValuePair<int, int>> HalvedLetters = new List<KeyValuePair<int, int>>();

	/// <summary>Desk letters collected by the last update that had any (self-test).</summary>
	internal static int LastCollected { get; private set; }

	private static World _queryWorld;

	private static EntityQuery _desks;

	private static EntityQuery _duplicators;

	/// <summary>Host setting and tonight's rule.</summary>
	internal static bool Applies(int day)
	{
		bool setting = Core.Settings.Registry.PickerSettings.NightShopDeskHalfPrice == null || Core.Settings.Registry.PickerSettings.NightShopDeskHalfPrice.On;
		return FreeBuyRules.DeskHalfPriceApplies(setting, FreeBuyShop.Mode, day, FreeBuyShop.RenovationShop);
	}

	/// <summary>HandleNewShop.OnUpdate is about to run: the ledger of tonight's desk letters (null: none / rule off).</summary>
	internal static DeskHalfPriceLedger Collect(EntityManager em, World world)
	{
		if (_queryWorld != world || !_queryWorld.IsCreated)
		{
			_queryWorld = world;
			_desks = em.CreateEntityQuery(typeof(CApplianceDeskIterate), typeof(CGrantsExtraBlueprint));
			_duplicators = em.CreateEntityQuery(typeof(CBlueprintGrantDuplicator));
		}
		if (_desks.IsEmptyIgnoreFilter)
		{
			return null;
		}
		DeskHalfPriceLedger ledger = null;
		using (NativeArray<CGrantsExtraBlueprint> grants = _desks.ToComponentDataArray<CGrantsExtraBlueprint>(Allocator.Temp))
		{
			int duplicators = -1;
			foreach (CGrantsExtraBlueprint grant in grants)
			{
				if (grant.ID == 0)
				{
					continue;
				}
				if (ledger == null)
				{
					// Only now: a desk has a letter to hand out (the day / rule checks run once per such update).
					if (!Applies(FreeBuyShop.DayOf(em)))
					{
						return null;
					}
					ledger = new DeskHalfPriceLedger();
					duplicators = _duplicators.CalculateEntityCount();
				}
				ledger.Add(grant.ID, FreeBuyRules.DeskLetterCount(grant.CanBeDuplicated, duplicators));
			}
		}
		if (ledger != null)
		{
			LastCollected = ledger.Pending;
		}
		return ledger;
	}

	/// <summary>A letter is being created inside HandleNewShop: its multiplier, halved when it is a desk's.</summary>
	internal static float Adjust(int appliance, float multiplier, int forcePrice)
	{
		DeskHalfPriceLedger ledger = Active;
		if (ledger == null || !ledger.Take(appliance))
		{
			return multiplier;
		}
		float halved = DeskHalfPriceLedger.Halve(multiplier);
		Halved++;
		int basePrice = forcePrice;
		if (basePrice < 0 && KitchenData.GameData.Main.TryGet<KitchenData.Appliance>(appliance, out var a, warn_if_fail: false))
		{
			basePrice = a.PurchaseCost;
		}
		HalvedLetters.Add(new KeyValuePair<int, int>(appliance, Mathf.CeilToInt((float)Math.Max(0, basePrice) * halved)));
		return halved;
	}
}

/// <summary>Collects tonight's desk letters around HandleNewShop's update (see <see cref="DeskHalfPrice" />).</summary>
[HarmonyPatch(typeof(HandleNewShop), "OnUpdate")]
internal static class DeskHalfPriceShopPatch
{
	[HarmonyPrefix]
	private static void Prefix(HandleNewShop __instance)
	{
		DeskHalfPrice.Active = null;
		if (!Core.QolGate.Picker)
		{
			return;
		}
		try
		{
			DeskHalfPrice.Active = DeskHalfPrice.Collect(__instance.EntityManager, __instance.World);
		}
		catch (Exception ex)
		{
			DeskHalfPrice.Active = null;
			Debug.LogWarning("[Dory's Appliance Picker] Blueprint desk half price skipped: " + ex.Message);
		}
	}

	[HarmonyFinalizer]
	[Core.QolGateExempt("Only clears the ledger the Prefix set (null = vanilla); must also run after the module was switched off mid-update.")]
	private static Exception Finalizer(Exception __exception)
	{
		DeskHalfPrice.Active = null;
		return __exception;
	}
}

/// <summary>Halves the desk letters' price multiplier while HandleNewShop runs (see <see cref="DeskHalfPrice" />).</summary>
[HarmonyPatch(typeof(PostHelpers), nameof(PostHelpers.CreateBlueprintLetter), new Type[6] { typeof(EntityManager), typeof(Vector3), typeof(int), typeof(float), typeof(int), typeof(bool) })]
internal static class DeskHalfPriceLetterPatch
{
	[HarmonyPrefix]
	private static void Prefix(int appliance_id, ref float price_multiplier, int force_price)
	{
		// Active is only set inside HandleNewShop's update with the module on (null = vanilla).
		if (!Core.QolGate.Picker || DeskHalfPrice.Active == null)
		{
			return;
		}
		try
		{
			price_multiplier = DeskHalfPrice.Adjust(appliance_id, price_multiplier, force_price);
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[Dory's Appliance Picker] Blueprint desk half price failed: " + ex.Message);
		}
	}
}
