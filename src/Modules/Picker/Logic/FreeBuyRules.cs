using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Picker.Logic;

/// <summary>Where the night's blueprints come from (pause menu option, the host's setting counts).</summary>
public enum NightShopMode
{
	/// <summary>Vanilla: the game rolls the night's blueprint letters at the door.</summary>
	Random = 0,
	/// <summary>No rolled letters; the host picks blueprints in the night shop window and pays for them as usual.</summary>
	FreePurchase = 1
}

/// <summary>
/// One live shop option (Kitchen.ShopBuilder.CShopBuilderOption) as plain values, after the game's shop filters ran
/// this frame (IsRemoved, Staple). <see cref="Tags" /> is the ShoppingTags bit mask.
/// </summary>
public struct ShopOptionFacts
{
	public int Appliance;

	public int Tags;

	public bool IsRemoved;

	/// <summary>Appliance.IsPurchasableAsUpgrade: an upgraded item the shop only offers with the "upgraded shop" chance.</summary>
	public bool SellAsUpgrade;

	/// <summary>ShopStapleType as int: 0 = NonStaple, anything else is a staple this night.</summary>
	public int Staple;
}

/// <summary>
/// Pure rules of the free-purchase night shop (verified offline, see tests/OfflineTests/FreeBuyTests.cs).
/// The vanilla night roll (Kitchen.CreateShopRequests, decompiled 2026-12-14) asks HandleNewShop for
/// <list type="bullet">
/// <item>staples: CNewShop{Tags = Basic} -> any option with Staple != NonStaple,</item>
/// <item>normal blueprints: CNewShop{Tags = DefaultShoppingTag} -> non-staple options sharing a tag,</item>
/// <item>every 5th night: Decoration and SpecialEvent -> non-staple options with those tags.</item>
/// </list>
/// HandleNewShop skips options with IsRemoved (the shop filters: dish requirements, blocked / unique items, theme, ...)
/// and only offers IsPurchasableAsUpgrade options with the "upgraded shop" chance. The catalog is the options any of
/// these requests could produce, without the upgraded ones.
/// </summary>
public static class FreeBuyRules
{
	public const int TagBasic = 1;

	public const int TagDecoration = 2;

	/// <summary>ShoppingTagsExtensions.DefaultShoppingTag: Technology | FrontOfHouse | Plumbing | Cooking | Automation | Misc | Office.</summary>
	public const int TagDefault = 4 | 8 | 0x10 | 0x20 | 0x40 | 0x100 | 0x200;

	public const int TagSpecialEvent = 0x2000;

	/// <summary>Every tag the night roll asks for (besides staples).</summary>
	public const int NightRollTags = TagDefault | TagDecoration | TagSpecialEvent;

	public const string ModeRandom = "Random";

	public const string ModeFreePurchase = "FreePurchase";

	public static NightShopMode ParseMode(string value)
	{
		return value == ModeFreePurchase ? NightShopMode.FreePurchase : NightShopMode.Random;
	}

	/// <summary>Same test as CShopBuilderOption.MatchesRequestTags for one of the night roll's requests.</summary>
	public static bool MatchesRequest(ShopOptionFacts option, int requestTags)
	{
		if ((requestTags & TagBasic) != 0)
		{
			return option.Staple != 0;
		}
		if ((requestTags & option.Tags) != 0)
		{
			return option.Staple == 0;
		}
		return false;
	}

	/// <summary>True when the vanilla night roll could hand out this option as a plain (not upgraded) blueprint.</summary>
	public static bool NightRollCanOffer(ShopOptionFacts option)
	{
		if (option.IsRemoved || option.SellAsUpgrade || option.Appliance == 0)
		{
			return false;
		}
		return MatchesRequest(option, TagBasic) || MatchesRequest(option, TagDefault) || MatchesRequest(option, TagDecoration) || MatchesRequest(option, TagSpecialEvent);
	}

