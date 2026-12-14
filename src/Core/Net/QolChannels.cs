using System.Collections.Generic;

namespace PlateUpQoL.Core.Net;

/// <summary>
/// The one table of custom ViewType / channel ids of all modules. Each module's request channel is an entity with
/// <c>CRequiresView { Type = (ViewType)id }</c>; the ids are FNV-1a hashes of the keys, forced into a positive high range
/// (bit 30 set, bit 31 clear) so they cannot meet a vanilla ViewType. Plain C# (no game types): linked into the offline tests.
/// </summary>
public static class QolChannels
{
	public const string PickerKey = "PlateUpQoL.Picker.Channel.v1";

	public const string CardsKey = "PlateUpQoL.Cards.Channel.v1";

	/// <summary>Core channel: settings sync (cfg.*), see Core/Settings/Net/CoreChannel.</summary>
	public const string CoreKey = "PlateUpQoL.Core.Channel.v1";

	/// <summary>Core request / push channel of every module (QolNet, batch 3 WP01; was Builder's NetChannel "PlateUpQoL.Builder.Channel.v1").</summary>
	public const string NetKey = "PlateUpQoL.Core.Net.v1";

	/// <summary>Module id of <see cref="NetKey"/> in <see cref="All"/> (Core: never switched off; handlers are gated per module).</summary>
	public const string NetModule = "core.net";

	public static readonly int Picker = StableId(PickerKey);

	public static readonly int Cards = StableId(CardsKey);

	public static readonly int Core = StableId(CoreKey);

	public static readonly int Net = StableId(NetKey);

	/// <summary>Every custom view id of the mod: (module id, channel key, view id). Ids must be distinct.</summary>
	public static readonly IReadOnlyList<(string Module, string Key, int Id)> All = new (string, string, int)[4]
	{
		(NetModule, NetKey, Net),
		(ModuleIds.Picker, PickerKey, Picker),
		(ModuleIds.Cards, CardsKey, Cards),
		("core", CoreKey, Core)
	};

	public static int StableId(string s)
	{
		return (int)((Fnv1a(s) & 0x3FFFFFFFu) | 0x40000000u);
	}

	/// <summary>32-bit FNV-1a over the UTF-16 code units.</summary>
	public static uint Fnv1a(string s)
	{
		unchecked
		{
			uint h = 2166136261u;
			foreach (char c in s ?? "")
			{
				h ^= c;
				h *= 16777619u;
			}
			return h;
		}
	}

	/// <summary>True when <paramref name="id" /> is one of this mod's channel views.</summary>
	public static bool IsOurs(int id)
	{
		foreach ((string, string, int Id) entry in All)
		{
			if (entry.Id == id)
			{
				return true;
			}
		}
		return false;
	}
}
