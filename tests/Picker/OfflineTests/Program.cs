using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PlateUpQoL.Picker.Logic;

namespace OfflineTests;

/// <summary>
/// Offline checks of the catalog rules, rich text and channel codec.
/// Usage: dotnet run --project tests/OfflineTests -- [path to appliances-dump.json] [--list]
/// The dump (written by an in-game dumper) has one object per appliance with its asset name, en/zh info,
/// ShoppingTags, flags, upgrades and properties, plus the Decor objects.
/// </summary>
public static partial class Program
{
	private static int _fail;

	private static void Check(string name, bool ok, string detail = "")
	{
		if (!ok)
		{
			_fail++;
		}
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? " — " + detail : ""));
	}

	// The dump has no Appliance.Enchantments; these are the enchanting-desk results the in-game run (2026-12-12,
	// _test/AppliancePicker/result.txt) showed as reachable. Enchanting Desk and Ordering Terminal - Fast Food were
	// hidden there even with the enchantment closure, so they are not in this list.
	private static readonly HashSet<string> EnchantmentResults = new HashSet<string>
	{
		"Cauldron", "Magic Mirror", "Illusion Wall", "Levitation Station", "Instant Wand Stand", "Magic Broom Bucket", "Pickling Station",
		"Pouch of Holding Stand", "Ghost Clipboard", "Ghost Knife", "Ghost Rolling Pin", "Ghost Scrubber", "Magic Spring", "Poison Apple Tree",
		"Self-Cleaning Plate Stack", "Vanishing Circle", "Table - Sharing Cauldron", "Table - Permanent Consumables", "Levitation Belt"
	};

	/// <summary>Never offered as a blueprint: no shop flag, not an upgrade / enchantment / granted blueprint.</summary>
	private static readonly string[] NeverBlueprints =
	{
		"Piano", "Rug", "Lantern", "Beer Tap", "Upgrade Kit", "Infinite Bin", "Oven - Weak", "Kneading Station X", "Enchanting Desk",
		"Ordering Terminal - Fast Food", "Host Stand - Bookings", "Extra Life", "Beehive",
		// Only ever delivered as a parcel (dish start via Item.DedicatedProvider), never as a blueprint.
		"Source - Burger Patty", "Source - Chocolate"
	};

	/// <summary>The theme unlock cards' Chinese names (PickerCategories.SeriesName reads them from the game).</summary>
	private static readonly Dictionary<string, string> SeriesZh = new Dictionary<string, string>
	{
		{ "Exclusive", "独家美味" }, { "Affordable", "实惠" }, { "Charming", "魅力" }, { "Formal", "庄重" }, { "Refined", "雅致" }, { "Kitchen", "厨房" }
	};

	private static bool HasLatin(string s)
	{
		return (s ?? "").Any((char ch) => (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z'));
	}

	private static List<PoolSource> PoolSources(List<JsonElement> appliances, Dictionary<string, int> idOf)
	{
		// Hang the enchantment results off the Hob (a shop item) so they enter the pool the way they do in-game.
		int hob = idOf["Hob"];
		return appliances.Select(delegate(JsonElement a)
		{
			int id = a.GetProperty("ID").GetInt32();
			PoolSource p = new PoolSource
			{
				Id = id,
				IsPurchasable = a.GetProperty("IsPurchasable").GetBoolean(),
				IsPurchasableAsUpgrade = a.GetProperty("IsPurchasableAsUpgrade").GetBoolean(),
				Season = a.GetProperty("Season").GetString()
			};
			p.Upgrades.AddRange(a.GetProperty("Upgrades").EnumerateArray().Select((JsonElement u) => u.GetString()).Where(idOf.ContainsKey).Select((string u) => idOf[u]));
			if (id == hob)
			{
				p.Enchantments.AddRange(EnchantmentResults.Where(idOf.ContainsKey).Select((string n) => idOf[n]));
			}
			return p;
		}).ToList();
	}

	public static int Main(string[] args)
	{
		Console.OutputEncoding = System.Text.Encoding.UTF8;
		string path = args.FirstOrDefault((string a) => !a.StartsWith("--")) ?? "D:/Proj/research-v2/appliances-dump.json";
		bool list = args.Contains("--list");
		PureTests();
		FreeBuyTests.Run(Check);
		if (!File.Exists(path))
		{
			Console.WriteLine("SKIP dump tests — no dump at " + path);
			return _fail == 0 ? 0 : 1;
		}
		using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
		List<JsonElement> appliances = doc.RootElement.GetProperty("appliances").EnumerateArray().ToList();
		Dictionary<string, int> idOf = new Dictionary<string, int>();
		foreach (JsonElement a in appliances)
		{
			idOf.TryAdd(a.GetProperty("asset").GetString(), a.GetProperty("ID").GetInt32());
		}
		string season = args.FirstOrDefault((string a) => a.StartsWith("--season="))?.Substring(9) ?? "Normal";
		List<PoolSource> sources = PoolSources(appliances, idOf);
		Dictionary<int, string> pool = CatalogRules.BlueprintPool(sources, new int[1] { idOf["Booking Desk"] }, season);
		FreeBuyTests.RunDump(appliances, pool, Check);
		Console.WriteLine("INFO season=" + season + " blueprint pool=" + pool.Count + ": " + string.Join(", ", pool.GroupBy((KeyValuePair<int, string> p) => p.Value).OrderBy((IGrouping<string, KeyValuePair<int, string>> g) => g.Key).Select((IGrouping<string, KeyValuePair<int, string>> g) => g.Key + "=" + g.Count())));
		List<(ApplianceFacts facts, string zh)> all = appliances.Select((JsonElement a) => (Facts(a, pool.Keys), a.GetProperty("zh").GetProperty("Name").GetString())).ToList();
		Dictionary<string, List<string>> hidden = new Dictionary<string, List<string>>();
		Dictionary<string, List<string>> categories = new Dictionary<string, List<string>>();
		foreach (var (facts, zh) in all)
		{
			string reason = CatalogRules.HiddenReason(facts);
			if (reason != null)
			{
				if (!hidden.ContainsKey(reason))
				{
					hidden[reason] = new List<string>();
				}
				hidden[reason].Add(facts.AssetName);
				continue;
			}
			string key = CatalogRules.CategoryKey(CatalogRules.Classify(facts, out var series), series);
			if (!categories.ContainsKey(key))
			{
				categories[key] = new List<string>();
			}
			categories[key].Add(zh + "[" + facts.AssetName + "]");
		}
		foreach (KeyValuePair<string, List<string>> c in categories.OrderBy((KeyValuePair<string, List<string>> c) => c.Key))
		{
			Console.WriteLine("INFO " + c.Key + " = " + c.Value.Count + (list ? ": " + string.Join(", ", c.Value) : ""));
		}
		foreach (KeyValuePair<string, List<string>> h in hidden.OrderBy((KeyValuePair<string, List<string>> h) => h.Key))
		{
			Console.WriteLine("INFO hidden " + h.Key + " = " + h.Value.Count + (list || h.Key == "cosmetic" || h.Key == CatalogRules.NotInBlueprintPool ? ": " + string.Join(", ", h.Value) : ""));
		}
		// Blueprint pool of the dump (season Normal). Matches the in-game run of 2026-12-12 minus the parcel-only
		// Source - Burger Patty (Ingredients) and Source - Chocolate (Kitchen).
		Dictionary<string, int> expected = new Dictionary<string, int>
		{
			["Ingredients"] = 55,
			["Kitchen"] = 69,
			["Automation"] = 20,
			["Dining"] = 28,
			["Research"] = 6,
			["Series:Exclusive"] = 7,
			["Series:Affordable"] = 7,
			["Series:Charming"] = 6,
			["Series:Formal"] = 6,
			["Series:Refined"] = 7,
			["OtherDecor"] = 2
		};
		foreach (KeyValuePair<string, int> e in expected)
		{
			int n = categories.TryGetValue(e.Key, out var l) ? l.Count : 0;
			Check("count " + e.Key, n == e.Value, n + " (expected " + e.Value + ")");
		}
		Check("only known categories", categories.Keys.All(expected.ContainsKey), string.Join(",", categories.Keys));
		Dictionary<int, string> themeOf = appliances.ToDictionary((JsonElement a) => a.GetProperty("ID").GetInt32(), (JsonElement a) => a.GetProperty("ThemeRequired").GetString());
		foreach (bool chinese in new[] { true, false })
		{
			List<NameCandidate> names = all.Where((x) => CatalogRules.IsVisible(x.facts)).Select((x) => new NameCandidate
			{
				Id = x.facts.Id,
				Display = chinese && !string.IsNullOrWhiteSpace(x.zh) ? x.zh : x.facts.EnglishName,
				English = x.facts.EnglishName,
				Asset = x.facts.AssetName.StartsWith("Source - ") ? x.facts.AssetName.Substring(9) : x.facts.AssetName,
				Local = chinese ? NameDisambiguator.ChineseQualifier(x.facts.AssetName.StartsWith("Source - ") ? x.facts.AssetName.Substring(9) : x.facts.AssetName) : null,
				Series = themeOf.TryGetValue(x.facts.Id, out var theme) && theme != "Null" ? (chinese ? (SeriesZh.TryGetValue(theme, out var zt) ? zt : theme) : theme) : null
			}).ToList();
			string lang = chinese ? "zh" : "en";
			int before = names.GroupBy((NameCandidate n) => n.Display.Trim()).Count((IGrouping<string, NameCandidate> g) => g.Count() > 1);
			Dictionary<int, string> labels = NameDisambiguator.Labels(names, allowForeign: !chinese);
			List<string> clashes = labels.Values.GroupBy((string v) => v).Where((IGrouping<string, string> g) => g.Count() > 1).Select((IGrouping<string, string> g) => g.Key).ToList();
			Check("names unique after disambiguation (" + lang + ")", clashes.Count == 0 && labels.Count == names.Count, string.Join(", ", clashes));
			Console.WriteLine("INFO " + lang + ": " + before + " shared names -> " + string.Join(", ", names.Where((NameCandidate n) => labels[n.Id] != n.Display.Trim()).Select((NameCandidate n) => labels[n.Id])));
			if (chinese)
			{
				int strawberry = idOf.TryGetValue("Source - Strawberry", out var s) ? s : 0;
				int corn = idOf.TryGetValue("Source - Corn", out var c) ? c : 0;
				// No English in a Chinese label whose name the game has in Chinese.
				List<string> mixed = names.Where((NameCandidate n) => labels[n.Id] != n.Display.Trim() && !HasLatin(n.Display) && HasLatin(labels[n.Id])).Select((NameCandidate n) => labels[n.Id]).ToList();
				Check("qualifiers in Chinese, no English (zh)", mixed.Count == 0, string.Join(", ", mixed));
				Check("Strawberry crate no longer looks like Corn (zh)", labels.ContainsKey(strawberry) && labels.ContainsKey(corn) && labels[strawberry] != labels[corn], (labels.TryGetValue(strawberry, out var ls) ? ls : "?") + " / " + (labels.TryGetValue(corn, out var lc) ? lc : "?"));
			}
		}
		Expect(all, "Hob", "Kitchen");
		Expect(all, "Belt", "Automation");
		Expect(all, "Painting", "OtherDecor");
		Expect(all, "Formal Vase", "Series:Formal");
		Expect(all, "Source - Flour", "Ingredients");
		Expect(all, "Blueprint Cabinet", "Research");
		Expect(all, "Floor Protector", "Kitchen");
		Expect(all, "Mixer", "Kitchen");
		Expect(all, "Combiner", "Automation");
		Expect(all, "Teleporter", "Automation");
		List<string> hiddenNotInPool = hidden.TryGetValue(CatalogRules.NotInBlueprintPool, out var np) ? np : new List<string>();
		Check("every visible appliance is in the blueprint pool", all.Where((x) => CatalogRules.IsVisible(x.facts)).All((x) => pool.ContainsKey(x.facts.Id)));
		List<string> poolHidden = all.Where((x) => CatalogRules.PoolItemHiddenReason(x.facts) != null).Select((x) => x.facts.AssetName + " [" + CatalogRules.PoolItemHiddenReason(x.facts) + "]").ToList();
		Check("every pool appliance is visible (except pure cosmetics)", poolHidden.Count == 0, string.Join(", ", poolHidden));
		List<string> shopHidden = appliances.Where((JsonElement a) => CatalogRules.InShopOptions(sources.First((PoolSource p) => p.Id == a.GetProperty("ID").GetInt32()), season) && hiddenNotInPool.Contains(a.GetProperty("asset").GetString())).Select((JsonElement a) => a.GetProperty("asset").GetString()).ToList();
		Check("no shop option is hidden as not-in-pool", shopHidden.Count == 0, string.Join(", ", shopHidden));
		List<string> upgradeHidden = appliances.Where((JsonElement a) => pool.ContainsKey(a.GetProperty("ID").GetInt32())).SelectMany((JsonElement a) => a.GetProperty("Upgrades").EnumerateArray().Select((JsonElement u) => u.GetString())).Where(hiddenNotInPool.Contains).ToList();
		Check("upgrades of pool items are in the pool", upgradeHidden.Count == 0, string.Join(", ", upgradeHidden));
		foreach (string name in NeverBlueprints)
		{
			ApplianceFacts f = all.Select((x) => x.facts).FirstOrDefault((ApplianceFacts x) => x.AssetName == name);
			Check(name + " hidden: not in blueprint pool", f != null && CatalogRules.HiddenReason(f) == CatalogRules.NotInBlueprintPool, f == null ? "missing" : (CatalogRules.HiddenReason(f) ?? "visible"));
		}
		Check("magic items via enchantments visible", all.Count((x) => EnchantmentResults.Contains(x.facts.AssetName) && CatalogRules.IsVisible(x.facts)) == EnchantmentResults.Count);
		// IsPurchasableAsUpgrade: offered by the shop only on an "upgraded shop" roll, and by the research desk.
		Check("upgrade-only desks visible (Copying / Discount / Blueprint Desk)", all.Count((x) => (x.facts.AssetName == "Blueprint Copy Desk" || x.facts.AssetName == "Blueprint Discount Desk" || x.facts.AssetName == "Blueprint Ordering Desk") && pool.ContainsKey(x.facts.Id) && CatalogRules.IsVisible(x.facts)) == 3);
		List<string> viaUpgrade = all.Where((x) => pool.TryGetValue(x.facts.Id, out var how) && how == "upgrade").Select((x) => x.facts.AssetName).ToList();
		Console.WriteLine("INFO pool via upgrade only: " + string.Join(", ", viaUpgrade));
		foreach (string other in new[] { "Halloween", "Christmas" })
		{
			Dictionary<int, string> seasonal = CatalogRules.BlueprintPool(sources, new int[0], other);
			Dictionary<int, string> normalPool = CatalogRules.BlueprintPool(sources, new int[0], "Normal");
			List<string> added = appliances.Where((JsonElement a) => seasonal.ContainsKey(a.GetProperty("ID").GetInt32()) && !normalPool.ContainsKey(a.GetProperty("ID").GetInt32())).Select((JsonElement a) => a.GetProperty("asset").GetString()).ToList();
			Check("season " + other + " adds only its own items", added.Count > 0 && appliances.Where((JsonElement a) => added.Contains(a.GetProperty("asset").GetString())).All((JsonElement a) => a.GetProperty("Season").GetString() == other), string.Join(", ", added));
		}
		Check("all visible have an English name", all.Where((x) => CatalogRules.IsVisible(x.facts)).All((x) => x.facts.EnglishName.Trim().Length > 0));
		List<string> seasonalShown = appliances.Where((JsonElement a) => a.GetProperty("Season").GetString() != "Normal" || a.GetProperty("ShoppingTags").GetString().Contains("SpecialEvent")).Select((JsonElement a) => a.GetProperty("asset").GetString()).Where((string n) => all.Any((x) => x.facts.AssetName == n && CatalogRules.IsVisible(x.facts))).ToList();
		Check("seasonal / event decorations hidden", seasonalShown.Count == 0, string.Join(", ", seasonalShown));
		// In season they are in the pool, and still hidden as purely cosmetic.
		Dictionary<int, string> christmas = CatalogRules.BlueprintPool(sources, new int[0], "Christmas");
		List<string> christmasCosmetic = appliances.Where((JsonElement a) => a.GetProperty("Season").GetString() == "Christmas").Select((JsonElement a) => CatalogRules.HiddenReason(Facts(a, christmas.Keys)) ?? "visible").Distinct().ToList();
		Check("Christmas items in December: in pool, hidden as cosmetic", christmasCosmetic.SequenceEqual(new[] { "cosmetic" }), string.Join(",", christmasCosmetic));
		Check("no visible decoration without effect", all.Where((x) => CatalogRules.IsVisible(x.facts)).All((x) => !CatalogRules.IsPureCosmetic(x.facts)));
		List<JsonElement> decors = doc.RootElement.GetProperty("decors").EnumerateArray().ToList();
		List<JsonElement> shown = decors.Where((JsonElement d) => CatalogRules.IsDecorVisible(d.GetProperty("IsAvailable").GetBoolean(), true, true)).ToList();
		Check("decors shown (wallpaper + floor)", shown.Count == 47 && shown.Any((JsonElement d) => d.GetProperty("Type").GetString() == "Floor") && shown.Any((JsonElement d) => d.GetProperty("Type").GetString() == "Wallpaper"), shown.Count.ToString());
		List<string> untranslated = shown.Select((JsonElement d) => d.GetProperty("asset").GetString()).Where((string a) => !DecorNames.HasChinese(a)).ToList();
		Check("every decor has a Chinese name", untranslated.Count == 0, string.Join(", ", untranslated));
		Check("decor display names", DecorNames.Display("Floor - Tiles - Hex", isFloor: true, chinese: false) == "Floor: Tiles - Hex" && DecorNames.Display("Wallpaper - Damask", isFloor: false, chinese: true) == "墙纸：大马士革纹");
		List<string> noGerman = shown.Select((JsonElement d) => d.GetProperty("asset").GetString()).Where((string a) => !DecorNames.HasGerman(a)).ToList();
		Check("every decor has a German name (WP17)", noGerman.Count == 0, string.Join(", ", noGerman));
		Check("decor display names (German)", DecorNames.Display("Wallpaper - Damask", isFloor: false, TextLang.De) == "Tapete: Damast" && DecorNames.Display("Floor - Marble", isFloor: true, TextLang.De) == "Boden: Marmor"
			&& DecorNames.Display("Floor - Mod Thing", isFloor: true, TextLang.De) == "Boden: Mod Thing" && DecorNames.Display("Wallpaper - Damask", isFloor: false, TextLang.Zh) == DecorNames.Display("Wallpaper - Damask", isFloor: false, chinese: true));
		List<string> sameDe = shown.Select((JsonElement d) => d.GetProperty("asset").GetString()).Where((string a) => DecorNames.Short(a, TextLang.De) == DecorNames.EnglishShort(a)).ToList();
		Check("German decor names are translated (not the English short name)", sameDe.Count == 0, string.Join(", ", sameDe));
		Console.WriteLine(_fail == 0 ? "ALL PASS" : ("FAILURES: " + _fail));
		return _fail == 0 ? 0 : 1;
	}

	private static void Expect(List<(ApplianceFacts facts, string zh)> all, string asset, string key)
	{
		ApplianceFacts f = all.Select((x) => x.facts).FirstOrDefault((ApplianceFacts x) => x.AssetName == asset);
		string actual = (f == null) ? "missing" : (CatalogRules.HiddenReason(f) ?? CatalogRules.CategoryKey(CatalogRules.Classify(f, out var s), s));
		Check(asset + " -> " + key, actual == key, actual);
	}

	private static ApplianceFacts Facts(JsonElement a, ICollection<int> pool)
	{
		int id = a.GetProperty("ID").GetInt32();
		string en = a.GetProperty("en").GetProperty("Name").GetString() ?? "";
		ApplianceFacts f = new ApplianceFacts
		{
			Id = id,
			AssetName = a.GetProperty("asset").GetString(),
			EnglishName = en,
			RuntimeName = en.Length > 0 ? en : "Appliance",
			HasPrefab = a.GetProperty("HasPrefab").GetBoolean(),
			IsNonInteractive = a.GetProperty("IsNonInteractive").GetBoolean(),
			PreventSale = a.GetProperty("PreventSale").GetBoolean(),
			IsPlant = a.GetProperty("asset").GetString().StartsWith("Plant -"),
			InBlueprintPool = pool.Contains(id),
			ProcessCount = a.GetProperty("Processes").GetArrayLength(),
			HasEffectType = a.GetProperty("EffectType").ValueKind == JsonValueKind.String,
			ThemeRequired = a.GetProperty("ThemeRequired").GetString(),
			Layer = a.GetProperty("Layer").GetString()
		};
		foreach (string tag in a.GetProperty("ShoppingTags").GetString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			if (tag != "None")
			{
				f.ShoppingTags.Add(tag);
			}
		}
		foreach (JsonElement p in a.GetProperty("Properties").EnumerateArray())
		{
			string type = p.GetProperty("type").GetString();
			f.Properties.Add(type);
			if (type == "CGivesDecoration")
			{
				JsonElement data = p.GetProperty("data");
				JsonElement values = data.TryGetProperty("DecorationValues", out var v) ? v : data;
				foreach (JsonProperty value in values.EnumerateObject())
				{
					f.Decoration.Add(new KeyValuePair<string, int>(value.Name, value.Value.GetInt32()));
				}
			}
		}
		return f;
	}

	private static void LoadoutTests()
	{
		LoadoutList list = new LoadoutList();
		list.Add(5, 1);
		list.Add(5, 1);
		list.Add(-7, 3);
		list.Add(5, -1);
		Check("loadout: add / remove / order kept", list.Encode() == "5:1,-7:3" && list.Total == 4 && list.Distinct == 2, list.Encode());
		list.Add(5, -1);
		Check("loadout: count 0 removes the entry", list.Count(5) == 0 && list.Encode() == "-7:3", list.Encode());
		Check("loadout: per-blueprint limit", list.Set(9, 999) == LoadoutList.MaxPerEntry && list.Add(9, 1) == 0 && list.Total == 3 + LoadoutList.MaxPerEntry);
		LoadoutList full = new LoadoutList();
		for (int id = 1; id <= 10; id++)
		{
			full.Set(id, LoadoutList.MaxPerEntry);
		}
		Check("loadout: total limit", full.Total == LoadoutList.MaxTotal && full.Add(99, 1) == 0 && full.Count(99) == 0, full.Total.ToString());
		Check("loadout: text round trip", LoadoutList.Parse(list.Encode()).SameAs(list) && LoadoutList.Parse("x,3:2,:1,4:-1,0:5").Encode() == "3:2" && LoadoutList.Parse(null).Total == 0);
		Check("codec: loadout request count", ChannelCodec.TryDecodeRequest(ChannelCodec.Encode(new PickerRequest { Op = PickerRequest.OpLoadoutAdd, RequestId = "r", Id = 5, Count = -1 }), out var lr) && lr.Count == -1 && lr.Id == 5 && PickerRequest.IsLoadoutOp(lr.Op) && !PickerRequest.IsLoadoutOp("spawn"));
		Check("codec: loadout in result only when attached", ChannelCodec.TryDecodeResult(ChannelCodec.Encode(new PickerResult { HasLoadout = true, Loadout = "" }), out var empty) && empty.HasLoadout && empty.Loadout == ""
			&& ChannelCodec.TryDecodeResult(ChannelCodec.Encode(new PickerResult { HasLoadout = true, Loadout = "5:1,-7:3" }), out var lres) && lres.Loadout == "5:1,-7:3"
			&& ChannelCodec.TryDecodeResult(ChannelCodec.Encode(new PickerResult { RequestId = "x" }), out var plain) && !plain.HasLoadout);
	}

	private static void PlacementTests()
	{
		string Show(IEnumerable<((int x, int z) tile, Placement kind)> spots) => string.Join(" ", spots.Select((s) => s.tile.x + "," + s.tile.z + ":" + s.kind.ToString()[0]));
		// Post row in front of a door at x=5 (lane x=5,6 already left out by the game), sorted nearest first.
		List<(int x, int z)> post = new List<(int x, int z)> { (0, -2), (1, -2), (2, -2), (3, -2), (4, -2), (7, -2), (8, -2), (4, -2) };
		List<(int x, int z)> byDoor = PlacementPlanner.ByDistance(post, 5f, -1f);
		Check("placement: post tiles nearest to the door first, duplicates dropped", string.Join(" ", byDoor) == "(4, -2) (3, -2) (7, -2) (2, -2) (8, -2) (1, -2) (0, -2)", string.Join(" ", byDoor));
		HashSet<(int x, int z)> occupied = new HashSet<(int x, int z)> { (7, -2), (5, 1) };
		List<(int x, int z)> inside = new List<(int x, int z)> { (5, 1), (5, 2), (4, 1), (4, -2) };
		int insideBuilt = 0;
		int outsideBuilt = 0;
		PlacementPlanner planner = new PlacementPlanner((t) => !occupied.Contains(t))
			.Add(Placement.Door, () => byDoor)
			.Add(Placement.Inside, delegate
			{
				insideBuilt++;
				return inside;
			})
			.Add(Placement.Outside, delegate
			{
				outsideBuilt++;
				return PlacementPlanner.Around((5, -3), 1);
			});
		planner.Reserve((3, -2));
		List<((int x, int z) tile, Placement kind)> first = planner.Take(3);
		Check("placement: door tiles first, occupied and reserved skipped, inside not built yet", Show(first) == "4,-2:D 2,-2:D 8,-2:D" && insideBuilt == 0 && planner.StagesOpened == 1, Show(first));
		List<((int x, int z) tile, Placement kind)> more = planner.Take(4);
		Check("placement: door full -> inside, never a tile twice or an occupied one", Show(more) == "1,-2:D 0,-2:D 5,2:I 4,1:I" && insideBuilt == 1, Show(more));
		List<((int x, int z) tile, Placement kind)> overflow = planner.Take(3);
		Check("placement: everything full -> nearest outside tiles", Show(overflow) == "5,-3:O 5,-4:O 4,-3:O" && outsideBuilt == 1, Show(overflow));
		List<((int x, int z) tile, Placement kind)> all = first.Concat(more).Concat(overflow).ToList();
		Check("placement: 10 spawns on 10 distinct free tiles", all.Select((s) => s.tile).Distinct().Count() == 10 && !all.Any((s) => occupied.Contains(s.tile) || s.tile == (3, -2)));
		List<((int x, int z) tile, Placement kind)> rest = planner.Take(100);
		Check("placement: stops when nothing is left (no stacking)", rest.Count == 5 && !planner.TryNext(out _, out _), rest.Count.ToString());
		PlacementPlanner hq = new PlacementPlanner((t) => t != (0, 0)).Add(Placement.Player, () => PlacementPlanner.Around((0, 0), 1));
		List<((int x, int z) tile, Placement kind)> nearPlayer = hq.Take(3);
		Check("placement: no door -> around the player, occupied player tile skipped", Show(nearPlayer) == "0,-1:P -1,0:P 1,0:P", Show(nearPlayer));
		Check("placement: Around(r) covers the square, origin first", PlacementPlanner.Around((2, 3), 2).Count == 25 && PlacementPlanner.Around((2, 3), 2)[0] == (2, 3));
		PlacementPlanner broken = new PlacementPlanner(null).Add(Placement.Door, () => throw new InvalidOperationException("boom")).Add(Placement.Inside, () => null).Add(Placement.Outside, () => new[] { (9, 9) });
		Check("placement: a failing or empty stage is skipped", broken.TryNext(out var t9, out var k9) && t9 == (9, 9) && k9 == Placement.Outside);
		Check("placement: Key rounds like Mathf.RoundToInt", PlacementPlanner.Key(2.4f, -1.6f) == (2, -2) && PlacementPlanner.Key(-0.2f, 0.2f) == (0, 0));
		List<(Placement kind, int count)> summary = PlacementPlanner.Summarise(new[] { Placement.Door, Placement.Door, Placement.Inside, Placement.Door });
		Check("placement: one toast per kind (×N)", summary.Count == 2 && summary[0] == (Placement.Door, 3) && summary[1] == (Placement.Inside, 1), string.Join(" ", summary));
		Check("toast: full opacity at once (no fade-in)", ToastTiming.Alpha(0f) == 1f && ToastTiming.Alpha(0.01f) == 1f && ToastTiming.Alpha(ToastTiming.Lifetime - ToastTiming.Fade) == 1f);
		float mid = ToastTiming.Alpha(ToastTiming.Lifetime - ToastTiming.Fade / 2f);
		Check("toast: fades out at the end, gone after 3 s", mid > 0.4f && mid < 0.6f && ToastTiming.Alpha(3f) == 0f && ToastTiming.Expired(3f) && !ToastTiming.Expired(2.99f) && ToastTiming.Lifetime == 3f, mid.ToString());
		float y = -88f;
		for (int i = 0; i < 60; i++)
		{
			y = ToastTiming.Approach(y, -44f, 1f / 60f);
		}
		Check("toast: slides (scrolls) into its slot within a second", y == -44f && ToastTiming.Approach(-88f, -44f, 1f / 60f) > -88f && ToastTiming.Approach(-88f, -44f, 1f / 60f) < -44f, y.ToString());
		// Floor graph: a 5x3 room, entrance at (2,0) on the front wall, a wall between x=3 and x=4 except in row z=2.
		HashSet<(int x, int z)> room = new HashSet<(int x, int z)>();
		for (int x = 0; x < 5; x++)
		{
			for (int z = 0; z < 3; z++)
			{
				room.Add((x, z));
			}
		}
		HashSet<(int x, int z)> blocked = new HashSet<(int x, int z)>();
		bool Passable((int x, int z) t) => room.Contains(t) && !blocked.Contains(t);
		bool CanStep((int x, int z) from, (int x, int z) to) => !((from.x == 3 && to.x == 4 || from.x == 4 && to.x == 3) && from.z != 2);
		Check("floor: reachable from the entrance", FloorGraph.Reachable((2, 0), Passable, CanStep).Count == 15);
		Check("floor: entrance itself never taken", !FloorGraph.CanTake((2, 0), (2, 0), Passable, CanStep));
		Check("floor: an open tile can be taken", FloorGraph.CanTake((2, 0), (0, 0), Passable, CanStep));
		Check("floor: the only way into the side room is kept free", !FloorGraph.CanTake((2, 0), (4, 2), Passable, CanStep) && !FloorGraph.CanTake((2, 0), (3, 2), Passable, CanStep));
		blocked.Add((1, 0));
		blocked.Add((3, 0));
		Check("floor: never wall off the entrance", !FloorGraph.CanTake((2, 0), (2, 1), Passable, CanStep));
		blocked.Clear();
		blocked.Add((0, 1));
		Check("floor: never cut off a corner tile", !FloorGraph.CanTake((2, 0), (1, 0), Passable, CanStep) && FloorGraph.CanTake((2, 0), (1, 1), Passable, CanStep));
		Check("floor: unreachable tiles are not used", !FloorGraph.CanTake((2, 0), (9, 9), Passable, CanStep));
		// The planner with the graph: a full room never ends up walled off.
		PlacementPlanner roomPlanner = null;
		bool RoomPassable((int x, int z) t) => room.Contains(t) && (roomPlanner == null || !roomPlanner.IsTaken(t));
		roomPlanner = new PlacementPlanner((t) => FloorGraph.CanTake((2, 0), t, RoomPassable, CanStep)).Add(Placement.Inside, () => PlacementPlanner.ByDistance(room, 2f, 0f));
		List<((int x, int z) tile, Placement kind)> filled = roomPlanner.Take(20);
		HashSet<(int x, int z)> left = new HashSet<(int x, int z)>(room.Where((t) => !roomPlanner.IsTaken(t)));
		Check("floor: filling a room leaves every free tile reachable", filled.Count >= 8 && FloorGraph.Reachable((2, 0), RoomPassable, CanStep).SetEquals(left), filled.Count + " placed, " + left.Count + " free");
		// Access: a hob at (1,2) against the back wall (z=3 outside the room) with free sides (0,2) and (2,2).
		HashSet<(int x, int z)> appliances = new HashSet<(int x, int z)> { (1, 2) };
		bool AccessPassable((int x, int z) t) => room.Contains(t) && !appliances.Contains(t) && !blocked.Contains(t);
		blocked.Clear();
		Check("floor: a tile next to an appliance with another free side can be taken", !FloorGraph.CutsOffAccess((0, 2), appliances.Contains, AccessPassable, CanStep));
		blocked.Add((0, 2));
		blocked.Add((1, 1));
		Check("floor: never take an appliance's last free side", FloorGraph.CutsOffAccess((2, 2), appliances.Contains, AccessPassable, CanStep));
		Check("floor: tiles away from appliances are never 'access' tiles", !FloorGraph.CutsOffAccess((4, 0), appliances.Contains, AccessPassable, CanStep));
		// A chair (3,0) whose only other open side is behind the wall between x=3 and x=4 does not count through the wall.
		blocked.Clear();
		HashSet<(int x, int z)> chair = new HashSet<(int x, int z)> { (3, 0) };
		Check("floor: a free tile behind a wall is no free side (the chair's last side is kept)", FloorGraph.CutsOffAccess((2, 0), chair.Contains, (t) => room.Contains(t) && !chair.Contains(t) && t != (3, 1), CanStep));
		blocked.Clear();
		// The game's delivery area (IsSuitableEmptyTile): bounds plus two rows in front, nothing beyond.
		Check("placement: door lane = door column + the one beside it, 4 rows in front", PlacementPlanner.InDoorLane((5, 9), (5, 10)) && PlacementPlanner.InDoorLane((6, 6), (5, 10))
			&& !PlacementPlanner.InDoorLane((5, 5), (5, 10)) && !PlacementPlanner.InDoorLane((4, 9), (5, 10)) && !PlacementPlanner.InDoorLane((7, 9), (5, 10)) && !PlacementPlanner.InDoorLane((5, 10), (5, 10)));
		Check("placement: outdoor fallback stays in the delivery area", PlacementPlanner.InDeliveryBounds((0, -2), 0f, 0f, 10f, 8f) && PlacementPlanner.InDeliveryBounds((10, 8), 0f, 0f, 10f, 8f)
			&& !PlacementPlanner.InDeliveryBounds((0, -3), 0f, 0f, 10f, 8f) && !PlacementPlanner.InDeliveryBounds((-1, 0), 0f, 0f, 10f, 8f) && !PlacementPlanner.InDeliveryBounds((11, 0), 0f, 0f, 10f, 8f) && !PlacementPlanner.InDeliveryBounds((5, 9), 0f, 0f, 10f, 8f));
		// HQ: an L-shaped room, the player at (0,0); (1,1) is behind a wall (no step from (1,0) or (0,1)), (0,-1) is outside.
		HashSet<(int x, int z)> hqRoom = new HashSet<(int x, int z)> { (0, 0), (1, 0), (0, 1), (1, 1), (2, 1), (2, 0) };
		bool HqStep((int x, int z) a, (int x, int z) b) => !((a == (1, 0) && b == (1, 1)) || (a == (1, 1) && b == (1, 0)) || (a == (0, 1) && b == (1, 1)) || (a == (1, 1) && b == (0, 1)));
		bool HqPassable((int x, int z) t) => hqRoom.Contains(t);
		List<(int x, int z)> hqOrder = PlacementPlanner.Around((0, 0), 2).Where((t) => t == (0, 0) || FloorGraph.Reachable((0, 0), HqPassable, HqStep).Contains(t)).ToList();
		Check("placement: HQ never behind a wall or outside the building", hqOrder.Contains((1, 1)) && !hqOrder.Contains((0, -1)) && hqOrder[0] == (0, 0), string.Join(" ", hqOrder));
		Check("placement: HQ room tile behind a wall is reached only the long way", FloorGraph.Reachable((0, 0), (t) => hqRoom.Contains(t) && t != (2, 1), HqStep).Contains((1, 1)) == false);
		PickerResult notice = new PickerResult { HasNotice = true, NoticeId = -12345, NoticeCount = 4, NoticePlace = (int)Placement.Inside, NoticeSeq = 7, PlayerId = 42, Ok = true };
		Check("codec: spawn notice round trip (with the requesting player)", ChannelCodec.TryDecodeResult(ChannelCodec.Encode(notice), out var n) && n.HasNotice && n.NoticeId == -12345 && n.NoticeCount == 4 && n.NoticePlace == 1 && n.NoticeSeq == 7 && n.PlayerId == 42 && !n.HasLoadout);
		Check("placement: the 'letters inside' kind is its own value", (int)Placement.Indoors == 4 && Placement.Indoors != Placement.Inside);
		Check("codec: plain result has no notice", ChannelCodec.TryDecodeResult(ChannelCodec.Encode(new PickerResult { RequestId = "x" }), out var plainResult) && !plainResult.HasNotice);
		Check("codec: spawn count travels", ChannelCodec.TryDecodeRequest(ChannelCodec.Encode(new PickerRequest { Op = PickerRequest.OpSpawn, Count = 12 }), out var countRequest) && countRequest.Count == 12);
	}

	private static void PoolTests()
	{
		PoolSource Src(int id, bool shop = false, bool asUpgrade = false, string season = "Normal") => new PoolSource { Id = id, IsPurchasable = shop, IsPurchasableAsUpgrade = asUpgrade, Season = season };
		PoolSource a = Src(1, shop: true);
		a.Upgrades.Add(2);
		a.Enchantments.Add(3);
		PoolSource c = Src(3);
		c.GrantsBlueprints.Add(4);
		PoolSource e = Src(5);
		e.Upgrades.Add(9);
		List<PoolSource> data = new List<PoolSource> { a, Src(2), c, Src(4), e, Src(6, shop: true, season: "Halloween"), Src(7, asUpgrade: true), Src(8), Src(9) };
		Dictionary<int, string> normal = CatalogRules.BlueprintPool(data, new int[2] { 8, 12345 }, "Normal");
		string got = string.Join(",", normal.OrderBy((KeyValuePair<int, string> p) => p.Key).Select((KeyValuePair<int, string> p) => p.Key + ":" + p.Value));
		Check("pool: shop, upgrade, enchantment, grants; not orphan upgrades", got == "1:shop,2:upgrade,3:enchantment,4:granted,7:shop,8:granted", got);
		Check("pool: seasonal item only in its season", !normal.ContainsKey(6) && CatalogRules.BlueprintPool(data, null, "Halloween").ContainsKey(6));
		CardTests();
	}

	/// <summary>Cards only grant blueprints when a run can hand them out (reachable pack, sub-option, start card).</summary>
	private static void CardTests()
	{
		PoolSource Src(int id, bool shop = false, string season = "Normal") => new PoolSource { Id = id, IsPurchasable = shop, Season = season };
		// 1 shop item that adds pack 202 (only in Halloween), 2..7 grantable appliances.
		PoolSource halloweenShop = Src(1, shop: true, season: "Halloween");
		halloweenShop.AddsPacks.Add(202);
		List<PoolSource> appliances = new List<PoolSource> { halloweenShop, Src(2), Src(3), Src(4), Src(5), Src(6), Src(7) };
		CardSource Card(int id, int grants) { CardSource c = new CardSource { Id = id }; c.GrantsBlueprints.Add(grants); return c; }
		CardSource parent = Card(101, 3);
		parent.Options.Add(102);
		CardSource adder = Card(104, 6);
		adder.AddsPacks.Add(201);
		CardGraph graph = new CardGraph
		{
			Cards = { Card(100, 2), parent, Card(102, 4), Card(103, 5), adder, Card(105, 7), Card(106, 2) },
			Packs =
			{
				new PackSource { Id = 200, Cards = { 100, 101, 104 }, SubPacks = { 203 } },
				new PackSource { Id = 201, Cards = { 106 } },
				new PackSource { Id = 202, Cards = { 105 } },
				new PackSource { Id = 203, Cards = { } },
				new PackSource { Id = 204, Cards = { 103 } }
			},
			StartPacks = { 200 }
		};
		Dictionary<int, int> by = new Dictionary<int, int>();
		Dictionary<int, string> normal = CatalogRules.BlueprintPool(appliances, null, "Normal", graph, by);
		string got = string.Join(",", normal.OrderBy((KeyValuePair<int, string> p) => p.Key).Select((KeyValuePair<int, string> p) => p.Key + ":" + p.Value));
		Check("cards: pack card, sub-option and pack-adding card grant; unreachable pack does not", got == "2:granted,3:granted,4:granted,6:granted", got);
		Check("cards: grantedBy names the card", by.TryGetValue(3, out var c3) && c3 == 101 && by.TryGetValue(4, out var c4) && c4 == 102, string.Join(",", by.Select((KeyValuePair<int, int> p) => p.Key + "<-" + p.Value)));
		Dictionary<int, string> halloween = CatalogRules.BlueprintPool(appliances, null, "Halloween", graph);
		Check("cards: pack added by an in-season pool appliance counts", halloween.ContainsKey(7) && !normal.ContainsKey(7));
		graph.StartCards.Add(103);
		Check("cards: start card (setting StartingUnlock / heat) counts", CatalogRules.BlueprintPool(appliances, null, "Normal", graph).ContainsKey(5));
		Check("cards: no card graph -> cards ignored", !CatalogRules.BlueprintPool(appliances, null, "Normal").ContainsKey(2));
		ApplianceFacts hiddenPoolItem = new ApplianceFacts { Id = 1, AssetName = "X", EnglishName = "X", RuntimeName = "X", HasPrefab = false, InBlueprintPool = true };
		Check("pool item hidden as scenery is reported", CatalogRules.PoolItemHiddenReason(hiddenPoolItem) == "scenery");
	}

	private static void PureTests()
	{
		PickerRequest r = new PickerRequest
		{
			Op = "spawn",
			RequestId = "a|b=c%d%7C",
			PlayerId = -5,
			Id = int.MinValue,
			Paid = true,
			X = 1.1f,
			Y = -0f,
			Z = 1e-7f,
			Size = 3f,
			Refund = true
		};
		bool ok = ChannelCodec.TryDecodeRequest(ChannelCodec.Encode(r), out var b);
		Check("codec request round trip", ok && b.Op == r.Op && b.RequestId == r.RequestId && b.PlayerId == -5 && b.Id == int.MinValue && b.Paid && b.X == 1.1f && b.Z == 1e-7f && b.Size == 3f && b.Refund, ChannelCodec.Encode(r));
		Check("codec result round trip", ChannelCodec.TryDecodeResult(ChannelCodec.Encode(new PickerResult { RequestId = "x", Ok = true, Message = "50%|=" }), out var res) && res.Ok && res.Message == "50%|=");
		Check("codec rejects foreign text", !ChannelCodec.TryDecodeRequest("My Restaurant", out _) && !ChannelCodec.TryDecodeResult("ACH_SOMETHING", out _));
		Check("codec request is not a result", !ChannelCodec.TryDecodeResult(ChannelCodec.Encode(r), out _));
		Check("codec tolerates missing keys", ChannelCodec.TryDecodeRequest("apcn1|k=req|op=spawn", out var m) && m.Id == 0 && !m.Paid);
		Check("rich text: sprite to label", RichText.ToUiText("1x <sprite name=\"cook\">", chinese: true) == "1x [烹饪]", RichText.ToUiText("1x <sprite name=\"cook\">", chinese: true));
		Check("rich text: TMP tags removed, UI tags kept", RichText.ToUiText("<nobr><b>Hot</b></nobr> <align=center>x</align>", chinese: false) == "<b>Hot</b> x");
		Check("rich text: size tag kept", RichText.ToUiText("<size=12>a</size>", chinese: false) == "<size=12>a</size>");
		List<DetailRow> rows = new List<DetailRow>
		{
			DetailRow.Of(DetailKind.Title, "Hob"),
			DetailRow.Of(DetailKind.Description, "Cooks things!"),
			DetailRow.Of(DetailKind.Tag, "1x <sprite name=\"cook\">"),
			new DetailRow { Kind = DetailKind.Section, Title = "Calm", Body = "Double", Range = "<sprite name=\"range\"> Room" },
			DetailRow.Of(DetailKind.Price, "Price: 20")
		};
		string plain = RichText.Plain(RichText.Compose(rows, textMeshPro: false, chinese: false), chinese: false);
		Check("compose (UI text)", plain.Contains("Hob") && plain.Contains("• 1x [Cook]") && plain.Contains("[Range] Room") && plain.Contains("Price: 20"), plain.Replace("\n", " / "));
		Dictionary<int, string> dl = NameDisambiguator.Labels(new[]
		{
			new NameCandidate { Id = 1, Display = "托盘架", English = "Cookie Tray", Asset = "Cookie Tray" },
			new NameCandidate { Id = 2, Display = "托盘架", English = "Cupcake Tray", Asset = "Cupcake Tray" },
			new NameCandidate { Id = 3, Display = "锅", English = "Pot", Asset = "Pot" },
			new NameCandidate { Id = 4, Display = "Neon Sign", English = "Neon Sign", Asset = "Neon Sign" },
			new NameCandidate { Id = 5, Display = "Neon Sign", English = "Neon Sign", Asset = "Neon Sign - Coffee" },
			new NameCandidate { Id = 6, Display = "Rug", English = "Rug", Asset = "Rug" },
			new NameCandidate { Id = 7, Display = "Rug", English = "Rug", Asset = "Rug" },
			new NameCandidate { Id = 8, Display = "Ceiling Light", English = "Ceiling Light", Asset = "Affordable Roof Light", Series = "Affordable" },
			new NameCandidate { Id = 9, Display = "Ceiling Light", English = "Ceiling Light", Asset = "Formal Roof Light", Series = "Formal" }
		});
		Check("disambiguate: English qualifier (en UI)", dl[1] == "托盘架 (Cookie Tray)" && dl[2] == "托盘架 (Cupcake Tray)" && dl[3] == "锅", string.Join(" | ", dl.Values));
		Check("disambiguate: asset qualifier, plain when equal", dl[4] == "Neon Sign" && dl[5] == "Neon Sign (Neon Sign - Coffee)", dl[4] + " | " + dl[5]);
		Check("disambiguate: number as last resort", dl[6] == "Rug (1)" && dl[7] == "Rug (2)", dl[6] + " | " + dl[7]);
		Check("disambiguate: series before the asset name", dl[8] == "Ceiling Light (Affordable)" && dl[9] == "Ceiling Light (Formal)", dl[8] + " | " + dl[9]);
		Dictionary<int, string> zl = NameDisambiguator.Labels(new[]
		{
			new NameCandidate { Id = 1, Display = "吊灯", English = "Ceiling Light", Asset = "Affordable Roof Light", Series = "实惠" },
			new NameCandidate { Id = 2, Display = "吊灯", English = "Ceiling Light", Asset = "Formal Roof Light", Series = "庄重" },
			new NameCandidate { Id = 3, Display = "画作", English = "Painting", Asset = "Refined Painting 2", Series = "雅致" },
			new NameCandidate { Id = 4, Display = "画作", English = "Painting", Asset = "Refined Painting 1", Series = "雅致" },
			new NameCandidate { Id = 5, Display = "画作", English = "Painting", Asset = "Fancy Painting", Series = "独家美味" },
			new NameCandidate { Id = 6, Display = "托盘架", English = "Cookie Tray", Asset = "Cookie Tray", Local = NameDisambiguator.ChineseQualifier("Cookie Tray") },
			new NameCandidate { Id = 7, Display = "托盘架", English = "Tray Stand", Asset = "Tray Stand", Local = NameDisambiguator.ChineseQualifier("Tray Stand") },
			new NameCandidate { Id = 8, Display = "托盘架", English = "Doughnut Tray", Asset = "Doughnut  Tray", Local = NameDisambiguator.ChineseQualifier("Doughnut  Tray") },
			new NameCandidate { Id = 9, Display = "鱼", English = "Fish", Asset = "Fish" },
			new NameCandidate { Id = 10, Display = "鱼", English = "Fish", Asset = "Fish 2" }
		}, allowForeign: false);
		Check("disambiguate (zh UI): series in Chinese", zl[1] == "吊灯 (实惠)" && zl[2] == "吊灯 (庄重)", zl[1] + " | " + zl[2]);
		Check("disambiguate (zh UI): series + number, ordered by asset", zl[4] == "画作 (雅致 1)" && zl[3] == "画作 (雅致 2)" && zl[5] == "画作 (独家美味)", zl[3] + " | " + zl[4] + " | " + zl[5]);
		Check("disambiguate (zh UI): Chinese qualifier, plain for the namesake", zl[6] == "托盘架 (曲奇)" && zl[7] == "托盘架" && zl[8] == "托盘架 (甜甜圈)", zl[6] + " | " + zl[7] + " | " + zl[8]);
		Check("disambiguate (zh UI): never English, a number instead", zl[9] == "鱼 (1)" && zl[10] == "鱼 (2)", zl[9] + " | " + zl[10]);
		Dictionary<int, string> gl = NameDisambiguator.Labels(new[]
		{
			new NameCandidate { Id = 1, Display = "Tablett", English = "Cookie Tray", Asset = "Cookie Tray", Local = NameDisambiguator.Qualifier("Cookie Tray", TextLang.De) },
			new NameCandidate { Id = 2, Display = "Tablett", English = "Cupcake Tray", Asset = "Cupcake Tray", Local = NameDisambiguator.Qualifier("Cupcake Tray", TextLang.De) },
			new NameCandidate { Id = 3, Display = "Bild", English = "Painting", Asset = "Refined Painting 1", Series = "Edel" },
			new NameCandidate { Id = 4, Display = "Bild", English = "Painting", Asset = "Refined Painting 2", Series = "Edel" }
		}, allowForeign: false);
		Check("disambiguate (de UI): German qualifier, series + number, never English", gl[1] == "Tablett (Kekse)" && gl[2] == "Tablett (Cupcakes)" && gl[3] == "Bild (Edel 1)" && gl[4] == "Bild (Edel 2)", string.Join(" | ", gl.Values));
		Check("qualifier tables: German for every Chinese asset, none in English", new[] { "Big Cake Tin", "Brownie Tray", "Cookie Tray", "Cupcake Tray", "Doughnut Tray", "Tray Stand", "Meat", "Boned Meat", "Corn", "Strawberry", "Ghost Rolling Pin", "Ghost Scrubber", "Pot Stack", "Provider - Mixing Bowls" }
			.All(a => NameDisambiguator.Qualifier(a, TextLang.Zh) != null && NameDisambiguator.Qualifier(a, TextLang.De) != null && NameDisambiguator.Qualifier(a, TextLang.En) == null));
		Check("rich text: German sprite labels", RichText.ToUiText("1x <sprite name=\"cook\"> <sprite name=\"patience\">", TextLang.De) == "1x [Kochen] [Geduld]" && RichText.SpriteLabel("chop", TextLang.De) == "Schneiden" && RichText.SpriteLabel("unknownSprite", TextLang.De) == "unknownSprite",
			RichText.ToUiText("1x <sprite name=\"cook\"> <sprite name=\"patience\">", TextLang.De));
		string plainDe = RichText.Plain(RichText.Compose(rows, textMeshPro: false, TextLang.De), TextLang.De);
		Check("compose (UI text, German)", plainDe.Contains("• 1x [Kochen]") && plainDe.Contains("[Reichweite] Room"), plainDe.Replace("\n", " / "));
		string tmp = RichText.Compose(rows, textMeshPro: true, chinese: false);
		PoolTests();
		LoadoutTests();
		LoadoutModeTests();
		PlacementTests();
		StackPlacementTests();

		Check("compose (TMP keeps sprites)", tmp.Contains("<sprite name=\"cook\">"));
	}
}