	/// <summary>
	/// The night shop's catalog: appliances of the live options the night roll could offer, that are also in the
	/// mod's blueprint pool (<paramref name="inPool" />) and not hidden for another reason (<paramref name="allowed" />,
	/// optional). Each appliance once, in the options' order.
	/// </summary>
	public static List<int> Catalog(IEnumerable<ShopOptionFacts> options, Func<int, bool> inPool, Func<int, bool> allowed = null)
	{
		List<int> result = new List<int>();
		HashSet<int> seen = new HashSet<int>();
		foreach (ShopOptionFacts option in options ?? Enumerable.Empty<ShopOptionFacts>())
		{
			if (NightRollCanOffer(option) && (inPool == null || inPool(option.Appliance)) && (allowed == null || allowed(option.Appliance)) && seen.Add(option.Appliance))
			{
				result.Add(option.Appliance);
			}
		}
		return result;
	}

	/// <summary>
	/// A base blueprint of the shop: in the mod's blueprint pool because the shop sells it ("shop"), not only as an
	/// upgrade / enchantment result or a card's granted blueprint.
	/// </summary>
	public static bool IsShopPoolEntry(IDictionary<int, string> pool, int id)
	{
		return pool != null && pool.TryGetValue(id, out var how) && how == "shop";
	}

	/// <summary>HandleNewShop's discount: the product of (1 - CGrantsShopDiscount.Amount), × 0.75 with the red envelopes.</summary>
	public static float PriceMultiplier(IEnumerable<float> discounts, bool redEnvelopes)
	{
		float multiplier = 1f;
		foreach (float amount in discounts ?? Enumerable.Empty<float>())
		{
			multiplier *= 1f - amount;
		}
		if (redEnvelopes)
		{
			multiplier *= 0.75f;
		}
		return multiplier;
	}

	/// <summary>PostHelpers.CreateBlueprintLetter: Mathf.CeilToInt(price × multiplier).</summary>
	public static int LetterPrice(int purchaseCost, float multiplier)
	{
		return (int)Math.Ceiling((double)((float)purchaseCost * multiplier));
	}

	// ---------------------------------------------------------------- batch 3 (WP08): renovation shop, desk half price

	/// <summary>The renovation night (vanilla CreateShopRequests: <c>day &gt; 0 &amp;&amp; day % 5 == 0</c>).</summary>
	public static bool IsRenovationNight(int day)
	{
		return day > 0 && day % 5 == 0;
	}

	/// <summary>
	/// What the CreateShopRequests prefix does with the night's first frame (day &gt;= 1, not restarted / loaded):
	/// <list type="bullet">
	/// <item>renovation night with the renovation shop on: skip the whole roll (no letters, no wallpaper / floor rolls
	/// inside), any night shop mode;</item>
	/// <item>free purchase: skip the roll; on a renovation night without the renovation shop the 6 wallpaper / floor rolls
	/// stay (the earlier behaviour);</item>
	/// <item>otherwise the vanilla roll.</item>
	/// </list>
	/// </summary>
	public static RollDecision Roll(NightShopMode mode, int day, bool renovationShop)
	{
		if (day < 1)
		{
			return RollDecision.Vanilla;
		}
		if (renovationShop && IsRenovationNight(day))
		{
			return RollDecision.Skip;
		}
		if (mode == NightShopMode.FreePurchase)
		{
			return IsRenovationNight(day) ? RollDecision.SkipKeepDecorRolls : RollDecision.Skip;
		}
		return RollDecision.Vanilla;
	}

	/// <summary>The shop window opens tonight (a session replaces the roll): free purchase, or the renovation shop's night.</summary>
	public static bool ShopOpens(NightShopMode mode, int day, bool renovationShop)
	{
		return day >= 1 && (mode == NightShopMode.FreePurchase || (renovationShop && IsRenovationNight(day)));
	}

	/// <summary>Kind of tonight's session.</summary>
	public static FreeBuyKind KindOf(int day, bool renovationShop)
	{
		return (renovationShop && IsRenovationNight(day)) ? FreeBuyKind.Renovation : FreeBuyKind.Normal;
	}

