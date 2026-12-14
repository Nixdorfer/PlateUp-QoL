using System;
using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Settings.Registry;
using Unity.Collections;
using Unity.Entities;

namespace PlateUpQoL.Cards.Pick;

/// <summary>
/// Host (or single player) side of the paid reroll on the card choice screen. The pair on screen comes from the game's
/// <see cref="FindBonusUnlocks" />: the active unlock pack's <c>GetOptions(current cards, (day, tier), skip)</c> under the
/// same fixed-seed context. A reroll asks the same pack for the next skips until a pair with two new cards turns up
/// (one new card when the pool has nothing else), takes the cost from the restaurant's money, dismisses the popup and puts
/// the new pair up as fresh <see cref="CProgressionOption" />s, which the game's CreateUnlockChoicePopup shows as a new
/// popup on every player's screen. Only choices of the standard "new card" kind (two cards, standard reward, shown by
/// FindBonusUnlocks) can be rerolled.
/// </summary>
public class CardPickHost : RestaurantSystem, IModSystem
{
	/// <summary>FindBonusUnlocks' seed category (Seed(84902921, day), subcontext 1).</summary>
	private const int SeedCategory = 84902921;

	private EntityQuery _popups;

	private EntityQuery _unlocks;

	private EntityQuery _showing;

	private EntityQuery _layout;

	private readonly HashSet<int> _currentIds = new HashSet<int>();

	private static readonly Queue<(int a, int b)> LocalRequests = new Queue<(int, int)>();

	// Plan of the popup on screen (recomputed when the popup or its cards change).
	private Entity _planPopup;

	private int _planA;

	private int _planB;

	private int _nextA;

	private int _nextB;

	private int _nextSkip;

	private bool _planFound;

	private static int _skipDay = int.MinValue;

	private static int _lastSkip;

	/// <summary>Host status for the local UI and the shared state: null = reroll possible, otherwise a QolText reason key.</summary>
	internal static string Reason { get; private set; } = CardPickRules.ReasonNone;

	/// <summary>Cards of the popup on screen (0 when none).</summary>
	internal static int CurrentA { get; private set; }

	internal static int CurrentB { get; private set; }

	/// <summary>Rerolls done since start (self-test).</summary>
	internal static int Done { get; private set; }

	/// <summary>Last finished local request: ok, reason key, frame.</summary>
	internal static (bool ok, string reason, int frame) LastLocal { get; private set; }

	internal static int Cost => CardPickRules.NormaliseCost(CardsSettings.RerollCost?.Value ?? CardPickRules.DefaultCost);

	/// <summary>Host / single player: queue a reroll of the pair (<paramref name="a" />, <paramref name="b" />) shown on this machine.</summary>
	internal static void RequestLocal(int a, int b)
	{
		if (LocalRequests.Count < 4)
		{
			LocalRequests.Enqueue((a, b));
		}
	}

