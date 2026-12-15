using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PlateUpQoL.Picker.Logic;

/// <summary>Request ops of the shared night shop (PickerRequest.Op; Id = appliance or machine, Count = delta / flag).</summary>
public static class FreeBuyOps
{
	/// <summary>Cart: Count more copies of Id (1 when Count is 0).</summary>
	public const string Add = "fb_add";

	/// <summary>Cart: one copy of Id less.</summary>
	public const string Decrement = "fb_dec";

	/// <summary>Cart: every copy of Id out.</summary>
	public const string Remove = "fb_remove";

	public const string Clear = "fb_clear";

	/// <summary>
	/// Machine Id (InputSourceIdentifier) is ready for the cart it was shown (Count = that cart's
	/// <see cref="FreeBuyState.CartStamp" />) or not ready (Count = 0). A ready for an older cart is refused.
	/// </summary>
	public const string Ready = "fb_ready";

	/// <summary>Only send the state back.</summary>
	public const string Get = "fb_get";

	/// <summary>Opens a shop session on a night that has none (a run loaded at night).</summary>
	public const string Open = "fb_open";

	/// <summary>
	/// Machine Id shows this session's window (Count = <see cref="FreeBuyState.Session" />): sent when the window opens and
	/// every <see cref="FreeBuySession.HeartbeatInterval" /> seconds while it stays open. A machine that never reports, or
	/// stops reporting, counts as ready (<see cref="FreeBuySession.Tick" />).
	/// </summary>
	public const string Shown = "fb_shown";

	/// <summary>Machine Id's window was closed or failed to show (Count = session): the machine counts as ready.</summary>
	public const string Lost = "fb_lost";

	/// <summary>
	/// The host ends the shop for everyone now (as if everyone were ready). Host only: the host's own window calls
	/// FreeBuyNet.HostFinishNow directly; this op arriving over the channel (a client, or anyone) is ignored
	/// (<see cref="FreeBuySession.Apply" /> refuses it).
	/// </summary>
	public const string FinishNow = "fb_finish";

	public static bool IsOp(string op)
	{
		return op != null && op.StartsWith("fb_", StringComparison.Ordinal);
	}
}

/// <summary>
/// The shared night shop as every player sees it (host-authoritative, broadcast over the request channel).
/// <see cref="Machines" /> are InputSourceIdentifier values: one per game instance (local co-op players share one).
/// </summary>
public sealed class FreeBuyState
{
	public const string Prefix = "fbs1;";

	/// <summary>Session number (0: no session tonight).</summary>
	public int Session;

	/// <summary>Bumps with every change of this session.</summary>
	public int Version;

	/// <summary>Identifies the cart's content: changes with every cart change (a Ready names the cart it agrees to).</summary>
	public int CartStamp;

	public int Day;

	/// <summary>The host's option (NightShopMode as int).</summary>
	public int Mode;

	/// <summary>Shopping in progress.</summary>
	public bool Open;

	/// <summary>Everyone was ready: the letters are at the door, the window closes.</summary>
	public bool Done;

	/// <summary>The game shows a popup / card choice first: no ready yet (the catalog can still change).</summary>
	public bool Blocked;

	/// <summary>No session tonight, but one can be opened (a run loaded at night in free-purchase mode).</summary>
	public bool CanStart;

	/// <summary>The random shop prices card: the letters get random prices.</summary>
	public bool RandomPrices;

	/// <summary>The host ended the shop before everyone was ready ("Finish now").</summary>
	public bool EndedByHost;

	/// <summary>Letters spawned when the session was done.</summary>
	public int Spawned;

	/// <summary>Session kind (FreeBuyKind as int): 0 = normal night, 1 = renovation shop. Key "t" (older decoders ignore it).</summary>
	public int Kind;

	/// <summary>The restaurant's coins (host SMoney), -1 = unknown. Key "g" (older decoders ignore it).</summary>
	public int Money = -1;

	public bool IsRenovation => Kind == (int)FreeBuyKind.Renovation;

	public List<int> Catalog = new List<int>();

