using System.Collections.Generic;
using System.IO;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Sushi.Geometry;
using PlateUpQoL.Sushi.Logic;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Sushi.Runtime;

/// <summary>
/// The running belt of this game instance (host in single player; WP16 copies it to clients over sushi.track / sushi.phase):
/// the applied track, its running layout (loops + phases) and the entity maps of the proxies / plates. Written by
/// <see cref="Ecs.SushiBuildSystem"/> and the editor's apply request; read by every sushi system and view.
/// </summary>
public static class SushiHost
{
	/// <summary>A host apply of the editor's draft (handled by the build system next frame, at night only).</summary>
	public sealed class ApplyRequest
	{
		public SushiTrack Track;

		/// <summary>Result: null = applied, else an L10n key (rule / coins / phase).</summary>
		public string Result;

		public bool Done;

		public SushiQuote Quote;

		/// <summary>Coins actually charged (negative = refunded); 0 when nothing was applied.</summary>
		public int Net;

		/// <summary>WP16: ordinary doors turned into hatches by this apply.</summary>
		public int DoorsConverted;

		/// <summary>WP16: called on the host when the request is done (a client's <c>sushi.apply</c> replies from here).</summary>
		public System.Action<ApplyRequest> OnDone;

		/// <summary>The track the draft was drawn on (the host's own editor): another apply since then = refused
		/// (<c>sushi.edit.conflict</c>), so nobody's belt is replaced unseen. Null = no check (self-tests; a client's request is
		/// checked by its hash on arrival).</summary>
		public SushiTrack Baseline;
	}

	public static SushiTrack Track { get; private set; } = new SushiTrack();

	public static SushiRunLayout Layout { get; private set; } = SushiRunLayout.Empty;

	/// <summary>Bumped whenever the applied track changes (views rebuild, the build system syncs entities).</summary>
	public static int Version { get; private set; }

	/// <summary>The belt editor is open (tile views hide, the preview shows the draft).</summary>
	public static bool EditorOpen;

	/// <summary>The editor wants a live site (the build system refreshes <see cref="Site"/> while true).</summary>
	public static bool SiteWanted;

	/// <summary>The live restaurant as the belt rules see it (own proxies ignored), or null before the first read.</summary>
	public static SushiSite Site;

	public static int SiteReads;

	public static int? Balance;

	public static bool InKitchen;

	public static bool IsDay;

	public static bool IsNight;

	public static ApplyRequest Pending;

	public static readonly Dictionary<SushiTile, Entity> Tiles = new Dictionary<SushiTile, Entity>();

	public static readonly HashSet<Entity> TileEntities = new HashSet<Entity>();

	public static readonly Dictionary<SushiSlotRef, Entity> Carriers = new Dictionary<SushiSlotRef, Entity>();

	/// <summary>Counters for the self-test / diagnostics.</summary>
	public static class Stats
	{
		public static int Builds;

		public static int Created;

		public static int Destroyed;

		public static int Pushed;

		public static int Grabbed;

		public static int Taken;

		public static int Placed;

		public static int GrabPoints;

		public static int Applies;

		public static int Saves;

		public static int Restores;
	}

	public static void Set(SushiTrack track)
	{
		Track = (track ?? new SushiTrack()).Clone();
		Layout = SushiRunLayout.Build(Track);
		Version++;
	}

	public static float SlowSpeed => SushiSettings.SlowSpeedValue;

	public static float FastMul => SushiSettings.FastMulValue;

	public static SushiPrices Prices => new SushiPrices { Slow = SushiSettings.PriceSlowValue, Fast = SushiSettings.PriceFastValue, RefundDowngrade = true, RefundRemoval = false };

	public static bool IsProxy(Entity e) => TileEntities.Contains(e);

	/// <summary>
	/// The belt is always paid for (design §H, U5: an upgrade pays the difference, a downgrade refunds it in full); the prices
	/// are the F1 sushi/price values (0 = free). Independent of the Builder's "charge for construction".
	/// </summary>
	public static bool ChargeCosts => true;

	public static void ClearMaps()
	{
		Tiles.Clear();
		TileEntities.Clear();
		Carriers.Clear();
	}
}

/// <summary>The belt side file on disk: …/PlateUpQoL/sushi/restaurant-&lt;seed&gt;.json (never inside the save; never deleted).</summary>
public static class SushiPersist
{
	/// <summary>Self-test override of the folder.</summary>
	public static string DirectoryOverride;

	public static string Directory => !string.IsNullOrEmpty(DirectoryOverride) ? DirectoryOverride : Path.Combine(Application.persistentDataPath, "PlateUpQoL", "sushi");

	public static string PathFor(string fingerprint) => Path.Combine(Directory, SushiSidecarFile.FileNameFor(fingerprint));

	public static SushiSidecarFile Read(string fingerprint)
	{
		string path = PathFor(fingerprint);
		if (!File.Exists(path))
		{
			return null;
		}
		SushiSidecarFile file = SushiSidecarFile.FromJson(File.ReadAllText(path));
		return file != null && file.Fingerprint == fingerprint ? file : null;
	}

	public static void Save(string fingerprint, int day, SushiTrack track, int? money)
	{
		SushiSidecarFile file = Read(fingerprint) ?? new SushiSidecarFile { Fingerprint = fingerprint };
		file.Put(day, track, money);
		System.IO.Directory.CreateDirectory(Directory);
		string path = PathFor(fingerprint);
		string temp = path + ".tmp";
		File.WriteAllText(temp, file.ToJson());
		if (File.Exists(path))
		{
			File.Delete(path);
		}
		File.Move(temp, path);
	}

	/// <summary>The track saved for exactly <paramref name="day"/> with one of these coin amounts, null when none.</summary>
	public static SushiTrack Load(string fingerprint, int day, params int?[] money)
	{
		return string.IsNullOrEmpty(fingerprint) ? null : Read(fingerprint)?.Pick(day, money);
	}
}