	/// <summary>
	/// The catalog test of one option for a session kind. Renovation: the vanilla renovation roll's requests (Decoration,
	/// SpecialEvent), plus a staple that carries the Decoration bit (the normal nights leave it out, so it is sold here,
	/// not lost). Normal with the renovation shop on: staples + default tags, nothing with the Decoration bit (the
	/// decorations moved to the renovation shop). Normal without the renovation shop: the full night roll (the earlier
	/// catalog, decorations every night).
	/// </summary>
	public static bool CanOffer(ShopOptionFacts option, FreeBuyKind kind, bool renovationShop)
	{
		if (option.IsRemoved || option.SellAsUpgrade || option.Appliance == 0)
		{
			return false;
		}
		if (kind == FreeBuyKind.Renovation)
		{
			return MatchesRequest(option, TagDecoration) || MatchesRequest(option, TagSpecialEvent) || (option.Staple != 0 && (option.Tags & TagDecoration) != 0);
		}
		if (!renovationShop)
		{
			return NightRollCanOffer(option);
		}
		if ((option.Tags & TagDecoration) != 0)
		{
			return false;
		}
		return MatchesRequest(option, TagBasic) || MatchesRequest(option, TagDefault);
	}

	/// <summary><see cref="Catalog(IEnumerable{ShopOptionFacts}, Func{int, bool}, Func{int, bool})" /> for a session kind.</summary>
	public static List<int> Catalog(IEnumerable<ShopOptionFacts> options, FreeBuyKind kind, bool renovationShop, Func<int, bool> inPool, Func<int, bool> allowed = null)
	{
		List<int> result = new List<int>();
		HashSet<int> seen = new HashSet<int>();
		foreach (ShopOptionFacts option in options ?? Enumerable.Empty<ShopOptionFacts>())
		{
			if (CanOffer(option, kind, renovationShop) && (inPool == null || inPool(option.Appliance)) && (allowed == null || allowed(option.Appliance)) && seen.Add(option.Appliance))
			{
				result.Add(option.Appliance);
			}
		}
		return result;
	}

	/// <summary>
	/// The picker hides pure cosmetics ("cosmetic"); the night shop allowed them because the roll offered them on
	/// decoration nights. With the renovation shop on, a normal night no longer sells them.
	/// </summary>
	public static bool AllowsHiddenReason(string reason, FreeBuyKind kind, bool renovationShop)
	{
		if (reason == null)
		{
			return true;
		}
		return reason == "cosmetic" && (kind == FreeBuyKind.Renovation || !renovationShop);
	}

	/// <summary>Price of a wallpaper / floor roll when they are not free: PriceTier.DecoCheap (30) with tonight's discounts.</summary>
	public const int DecorBasePrice = 30;

	public static int DecorPrice(bool free, float multiplier)
	{
		return free ? 0 : LetterPrice(DecorBasePrice, multiplier);
	}

	/// <summary>
	/// Paid wallpaper / floor rolls (renovation shop with "free" off) are charged from the restaurant's coins when they
	/// arrive: the rolls in cart order while the coins last. Returns the indexes (into <paramref name="prices" />) that
	/// are delivered; <paramref name="spent" /> = their total.
	/// </summary>
	public static List<int> AffordableDecors(IList<int> prices, int money, out int spent)
	{
		List<int> result = new List<int>();
		spent = 0;
		int left = Math.Max(0, money);
		for (int i = 0; i < (prices?.Count ?? 0); i++)
		{
			int price = Math.Max(0, prices[i]);
			if (price <= left)
			{
				left -= price;
				spent += price;
				result.Add(i);
			}
		}
		return result;
	}

	/// <summary>
	/// The blueprint desk's night letter is half price whenever the host's setting is on (user U6: every night, any night
	/// shop mode; the unconfirmed Q7 "free purchase only" limit is dropped).
	/// </summary>
	public static bool DeskHalfPriceApplies(bool settingOn)
	{
		return settingOn;
	}

	/// <summary>Letters the desk's grant makes in HandleNewShop: 1, plus one per CBlueprintGrantDuplicator when it can be duplicated.</summary>
	public static int DeskLetterCount(bool canBeDuplicated, int duplicators)
	{
		return canBeDuplicated ? 1 + Math.Max(0, duplicators) : 1;
	}
}