	/// <summary>Letter price of each catalog entry (same order).</summary>
	public List<int> Prices = new List<int>();

	public List<KeyValuePair<int, int>> Cart = new List<KeyValuePair<int, int>>();

	public List<int> Present = new List<int>();

	public List<int> Ready = new List<int>();

	/// <summary>
	/// Machines whose window was lost (closed unexpectedly, never shown, stopped reporting, no mod): they count as
	/// ready (the window cannot be cancelled or closed, so a lost window must never block the others).
	/// </summary>
	public List<int> Lost = new List<int>();

	public int CartCount(int id)
	{
		foreach (KeyValuePair<int, int> item in Cart)
		{
			if (item.Key == id)
			{
				return item.Value;
			}
		}
		return 0;
	}

	public int CartTotal => Cart.Sum((KeyValuePair<int, int> p) => p.Value);

	public int Price(int id)
	{
		int index = Catalog.IndexOf(id);
		return (index >= 0 && index < Prices.Count) ? Prices[index] : 0;
	}

	public int TotalPrice => Cart.Sum((KeyValuePair<int, int> p) => Price(p.Key) * p.Value);

	public bool IsReady(int machine)
	{
		return Ready.Contains(machine);
	}

	/// <summary>Counts as ready because its window was lost (see <see cref="Lost" />).</summary>
	public bool IsLost(int machine)
	{
		return Lost.Contains(machine);
	}

	public int ReadyCount => Present.Count((int m) => Ready.Contains(m) || Lost.Contains(m));

	/// <summary>Present machines that are neither ready nor lost (the ones the host's "Finish now" would not wait for).</summary>
	public List<int> NotReady => Present.Where((int m) => !Ready.Contains(m) && !Lost.Contains(m)).ToList();

	/// <summary>True when <paramref name="other" /> is a later state of the same or of a newer session.</summary>
	public bool IsNewerThan(FreeBuyState other)
	{
		if (other == null)
		{
			return true;
		}
		if (Session != other.Session)
		{
			return true;
		}
		return Version >= other.Version;
	}

	public string Encode()
	{
		StringBuilder sb = new StringBuilder(Prefix);
		Put(sb, "s", I(Session));
		Put(sb, "v", I(Version));
		Put(sb, "cs", I(CartStamp));
		Put(sb, "d", I(Day));
		Put(sb, "m", I(Mode));
		Put(sb, "f", I((Open ? 1 : 0) | (Done ? 2 : 0) | (Blocked ? 4 : 0) | (CanStart ? 8 : 0) | (RandomPrices ? 16 : 0) | (EndedByHost ? 32 : 0)));
		Put(sb, "n", I(Spawned));
		Put(sb, "t", I(Kind));
		Put(sb, "g", I(Money));
		Put(sb, "c", string.Join(",", Catalog.Select(I).ToArray()));
		Put(sb, "p", string.Join(",", Prices.Select(I).ToArray()));
		Put(sb, "k", string.Join(",", Cart.Select((KeyValuePair<int, int> p) => I(p.Key) + ":" + I(p.Value)).ToArray()));
		Put(sb, "o", string.Join(",", Present.Select(I).ToArray()));
		Put(sb, "r", string.Join(",", Ready.Select(I).ToArray()));
		Put(sb, "l", string.Join(",", Lost.Select(I).ToArray()));
		return sb.ToString();
	}

