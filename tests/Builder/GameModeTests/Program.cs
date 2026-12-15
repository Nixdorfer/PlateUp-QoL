using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using PlateUpQoL.Builder.GameMode;

/// <summary>Offline tests of GameModeRules (design C3: vanilla / softcore / long run, penalty, migration).</summary>
internal static class Program
{
	private static int Failed;

	private static int Passed;

	private static void Check(string name, bool ok)
	{
		if (ok)
		{
			Passed++;
		}
		else
		{
			Failed++;
		}
		Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
	}

	// Vanilla CheckGameOverFromLife.RescuedByDay: SDay.Day <= 3 offers the retry.
	private static void RetryTests()
	{
		Check("vanilla limit is 3", GameModeRules.LastRetryDay(GameModeKind.Vanilla) == 3 && GameModeRules.VanillaLastRetryDay == 3);
		for (int day = 1; day <= 3; day++)
		{
			Check("vanilla: day " + day + " offers retry (vanilla early-day protection)", GameModeRules.OffersRetry(day, GameModeKind.Vanilla));
			Check("softcore: day " + day + " offers retry", GameModeRules.OffersRetry(day, GameModeKind.Softcore));
		}
		foreach (int day in new[] { 4, 5, 15, 30, 100 })
		{
			Check("vanilla: day " + day + " is game over", !GameModeRules.OffersRetry(day, GameModeKind.Vanilla));
			Check("softcore: day " + day + " offers retry", GameModeRules.OffersRetry(day, GameModeKind.Softcore));
			Check("long run: day " + day + " never asks (lives are kept)", !GameModeRules.OffersRetry(day, GameModeKind.LongRun));
		}
		Check("softcore: day int.MaxValue offers retry", GameModeRules.OffersRetry(int.MaxValue, GameModeKind.Softcore) && GameModeRules.LastRetryDay(GameModeKind.Softcore) == int.MaxValue);
		Check("long run keeps the vanilla constant in RescuedByDay", GameModeRules.LastRetryDay(GameModeKind.LongRun) == 3);
		Check("keeps lives: long run only", GameModeRules.KeepsLives(GameModeKind.LongRun) && !GameModeRules.KeepsLives(GameModeKind.Vanilla) && !GameModeRules.KeepsLives(GameModeKind.Softcore));
		Check("mod popup text: softcore only", GameModeRules.ModPopupText(GameModeKind.Softcore) && !GameModeRules.ModPopupText(GameModeKind.Vanilla) && !GameModeRules.ModPopupText(GameModeKind.LongRun));
	}

	private static void IdTests()
	{
		Check("ids in F1 order", string.Join(",", GameModeRules.Ids) == "vanilla,softcore,longrun" && GameModeRules.DefaultId == "vanilla");
		foreach (GameModeKind m in new[] { GameModeKind.Vanilla, GameModeKind.Softcore, GameModeKind.LongRun })
		{
			Check("id round trip " + m, GameModeRules.Parse(GameModeRules.Id(m)) == m);
		}
		Check("unknown / null / wrong case -> vanilla", GameModeRules.Parse(null) == GameModeKind.Vanilla && GameModeRules.Parse("") == GameModeKind.Vanilla && GameModeRules.Parse("LongRun") == GameModeKind.Vanilla && GameModeRules.Parse("hardcore") == GameModeKind.Vanilla);
		Check("setting keys", GameModeRules.SettingKey == "builder.gameMode" && GameModeRules.PenaltyKey == "builder.gameMode.longRunPenalty" && GameModeRules.OldSoftcoreKey == "builder.softcore.enabled");
		Check("penalty range 0-10 step 0.25 default 0", GameModeRules.PenaltyMin == 0f && GameModeRules.PenaltyMax == 10f && GameModeRules.PenaltyStep == 0.25f && GameModeRules.PenaltyDefault == 0f);
	}