/// <summary>What the night's first frame does with the vanilla roll (<see cref="FreeBuyRules.Roll" />).</summary>
public enum RollDecision
{
	Vanilla = 0,
	Skip = 1,
	/// <summary>Skip the blueprints, keep the 6 wallpaper / floor rolls inside (free purchase without the renovation shop).</summary>
	SkipKeepDecorRolls = 2
}

/// <summary>The night shop session's kind (FreeBuyState.Kind).</summary>
public enum FreeBuyKind
{
	Normal = 0,
	/// <summary>The renovation night (day % 5 == 0): wallpapers, floors and decoration furniture.</summary>
	Renovation = 1
}

/// <summary>
/// The blueprint desk letters of one HandleNewShop update: appliance id → letters still to halve. HandleNewShop runs the
/// CGrantsExtraBlueprint loop (desks included) before any shop request, so the first letters of a desk's appliance in
/// that update are the desk's; letters of the same appliance are identical, so which copy is halved does not matter.
/// Pure (verified offline).
/// </summary>
public sealed class DeskHalfPriceLedger
{
	private readonly Dictionary<int, int> _left = new Dictionary<int, int>();

	public int Pending => _left.Values.Sum();

	public void Add(int appliance, int letters)
	{
		if (appliance == 0 || letters <= 0)
		{
			return;
		}
		_left[appliance] = (_left.TryGetValue(appliance, out var n) ? n : 0) + letters;
	}

	/// <summary>A letter of <paramref name="appliance" /> is being created: true (and one less to halve) when it is a desk's.</summary>
	public bool Take(int appliance)
	{
		if (!_left.TryGetValue(appliance, out var n) || n <= 0)
		{
			return false;
		}
		if (n == 1)
		{
			_left.Remove(appliance);
		}
		else
		{
			_left[appliance] = n - 1;
		}
		return true;
	}

	/// <summary>The letter's price multiplier at half price (the letter = ceil(price × multiplier), random prices included).</summary>
	public static float Halve(float multiplier)
	{
		return multiplier * 0.5f;
	}
}

/// <summary>
/// The night shop's right column under the cart (user batch 3 C1): who is not ready, the restaurant's coins, what the
/// cart costs, blueprints and rolls (red when more than the coins). Pure; <c>t</c> translates the English texts (FreeBuyText.T).
/// </summary>
public static class FreeBuyPanel
{
	public const string NotReadyText = "Not ready: {0}";

	public const string MoneyText = "Coins: {0}";

	public const string CostText = "Cart cost: {0}";

	public const string CostRandomText = "Cart cost: {0} (random prices tonight)";

	/// <summary>Over budget with paid wallpaper / floor rolls in the cart: the rolls the coins do not cover are not delivered.</summary>
	public const string CostRollsText = "Cart cost: {0} (rolls the coins do not cover are not delivered)";

	/// <summary>The coins as "$N" ("$0" too: a price of 0 reads "Free", coins do not).</summary>
	public static string CoinsText(int coins)
	{
		return "$" + coins.ToString(System.Globalization.CultureInfo.InvariantCulture);
	}

	/// <summary>Names of the present machines that are neither ready nor lost ("–" when none).</summary>
	public static string NotReadyNames(FreeBuyState state, Func<int, string> name)
	{
		List<string> names = (state?.NotReady ?? new List<int>()).Select((int m) => name(m)).ToList();
		return names.Count > 0 ? string.Join(", ", names.ToArray()) : "–";
	}

	/// <summary>The cart costs more than the coins (shown red). Unknown coins (&lt; 0) never.</summary>
	public static bool OverBudget(FreeBuyState state)
	{
		return state != null && state.Money >= 0 && state.TotalPrice > state.Money;
	}

	/// <summary>
	/// Over budget with a paid wallpaper / floor roll (<paramref name="isRoll" />, price &gt; 0) in the cart: the rolls are
	/// charged on delivery while the coins last, the rest are not delivered (the cost line says so).
	/// </summary>
	public static bool PaidRollsAtRisk(FreeBuyState state, Func<int, bool> isRoll)
	{
		return isRoll != null && OverBudget(state) && state.Cart.Any((KeyValuePair<int, int> p) => p.Value > 0 && isRoll(p.Key) && state.Price(p.Key) > 0);
	}