	public static bool TryDecode(string text, out FreeBuyState state)
	{
		state = null;
		if (string.IsNullOrEmpty(text) || !text.StartsWith(Prefix, StringComparison.Ordinal))
		{
			return false;
		}
		Dictionary<string, string> map = new Dictionary<string, string>();
		foreach (string part in text.Substring(Prefix.Length).Split(';'))
		{
			int eq = part.IndexOf('=');
			if (eq > 0)
			{
				map[part.Substring(0, eq)] = part.Substring(eq + 1);
			}
		}
		if (!map.ContainsKey("s") || !map.ContainsKey("v"))
		{
			return false;
		}
		int flags = ToInt(Get(map, "f"));
		state = new FreeBuyState
		{
			Session = ToInt(Get(map, "s")),
			Version = ToInt(Get(map, "v")),
			CartStamp = ToInt(Get(map, "cs")),
			Day = ToInt(Get(map, "d")),
			Mode = ToInt(Get(map, "m")),
			Open = (flags & 1) != 0,
			Done = (flags & 2) != 0,
			Blocked = (flags & 4) != 0,
			CanStart = (flags & 8) != 0,
			RandomPrices = (flags & 16) != 0,
			EndedByHost = (flags & 32) != 0,
			Spawned = ToInt(Get(map, "n")),
			Kind = ToInt(Get(map, "t")),
			Money = map.ContainsKey("g") ? ToInt(Get(map, "g")) : (-1),
			Catalog = Ints(Get(map, "c")),
			Prices = Ints(Get(map, "p")),
			Present = Ints(Get(map, "o")),
			Ready = Ints(Get(map, "r")),
			Lost = Ints(Get(map, "l"))
		};
		foreach (string pair in Split(Get(map, "k")))
		{
			int colon = pair.IndexOf(':');
			if (colon > 0)
			{
				int id = ToInt(pair.Substring(0, colon));
				int count = ToInt(pair.Substring(colon + 1));
				if (id != 0 && count > 0)
				{
					state.Cart.Add(new KeyValuePair<int, int>(id, count));
				}
			}
		}
		return true;
	}

	private static void Put(StringBuilder sb, string key, string value)
	{
		if (sb.Length > Prefix.Length)
		{
			sb.Append(';');
		}
		sb.Append(key).Append('=').Append(value);
	}

	private static string Get(Dictionary<string, string> map, string key)
	{
		return map.TryGetValue(key, out var value) ? value : "";
	}

	private static IEnumerable<string> Split(string text)
	{
		return (text ?? "").Split(new char[1] { ',' }, StringSplitOptions.RemoveEmptyEntries);
	}

	private static List<int> Ints(string text)
	{
		return Split(text).Select(ToInt).ToList();
	}

	private static string I(int v)
	{
		return v.ToString(CultureInfo.InvariantCulture);
	}

	private static int ToInt(string s)
	{
		return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
	}
}

/// <summary>
/// Host side of one night's shared shop: one cart for everyone, a ready flag per machine. Any cart change clears
/// every ready flag (everybody agrees to the final cart). Players joining / leaving update <see cref="Present" />;
/// the ready set only counts present machines, so a player who leaves never blocks the others and a player who
/// joins has to be ready too.
/// The window cannot be cancelled or closed: it closes for everyone when everyone is ready, or when the host ends the
/// shop now (<see cref="HostFinishNow" />, host only; the same letters from the current cart). A machine whose window
/// is lost counts as ready (<see cref="Lost" />): the window reported it was closed / failed to show
/// (<see cref="FreeBuyOps.Lost" />), it never reported being shown within <see cref="ShowTimeout" /> seconds of
/// unblocked shopping (no mod, failed to open), or it stopped reporting for <see cref="LostTimeout" /> seconds
/// (crashed, the channel broke). A window that reports again (reopened) takes part again. The host's clock comes in
/// through <see cref="Tick" />. Pure (verified offline, tests/Picker/OfflineTests/FreeBuyTests.cs).
/// </summary>
public sealed class FreeBuySession
{
	/// <summary>Seconds between a shown window's reports (<see cref="FreeBuyOps.Shown" />).</summary>
	public const float HeartbeatInterval = 3f;

	/// <summary>A present machine whose window never reported for this long (not counting blocked time) counts as ready.</summary>
	public const float ShowTimeout = 20f;

	/// <summary>A window that reported and then stayed silent for this long counts as ready.</summary>
	public const float LostTimeout = 12f;

	private readonly SortedSet<int> _ready = new SortedSet<int>();

	private readonly SortedSet<int> _lost = new SortedSet<int>();

	/// <summary>Host time of each machine's last window report.</summary>
	private readonly Dictionary<int, float> _lastShown = new Dictionary<int, float>();

	/// <summary>Host time since which a present machine without any report is waited for (reset while blocked).</summary>
	private readonly Dictionary<int, float> _waitingSince = new Dictionary<int, float>();