	private static void PenaltyTests()
	{
		Check("penalty k=0 -> 0", GameModeRules.Penalty(100, 0f) == 0);
		Check("penalty base 0 / negative -> 0", GameModeRules.Penalty(0, 3f) == 0 && GameModeRules.Penalty(-5, 3f) == 0);
		Check("penalty k=1 = base", GameModeRules.Penalty(17, 1f) == 17);
		Check("penalty ceil: 7 x 0.25 = 1.75 -> 2", GameModeRules.Penalty(7, 0.25f) == 2);
		Check("penalty ceil: 10 x 1.25 = 12.5 -> 13", GameModeRules.Penalty(10, 1.25f) == 13);
		Check("penalty exact: 8 x 0.25 = 2 (no float overshoot to 3)", GameModeRules.Penalty(8, 0.25f) == 2);
		Check("penalty exact: 12 x 1.5 = 18", GameModeRules.Penalty(12, 1.5f) == 18);
		Check("penalty k=10 (max)", GameModeRules.Penalty(13, 10f) == 130);
		Check("penalty k above max clamped to 10", GameModeRules.Penalty(13, 25f) == 130);
		Check("penalty k negative / NaN -> 0", GameModeRules.Penalty(13, -1f) == 0 && GameModeRules.Penalty(13, float.NaN) == 0);
		Check("penalty k snapped to 0.25 grid (0.3 -> 0.25)", GameModeRules.ClampFactor(0.3f) == 0.25f && GameModeRules.ClampFactor(0.375f) == 0.5f && GameModeRules.ClampFactor(9.99f) == 10f);
		Check("penalty huge base saturates", GameModeRules.Penalty(int.MaxValue, 10f) == int.MaxValue);
		Check("pay: enough money", GameModeRules.Pay(100, 30, out int c1) == 70 && c1 == 30);
		Check("pay: floor 0 (Q5)", GameModeRules.Pay(20, 30, out int c2) == 0 && c2 == 20);
		Check("pay: already 0", GameModeRules.Pay(0, 30, out int c3) == 0 && c3 == 0);
		Check("pay: negative money untouched", GameModeRules.Pay(-5, 30, out int c4) == -5 && c4 == 0);
		Check("pay: penalty 0", GameModeRules.Pay(40, 0, out int c5) == 40 && c5 == 0);
	}

	private static void BaseTests()
	{
		Check("meal base = sum of every requested reward (served or not)", GameModeRules.MealBase(new[] { 5, 8, 3 }) == 16);
		Check("meal base ignores negative / zero", GameModeRules.MealBase(new[] { 5, -2, 0 }) == 5);
		Check("meal base empty / null = 0", GameModeRules.MealBase(new int[0]) == 0 && GameModeRules.MealBase(null) == 0);
		Check("meal base saturates", GameModeRules.MealBase(new[] { int.MaxValue, int.MaxValue }) == int.MaxValue);
		Check("unordered: members x average main", GameModeRules.UnorderedBase(3, new List<int> { 6, 10 }) == 24);
		Check("unordered: rounded half up (2 x 7.25 = 14.5 -> 15)", GameModeRules.UnorderedBase(2, new List<int> { 7, 7, 7, 8 }) == 15);
		Check("unordered: no main dish -> 0", GameModeRules.UnorderedBase(4, new List<int>()) == 0 && GameModeRules.UnorderedBase(4, null) == 0);
		Check("unordered: no members -> 0", GameModeRules.UnorderedBase(0, new List<int> { 10 }) == 0);
		Check("long run example: 4 guests, meal 4 x 10 + 2 sides x 3, k 1.5 -> 69", GameModeRules.Penalty(GameModeRules.MealBase(new[] { 10, 10, 10, 10, 3, 3 }), 1.5f) == 69);
	}

	private static void MigrationTests()
	{
		Check("migrate softcore on -> softcore", (string)GameModeRules.MigrateOldSoftcore(true) == "softcore");
		Check("migrate softcore off -> nothing (default vanilla)", GameModeRules.MigrateOldSoftcore(false) == null);
		Check("migrate garbage -> nothing", GameModeRules.MigrateOldSoftcore("on") == null && GameModeRules.MigrateOldSoftcore(null) == null && GameModeRules.MigrateOldSoftcore(1L) == null);
	}

	private static void ProviderTests()
	{
		GameModeRules.CurrentProvider = null;
		GameModeRules.PenaltyFactorProvider = null;
		Check("not wired -> vanilla, factor 0", GameModeRules.Current == GameModeKind.Vanilla && GameModeRules.CurrentPenaltyFactor == 0f);
		GameModeRules.CurrentProvider = () => GameModeKind.LongRun;
		GameModeRules.PenaltyFactorProvider = () => 2.5f;
		Check("long run wired: factor live", GameModeRules.Current == GameModeKind.LongRun && GameModeRules.CurrentPenaltyFactor == 2.5f);
		GameModeRules.CurrentProvider = () => GameModeKind.Softcore;
		Check("factor 0 outside long run", GameModeRules.CurrentPenaltyFactor == 0f);
		GameModeRules.CurrentProvider = () => throw new InvalidOperationException("boom");
		Check("throwing provider -> vanilla", GameModeRules.Current == GameModeKind.Vanilla && GameModeRules.CurrentPenaltyFactor == 0f);
		GameModeRules.CurrentProvider = () => GameModeKind.LongRun;
		GameModeRules.PenaltyFactorProvider = () => 99f;
		Check("factor clamped", GameModeRules.CurrentPenaltyFactor == 10f);
		GameModeRules.CurrentProvider = null;
		GameModeRules.PenaltyFactorProvider = null;
	}

	private static int Main(string[] args)
	{
		foreach (string culture in new[] { "en-US", "de-DE" })
		{
			Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(culture);
			Console.WriteLine("-- culture " + culture);
			RetryTests();
			IdTests();
			PenaltyTests();
			BaseTests();
			MigrationTests();
			ProviderTests();
		}
		Console.WriteLine("DONE pass=" + Passed + " fail=" + Failed);
		return Failed == 0 ? 0 : 1;
	}
}