	/// <summary>
	/// The three lines: not ready, coins ("?" when unknown), cost (blueprints and rolls). <paramref name="coinsText" />
	/// formats the coins (null: "$N"); <paramref name="isRoll" /> tells wallpaper / floor rolls (null: none).
	/// </summary>
	public static string[] Lines(FreeBuyState state, Func<int, string> name, Func<string, string> t, Func<int, string> price, Func<int, string> coinsText = null, Func<int, bool> isRoll = null)
	{
		string coins = (state == null || state.Money < 0) ? "?" : (coinsText ?? CoinsText)(state.Money);
		string cost = price(state?.TotalPrice ?? 0);
		string costText = PaidRollsAtRisk(state, isRoll) ? CostRollsText : ((state != null && state.RandomPrices) ? CostRandomText : CostText);
		return new string[3]
		{
			string.Format(t(NotReadyText), NotReadyNames(state, name)),
			string.Format(t(MoneyText), coins),
			string.Format(t(costText), cost)
		};
	}
}

/// <summary>
/// The night shop's cart: copies per blueprint in the order they were first added. Adding and confirming cost
/// nothing; the letters it turns into are paid for in the game as usual.
/// </summary>
public sealed class FreeBuyCart
{
	/// <summary>Most copies of one blueprint.</summary>
	public static int MaxPerItem = 20;

	/// <summary>Most blueprints in one order (the door area plus the room inside take them all).</summary>
	public static int MaxTotal = 60;

	private readonly List<int> _order = new List<int>();

	private readonly Dictionary<int, int> _counts = new Dictionary<int, int>();

	public int Total { get; private set; }

	public int Distinct => _order.Count;

	public bool IsEmpty => Total == 0;

	/// <summary>(id, count) in the order the blueprints were first added.</summary>
	public List<KeyValuePair<int, int>> Items => _order.Select((int id) => new KeyValuePair<int, int>(id, _counts[id])).ToList();

	public int Count(int id)
	{
		return _counts.TryGetValue(id, out var n) ? n : 0;
	}

	/// <summary>One more copy. False when a limit is reached (nothing changes).</summary>
	public bool Add(int id)
	{
		int old = Count(id);
		if (old >= MaxPerItem || Total >= MaxTotal)
		{
			return false;
		}
		if (old == 0)
		{
			_order.Add(id);
		}
		_counts[id] = old + 1;
		Total++;
		return true;
	}

	/// <summary>One copy less (the entry goes away at 0). False when it was not in the cart.</summary>
	public bool Decrement(int id)
	{
		int old = Count(id);
		if (old == 0)
		{
			return false;
		}
		if (old == 1)
		{
			_counts.Remove(id);
			_order.Remove(id);
		}
		else
		{
			_counts[id] = old - 1;
		}
		Total--;
		return true;
	}

	/// <summary>Removes every copy of one blueprint. Returns how many were removed.</summary>
	public int Remove(int id)
	{
		int old = Count(id);
		if (old > 0)
		{
			_counts.Remove(id);
			_order.Remove(id);
			Total -= old;
		}
		return old;
	}

	public void Clear()
	{
		_order.Clear();
		_counts.Clear();
		Total = 0;
	}

	/// <summary>Drops every blueprint <paramref name="drop" /> accepts (e.g. no longer in tonight's catalog). Returns how many copies were dropped.</summary>
	public int RemoveWhere(Func<int, bool> drop)
	{
		int dropped = 0;
		foreach (int id in _order.Where(drop).ToList())
		{
			dropped += Remove(id);
		}
		return dropped;
	}

	/// <summary>The cart's price at <paramref name="price" /> per copy (shown for information, nothing is charged here).</summary>
	public int TotalPrice(Func<int, int> price)
	{
		int total = 0;
		foreach (int id in _order)
		{
			total += price(id) * _counts[id];
		}
		return total;
	}

	/// <summary>Every copy as its own entry (one letter each), grouped by blueprint in cart order.</summary>
	public List<int> Expand()
	{
		List<int> list = new List<int>(Total);
		foreach (int id in _order)
		{
			for (int i = 0; i < _counts[id]; i++)
			{
				list.Add(id);
			}
		}
		return list;
	}
}