	private float _now;

	/// <summary>Why the last machine counted as lost (diagnostics / self-test).</summary>
	public string LastLostReason { get; private set; } = "";

	private readonly SortedSet<int> _present = new SortedSet<int>();

	private List<int> _catalog = new List<int>();

	private List<int> _prices = new List<int>();

	public FreeBuySession(int id, int day, FreeBuyKind kind = FreeBuyKind.Normal)
	{
		Id = id;
		Day = day;
		Kind = kind;
		Open = true;
		CartStamp = FirstCartStamp(id);
	}

	/// <summary>Normal night or the renovation shop (fixed for the session).</summary>
	public FreeBuyKind Kind { get; }

	/// <summary>The restaurant's coins as the host sees them (-1 = unknown), shown in every window.</summary>
	public int Money { get; private set; } = -1;

	/// <summary>The host's coins changed (the window shows them). True when anything changed.</summary>
	public bool SetMoney(int money)
	{
		if (money == Money)
		{
			return false;
		}
		Money = money;
		Changed();
		return true;
	}

	/// <summary>
	/// The first cart stamp of session <paramref name="id" />: sessions start far apart, so a Ready that was sent
	/// for another night's cart never matches this session's cart.
	/// </summary>
	public static int FirstCartStamp(int id)
	{
		return 1 + (int)((uint)id % 20000u) * 100000;
	}

	public int Id { get; }

	public int Day { get; }

	public bool Open { get; private set; }

	public bool Done { get; private set; }

	public bool Blocked { get; private set; }

	public bool RandomPrices { get; private set; }

	/// <summary>The host asked to end the shop now (<see cref="HostFinishNow" />); the host's next frame finishes it.</summary>
	public bool FinishRequested { get; private set; }

	/// <summary>The session finished because the host ended it, not because everyone was ready.</summary>
	public bool EndedByHost { get; private set; }

	public int Spawned { get; private set; }

	public int Version { get; private set; }

	/// <summary>Changes with every cart change; a Ready request names the stamp of the cart the player saw.</summary>
	public int CartStamp { get; private set; }

	public FreeBuyCart Cart { get; } = new FreeBuyCart();

	public IReadOnlyCollection<int> Present => _present;

	public IReadOnlyCollection<int> Ready => _ready;

	/// <summary>Machines that count as ready because their window was lost.</summary>
	public IReadOnlyCollection<int> Lost => _lost;

	/// <summary>The machine's window reported being shown (and was not lost since).</summary>
	public bool HasShown(int machine)
	{
		return _lastShown.ContainsKey(machine) && !_lost.Contains(machine);
	}

	public IReadOnlyList<int> Catalog => _catalog;

	/// <summary>Every present machine is ready or lost (and at least one is present).</summary>
	public bool AllReady => Open && !Done && !Blocked && _present.Count > 0 && _present.All((int m) => _ready.Contains(m) || _lost.Contains(m));

	/// <summary>
	/// The host finishes the session now (spawns the cart's letters, every window closes): everyone is ready, or the
	/// host ended it (<see cref="HostFinishNow" />). Never while the game shows a popup / card choice first.
	/// </summary>
	public bool ShouldFinish => AllReady || (FinishRequested && Open && !Done && !Blocked && _present.Count > 0);

	/// <summary>
	/// The host ends the shop for everyone now, with the current cart, without waiting for the players that are not
	/// ready (the user's decision: an idle player must not hold everyone in the shop). Host only: called by the host's
	/// own window, never from a channel request (<see cref="Apply" /> ignores <see cref="FreeBuyOps.FinishNow" />).
	/// Refused while the game blocks the shop (popup / card choice). True when it changed anything.
	/// </summary>
	public bool HostFinishNow()
	{
		if (!Open || Done || Blocked || _present.Count == 0 || FinishRequested)
		{
			return false;
		}
		FinishRequested = true;
		Changed();
		return true;
	}

	private void Changed()
	{
		Version++;
	}