	protected override void Initialise()
	{
		base.Initialise();
		_popups = GetEntityQuery(new QueryHelper().All(typeof(CUnlockSelectPopup), typeof(CPopup), typeof(CUnlockSelectPopupOption)).None(typeof(CUnlockSelectPopupResult), typeof(CUnlockSelectAction)));
		_unlocks = GetEntityQuery(typeof(CProgressionUnlock));
		_showing = GetEntityQuery(typeof(FindBonusUnlocks.SIsShowing), typeof(CAddUnlockPack));
		_layout = GetEntityQuery(typeof(SLayout));
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Cards)
		{
			Reason = CardPickRules.ReasonOff;
			CurrentA = CurrentB = 0;
			LocalRequests.Clear();
			return;
		}
		Reason = Evaluate(out _, out _);
		while (LocalRequests.Count > 0)
		{
			(int a, int b) = LocalRequests.Dequeue();
			string error = Execute(a, b);
			LastLocal = (error == null, error, UnityEngine.Time.frameCount);
			Reason = Evaluate(out _, out _);
		}
	}

	/// <summary>Runs a reroll of the pair (<paramref name="a" />, <paramref name="b" />). Returns null on success, else the reason key.</summary>
	internal string Execute(int a, int b)
	{
		if (!QolGate.Cards)
		{
			return CardPickRules.ReasonOff;
		}
		string reason = Evaluate(out Entity popup, out int cost);
		if (reason != null)
		{
			return reason;
		}
		if (!CardPickRules.SamePair(a, b, _planA, _planB))
		{
			return CardPickRules.ReasonStale;
		}
		DynamicBuffer<CUnlockSelectPopupOption> buffer = EntityManager.GetBuffer<CUnlockSelectPopupOption>(popup);
		List<Entity> old = new List<Entity>();
		foreach (CUnlockSelectPopupOption option in buffer)
		{
			if (option.Entity != default(Entity))
			{
				old.Add(option.Entity);
			}
		}
		int money = GetOrDefault<SMoney>().Amount;
		Set(new SMoney
		{
			Amount = money - cost
		});
		CPopup info = EntityManager.GetComponentData<CPopup>(popup);
		info.Dismiss = true;
		EntityManager.SetComponentData(popup, info);
		foreach (Entity e in old)
		{
			if (EntityManager.Exists(e))
			{
				EntityManager.DestroyEntity(e);
			}
		}
		AddOption(_nextA);
		AddOption(_nextB);
		_lastSkip = _nextSkip;
		Done++;
		CardsModule.LogInfo("Card choice rerolled for " + cost + " coins: " + Name(_planA) + " / " + Name(_planB) + " -> " + Name(_nextA) + " / " + Name(_nextB) + " (skip " + _nextSkip + ")");
		_planPopup = default(Entity);
		return null;
	}

	private static string Name(int id)
	{
		return (GameData.Main != null && GameData.Main.TryGet<Unlock>(id, out Unlock u, warn_if_fail: false)) ? u.name : id.ToString();
	}

	private void AddOption(int id)
	{
		// What FindBonusUnlocks.AddOption creates; CreateUnlockChoicePopup turns it into a new popup.
		Entity entity = EntityManager.CreateEntity(typeof(CProgressionOption));
		EntityManager.SetComponentData(entity, new CProgressionOption
		{
			ID = id
		});
		EntityManager.AddComponentData(entity, new CUnlockSelectPopupType
		{
			RewardType = UnlockRewardType.Standard
		});
	}

	/// <summary>Finds the popup on screen and whether it can be rerolled now (null) or why not.</summary>
	private string Evaluate(out Entity popup, out int cost)
	{
		popup = default(Entity);
		cost = Cost;
		int count = 0;
		bool standard = false;
		using (NativeArray<Entity> popups = _popups.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in popups)
			{
				if (EntityManager.GetComponentData<CPopup>(e).Dismiss)
				{
					continue;
				}
				popup = e;
				break;
			}
		}
		if (popup == default(Entity))
		{
			CurrentA = CurrentB = 0;
			return CardPickRules.Reason(true, false, 0, false, false, false, 0, cost);
		}
		DynamicBuffer<CUnlockSelectPopupOption> options = EntityManager.GetBuffer<CUnlockSelectPopupOption>(popup);
		count = options.Length;
		int a = count > 0 ? options[0].ID : 0;
		int b = count > 1 ? options[1].ID : 0;
		CurrentA = a;
		CurrentB = b;
		standard = !EntityManager.HasComponent<CUnlockSelectPopupType>(popup) || EntityManager.GetComponentData<CUnlockSelectPopupType>(popup).RewardType == UnlockRewardType.Standard;
		bool packKnown = TryGetPack(out UnlockPack pack);
		if (count == 2 && standard && packKnown && (popup != _planPopup || a != _planA || b != _planB))
		{
			Plan(popup, a, b, pack);
		}
		return CardPickRules.Reason(true, true, count, standard, packKnown, _planFound && popup == _planPopup, GetOrDefault<SMoney>().Amount, cost);
	}

	private bool TryGetPack(out UnlockPack pack)
	{
		pack = null;
		if (_showing.IsEmpty)
		{
			return false;
		}
		using NativeArray<CAddUnlockPack> packs = _showing.ToComponentDataArray<CAddUnlockPack>(Allocator.Temp);
		return packs.Length > 0 && packs[0].PackID != 0 && GameData.Main.TryGet<UnlockPack>(packs[0].PackID, out pack, warn_if_fail: false) && pack != null;
	}

	/// <summary>Asks the pack for the pairs after the last skip used today, like a vanilla reroll does.</summary>
	private void Plan(Entity popup, int a, int b, UnlockPack pack)
	{
		_planPopup = popup;
		_planA = a;
		_planB = b;
		_planFound = false;
		int day = GetOrDefault<SDay>().Day;
		if (day != _skipDay)
		{
			_skipDay = day;
			_lastSkip = 0;
		}
		int tier = 0;
		if (!_layout.IsEmpty)
		{
			Entity layout = _layout.GetSingletonEntity();
			if (EntityManager.HasComponent<CFranchiseTier>(layout))
			{
				tier = EntityManager.GetComponentData<CFranchiseTier>(layout).Tier;
			}
		}
		_currentIds.Clear();
		using (NativeArray<CProgressionUnlock> unlocks = _unlocks.ToComponentDataArray<CProgressionUnlock>(Allocator.Temp))
		{
			foreach (CProgressionUnlock u in unlocks)
			{
				_currentIds.Add(u.ID);
			}
		}
		// The vanilla Reroll button asks for skip RerollIndex + 1 (FindBonusUnlocks; RerollIndex counts the run's used
		// vanilla rerolls, QoL rerolls are not among them). Same seed, same skip = same pair: QoL never uses that skip
		// nor offers that pair, so a vanilla reroll after a QoL one still changes the cards.
		int vanillaNext = GetOrDefault<SCardActionDetails>().RerollIndex + 1;
		(int, int) vanillaPair = (0, 0);
		try
		{
			using FixedSeedContext seed = Seed(SeedCategory, day);
			using (seed.UseSubcontext(1))
			{
				UnlockOptions v = pack.GetOptions(_currentIds, new UnlockRequest(day, tier), vanillaNext);
				vanillaPair = (v.Unlock1?.ID ?? 0, v.Unlock2?.ID ?? 0);
			}
		}
		catch (Exception)
		{
		}
		int start = Math.Max(_lastSkip, vanillaNext);
		List<(int, int)> pairs = new List<(int, int)>();
		List<int> skips = new List<int>();
		for (int i = 1; i <= CardPickRules.MaxTries; i++)
		{
			int skip = start + i;
			UnlockOptions options;
			try
			{
				using FixedSeedContext seed = Seed(SeedCategory, day);
				using (seed.UseSubcontext(1))
				{
					options = pack.GetOptions(_currentIds, new UnlockRequest(day, tier), skip);
				}
			}
			catch (Exception ex)
			{
				CardsModule.LogWarning("Card reroll: the unlock pack failed: " + ex.Message);
				break;
			}
			(int, int) pair = (options.Unlock1?.ID ?? 0, options.Unlock2?.ID ?? 0);
			if (vanillaPair.Item1 != 0 && CardPickRules.Compare(vanillaPair.Item1, vanillaPair.Item2, pair.Item1, pair.Item2) == PairDiff.Same)
			{
				continue;
			}
			pairs.Add(pair);
			skips.Add(skip);
			if (CardPickRules.Compare(a, b, pairs[pairs.Count - 1].Item1, pairs[pairs.Count - 1].Item2) == PairDiff.Disjoint)
			{
				break;
			}
		}
		int index = CardPickRules.Choose(pairs, a, b);
		if (index >= 0)
		{
			_planFound = true;
			_nextA = pairs[index].Item1;
			_nextB = pairs[index].Item2;
			_nextSkip = skips[index];
		}
	}
}