	private void CartChanged()
	{
		_ready.Clear();
		CartStamp = (CartStamp == int.MaxValue) ? 1 : (CartStamp + 1);
		Changed();
	}

	public bool Offers(int id)
	{
		return _catalog.Contains(id);
	}

	public int Price(int id)
	{
		int index = _catalog.IndexOf(id);
		return (index >= 0 && index < _prices.Count) ? _prices[index] : 0;
	}

	/// <summary>Tonight's catalog (and letter prices). Cart entries that are no longer offered are dropped. True when anything changed.</summary>
	public bool SetCatalog(IList<int> ids, IList<int> prices, bool randomPrices)
	{
		List<int> newIds = (ids ?? new List<int>()).ToList();
		List<int> newPrices = (prices ?? new List<int>()).ToList();
		if (newIds.SequenceEqual(_catalog) && newPrices.SequenceEqual(_prices) && randomPrices == RandomPrices)
		{
			return false;
		}
		_catalog = newIds;
		_prices = newPrices;
		RandomPrices = randomPrices;
		HashSet<int> offered = new HashSet<int>(newIds);
		if (Cart.RemoveWhere((int id) => !offered.Contains(id)) > 0)
		{
			CartChanged();
		}
		else
		{
			Changed();
		}
		return true;
	}

	public bool SetBlocked(bool blocked)
	{
		if (blocked == Blocked)
		{
			return false;
		}
		Blocked = blocked;
		if (blocked)
		{
			_ready.Clear();
		}
		Changed();
		return true;
	}

	/// <summary>The machines in the game now. Ready flags of machines that left are dropped. True when anything changed.</summary>
	public bool SetPresent(IEnumerable<int> machines)
	{
		SortedSet<int> now = new SortedSet<int>(machines ?? Enumerable.Empty<int>());
		if (now.SetEquals(_present))
		{
			return false;
		}
		_present.Clear();
		_present.UnionWith(now);
		_ready.IntersectWith(_present);
		// A machine that left and comes back starts over (its window has to report again).
		_lost.IntersectWith(_present);
		foreach (int gone in _waitingSince.Keys.Where((int m) => !_present.Contains(m)).ToList())
		{
			_waitingSince.Remove(gone);
		}
		foreach (int gone in _lastShown.Keys.Where((int m) => !_present.Contains(m)).ToList())
		{
			_lastShown.Remove(gone);
		}
		Changed();
		return true;
	}

	/// <summary>Sets the host's clock (seconds, unscaled) for the next window reports without applying the fallbacks.</summary>
	public void SetClock(float now)
	{
		_now = now;
	}

	/// <summary>
	/// The host's clock (seconds, unscaled). Applies the fallbacks: a present machine whose window never reported for
	/// <see cref="ShowTimeout" /> seconds of unblocked shopping, or stopped reporting for <see cref="LostTimeout" />
	/// seconds, counts as ready. True when anything changed.
	/// </summary>
	public bool Tick(float now)
	{
		_now = now;
		if (!Open || Done)
		{
			return false;
		}
		bool changed = false;
		foreach (int machine in _present)
		{
			if (_lost.Contains(machine))
			{
				continue;
			}
			if (_lastShown.TryGetValue(machine, out var seen))
			{
				if (now - seen > LostTimeout)
				{
					changed |= MarkLost(machine, "no report for " + (int)(now - seen) + " s");
				}
				continue;
			}
			// The window opens by itself only while the game shows no popup / card choice: wait from then on.
			if (Blocked || !_waitingSince.TryGetValue(machine, out var since))
			{
				_waitingSince[machine] = now;
			}
			else if (now - since > ShowTimeout)
			{
				changed |= MarkLost(machine, "never shown");
			}
		}
		if (changed)
		{
			Changed();
		}
		return changed;
	}

	/// <summary>The machine's window is open for this session (first report or heartbeat). True when it was lost before.</summary>
	public bool WindowShown(int machine)
	{
		if (!Open || Done)
		{
			return false;
		}
		_lastShown[machine] = _now;
		_waitingSince.Remove(machine);
		if (_lost.Remove(machine))
		{
			Changed();
			return true;
		}
		return false;
	}

	/// <summary>The machine's window was closed unexpectedly or failed to show: it counts as ready. True when it changed.</summary>
	public bool WindowLost(int machine)
	{
		if (!Open || Done)
		{
			return false;
		}
		_lastShown.Remove(machine);
		if (MarkLost(machine, "window closed / failed to show"))
		{
			Changed();
			return true;
		}
		return false;
	}

	private bool MarkLost(int machine, string why)
	{
		if (!_lost.Add(machine))
		{
			return false;
		}
		_lastShown.Remove(machine);
		_waitingSince.Remove(machine);
		LastLostReason = machine + ": " + why;
		return true;
	}

	/// <summary>Applies one request. Returns false when nothing changed (closed session, unknown item, limits).</summary>
	public bool Apply(string op, int id, int count)
	{
		if (!Open || Done)
		{
			return false;
		}
		switch (op)
		{
		case FreeBuyOps.Add:
		{
			if (!Offers(id))
			{
				return false;
			}
			int n = Math.Max(1, count);
			int added = 0;
			for (int i = 0; i < n && Cart.Add(id); i++)
			{
				added++;
			}
			if (added > 0)
			{
				CartChanged();
			}
			return added > 0;
		}
		case FreeBuyOps.Decrement:
			if (Cart.Decrement(id))
			{
				CartChanged();
				return true;
			}
			return false;
		case FreeBuyOps.Remove:
			if (Cart.Remove(id) > 0)
			{
				CartChanged();
				return true;
			}
			return false;
		case FreeBuyOps.Clear:
			if (!Cart.IsEmpty)
			{
				Cart.Clear();
				CartChanged();
				return true;
			}
			return false;
		case FreeBuyOps.Ready:
			return (count == 0) ? SetReady(id, ready: false) : SetReadyFor(id, count);
		case FreeBuyOps.Shown:
			return count == Id && WindowShown(id);
		case FreeBuyOps.Lost:
			return count == Id && WindowLost(id);
		case FreeBuyOps.FinishNow:
			// Host only (HostFinishNow): a request over the channel never ends the shop.
			return false;
		default:
			return false;
		}
	}

	/// <summary>Only present machines can be ready, and not while the game shows a popup / card choice first.</summary>
	public bool SetReady(int machine, bool ready)
	{
		if (!Open || Done || !_present.Contains(machine) || (ready && Blocked))
		{
			return false;
		}
		bool changed = ready ? _ready.Add(machine) : _ready.Remove(machine);
		if (changed)
		{
			Changed();
		}
		return changed;
	}

	/// <summary>
	/// Ready for the cart with stamp <paramref name="cartStamp" /> (what the player saw when clicking). Refused when
	/// the cart changed in between (another player's +/− arrived first): the player has to look again.
	/// </summary>
	public bool SetReadyFor(int machine, int cartStamp)
	{
		if (cartStamp != CartStamp)
		{
			return false;
		}
		return SetReady(machine, ready: true);
	}

	/// <summary>Everyone was ready (or the host ended it) and the letters were spawned: the session is over.</summary>
	public void Finish(int spawned)
	{
		EndedByHost = !AllReady && FinishRequested;
		Spawned = spawned;
		Done = true;
		Open = false;
		Changed();
	}

	/// <summary>The night ended (or the restaurant was left) before everyone was ready: nothing is spawned.</summary>
	public void Discard()
	{
		Open = false;
		Changed();
	}

	public FreeBuyState Snapshot(int mode)
	{
		return new FreeBuyState
		{
			Session = Id,
			Version = Version,
			CartStamp = CartStamp,
			Day = Day,
			Mode = mode,
			Open = Open,
			Done = Done,
			Blocked = Blocked,
			RandomPrices = RandomPrices,
			EndedByHost = EndedByHost,
			Spawned = Spawned,
			Kind = (int)Kind,
			Money = Money,
			Catalog = _catalog.ToList(),
			Prices = _prices.ToList(),
			Cart = Cart.Items,
			Present = _present.ToList(),
			Ready = _ready.ToList(),
			Lost = _lost.ToList()
		};
	}
}

/// <summary>
/// Host: whether a restaurant that was just entered (a save loaded at night, the day restarted) opens the night shop
/// by itself. A loaded night has no vanilla roll, so in free-purchase mode the shop opens for every player as on any
/// other night (duplicate blueprints are fine: the players choose them and still pay for them). The loaded world's
/// night / day markers may take a few frames: <see cref="Step" /> waits up to <see cref="MaxWaitFrames" /> frames
/// for them, then decides once. Pure (verified offline, tests/OfflineTests/FreeBuyTests.cs).
/// </summary>
public sealed class LoadedNightOpener
{
	public const int MaxWaitFrames = 300;

	private int _waited;

	/// <summary>A restaurant was entered and the decision is still open.</summary>
	public bool Pending { get; private set; }

	public void Entered()
	{
		Pending = true;
		_waited = 0;
	}

	public void Cancel()
	{
		Pending = false;
	}

	/// <summary>
	/// One host frame in the restaurant. True: open a session for night <paramref name="day" /> now. Decides once per
	/// entry: on the first night frame with a known day, or never when the restaurant is in the day.
	/// </summary>
	/// <param name="night">SIsNightTime.</param>
	/// <param name="daytime">SIsDayTime.</param>
	/// <param name="dayKnown">SDay exists (otherwise <paramref name="day" /> means nothing yet).</param>
	/// <param name="day">SDay.Day (0 = the run's first night: the vanilla start, no shop).</param>
	/// <param name="freePurchase">The shop opens on night <paramref name="day" /> (FreeBuyRules.ShopOpens: free purchase, or the renovation shop's night).</param>
	/// <param name="hasSession">A session exists already (e.g. the night's roll was skipped this frame).</param>
	/// <param name="nightDone">This night was shopped and stays done (only after leaving practice mode, see <see cref="CompletedNights" />).</param>
	public bool Step(bool night, bool daytime, bool dayKnown, int day, bool freePurchase, bool hasSession, bool nightDone)
	{
		if (!Pending)
		{
			return false;
		}
		if (daytime && !night)
		{
			Pending = false;
			return false;
		}
		if (!night || !dayKnown)
		{
			if (++_waited >= MaxWaitFrames)
			{
				Pending = false;
			}
			return false;
		}
		Pending = false;
		return day >= 1 && freePurchase && !hasSession && !nightDone;
	}
}

/// <summary>Texts of the shared ready button (English keys of FreeBuyText). Pure.</summary>
public static class FreeBuyLabels
{
	/// <summary>
	/// "Skip" while the shared cart is empty (everyone ready on an empty cart closes the shop, nothing is spawned),
	/// "Ready" otherwise; "★" when this machine is ready. {0} = "ready/present".
	/// </summary>
	public static string ReadyButton(bool cartEmpty, bool ready)
	{
		if (cartEmpty)
		{
			return ready ? "★ Skip {0}" : "Skip {0}";
		}
		return ready ? "★ Ready {0}" : "Ready {0}";
	}

	/// <summary>
	/// The host's "Finish now" button: shown only to the host while the shop is open with more than one machine in the
	/// game (alone, Ready / Skip already ends it). Clients never see it.
	/// </summary>
	public static bool ShowFinishNow(bool isHost, FreeBuyState state)
	{
		return isHost && state != null && state.Open && !state.Done && state.Present.Count > 1;
	}

	/// <summary>The host's "Finish now" button: "{0}" = players not ready; armed = waiting for the confirming click.</summary>
	public static string FinishNowButton(bool armed)
	{
		return armed ? "Click again: finish for everyone" : "Finish now ({0} not ready)";
	}

	/// <summary>The note shown when the first click arms "Finish now". {0} = names not ready, {1} = seconds.</summary>
	public const string FinishNowConfirmNote = "End the shop for everyone now with the current cart? Not ready: {0}. Click again within {1} s to confirm.";

	/// <summary>The note after this machine's Ready / Skip was cleared by a cart change.</summary>
	public static string CartChanged(bool cartEmpty)
	{
		return cartEmpty ? "The cart changed: check it and press Skip again." : "The cart changed: check it and press Ready again.";
	}
}

/// <summary>
/// Two-click confirmation of the host's "Finish now": the first click arms it, a second click within
/// <see cref="Seconds" /> confirms; later the first click arms again. Pure (verified offline).
/// </summary>
public sealed class FinishNowConfirm
{
	public const float Seconds = 4f;

	private float _armedUntil = float.NegativeInfinity;

	private int _session;

	/// <summary>Armed for session <paramref name="session" /> at <paramref name="now" /> (waiting for the second click).</summary>
	public bool Armed(int session, float now)
	{
		return session == _session && now <= _armedUntil;
	}

	/// <summary>One click at <paramref name="now" />. True: confirmed (finish now); false: armed (show the confirmation).</summary>
	public bool Click(int session, float now)
	{
		if (Armed(session, now))
		{
			Reset();
			return true;
		}
		_session = session;
		_armedUntil = now + Seconds;
		return false;
	}

	public void Reset()
	{
		_armedUntil = float.NegativeInfinity;
		_session = 0;
	}
}

/// <summary>
/// The nights (restaurant seed : day) whose shop session finished, so the shop is not offered twice on one night
/// while the game goes on. The game makes full saves of the restaurant on the night's first unpaused frame
/// (FullSaveAtNight, before anyone shopped), at every day start (StartNewDay, the save "restart day" loads), when the
/// practice-mode popup opens (StartPracticePopup) and on "quit to HQ" (PlayerManager). Per the user's decision a
/// loaded night opens the shop by itself even if it was shopped before (duplicate blueprints are fine, the players
/// choose and pay for them), so a load forgets every finished night (<see cref="ForgetOnLoad" />). The one exception
/// is leaving practice mode: it reloads the save made when the practice popup opened, i.e. the same night a moment
/// ago, so a night finished before that save (<see cref="MarkSaved" />) stays done. Pure (verified offline).
/// </summary>
public sealed class CompletedNights
{
	private readonly Dictionary<string, bool> _nights = new Dictionary<string, bool>();

	public int Count => _nights.Count;

	/// <summary>
	/// A session finished. <paramref name="lettersInSave" />: the night's save had not happened yet, so it will hold
	/// the letters.
	/// </summary>
	public void Add(string key, bool lettersInSave)
	{
		if (key != null)
		{
			_nights[key] = lettersInSave;
		}
	}

	public bool Contains(string key)
	{
		return key != null && _nights.ContainsKey(key);
	}

	/// <summary>A restaurant was (re)loaded: nights whose letters are in no save can be shopped again. Returns how many.</summary>
	public int ForgetUnsaved()
	{
		List<string> unsaved = _nights.Where((KeyValuePair<string, bool> n) => !n.Value).Select((KeyValuePair<string, bool> n) => n.Key).ToList();
		foreach (string key in unsaved)
		{
			_nights.Remove(key);
		}
		return unsaved.Count;
	}

	/// <summary>
	/// A restaurant was entered or reloaded in place. <paramref name="leftPractice" />: the load is leaving practice
	/// mode (the night continues from the practice popup's save): only nights whose letters are in no save are forgotten.
	/// Any other load (continue a run, "restart day", a new run) forgets every finished night, so the loaded night opens
	/// its shop. Returns how many nights were forgotten.
	/// </summary>
	public int ForgetOnLoad(bool leftPractice)
	{
		if (leftPractice)
		{
			return ForgetUnsaved();
		}
		int n = _nights.Count;
		_nights.Clear();
		return n;
	}

	/// <summary>A full save of the restaurant: every night finished so far has its letters in it. Returns how many changed.</summary>
	public int MarkSaved()
	{
		List<string> unsaved = _nights.Where((KeyValuePair<string, bool> n) => !n.Value).Select((KeyValuePair<string, bool> n) => n.Key).ToList();
		foreach (string key in unsaved)
		{
			_nights[key] = true;
		}
		return unsaved.Count;
	}

	public void Clear()
	{
		_nights.Clear();
	}
}
