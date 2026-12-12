using System;
using RestaurantFreeBuild.Softcore;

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
	private static void RuleTests()
	{
		Check("vanilla limit is 3", SoftcoreRules.LastRetryDay(false) == 3);
		for (int day = 0; day <= 3; day++)
		{
			Check("off: day " + day + " offers retry (vanilla early-day protection)", SoftcoreRules.OffersRetry(day, false));
		}
		foreach (int day in new[] { 4, 5, 10, 15, 16, 30, 1000 })
		{
			Check("off: day " + day + " is game over", !SoftcoreRules.OffersRetry(day, false));
			Check("on: day " + day + " offers retry", SoftcoreRules.OffersRetry(day, true));
		}
		Check("on: day int.MaxValue offers retry", SoftcoreRules.OffersRetry(int.MaxValue, true));
		Check("on: days 1-3 unchanged", SoftcoreRules.OffersRetry(1, true) && SoftcoreRules.OffersRetry(3, true));
		Check("default off", !SoftcoreRules.Default);
		Check("wire on/off", SoftcoreRules.Decode(SoftcoreRules.Encode(true)) == true && SoftcoreRules.Decode(SoftcoreRules.Encode(false)) == false);
		Check("wire rejects garbage", !SoftcoreRules.Decode("").HasValue && !SoftcoreRules.Decode(null).HasValue && !SoftcoreRules.Decode("ON").HasValue);
	}

	// Client mirror of the host-authoritative option.
	private static void MirrorTests()
	{
		SoftcoreMirror m = new SoftcoreMirror();
		Check("single player / host: nothing to do", m.Step(false, null, true, 0f).IsNone && !m.IsMirroring);
		Check("joined, host value unknown: wait", m.Step(true, null, false, 1f).IsNone && !m.IsMirroring);
		SoftcoreAction a = m.Step(true, true, false, 2f);
		Check("host on, local off: show host value", a.SetLocal == true && !a.Request.HasValue && m.IsMirroring);
		Check("mirrored: stable", m.Step(true, true, true, 3f).IsNone);
		a = m.Step(true, true, false, 4f);
		Check("player switches off: request to host", a.Request == false && !a.SetLocal.HasValue);
		Check("waiting for confirmation: host value does not flip it back", m.Step(true, true, false, 5f).IsNone);
		Check("host confirmed", m.Step(true, false, false, 6f).IsNone);
		Check("host switched on by someone else: follow", m.Step(true, true, false, 7f).SetLocal == true);
		a = m.Step(true, true, false, 8f);
		Check("request again", a.Request == false);
		Check("no confirmation within timeout: still waiting", m.Step(true, true, false, 8f + SoftcoreRules.RequestTimeout - 0.5f).IsNone);
		Check("no confirmation after timeout: host value wins", m.Step(true, true, false, 8f + SoftcoreRules.RequestTimeout + 0.5f).SetLocal == true);
		Check("host value goes stale: keep", m.Step(true, null, true, 20f).IsNone && m.IsMirroring);
		a = m.Step(false, null, true, 21f);
		Check("left the game: own value (off) restored", a.SetLocal == false && !m.IsMirroring);
		Check("after restore: nothing", m.Step(false, null, false, 22f).IsNone);

		SoftcoreMirror same = new SoftcoreMirror();
		Check("own value equals host: no write", same.Step(true, false, false, 0f).IsNone);
		Check("leave with same value: no write", same.Step(false, null, false, 1f).IsNone);

		SoftcoreMirror on = new SoftcoreMirror();
		on.Step(true, false, true, 0f);
		Check("own on, host off: restored to on after leaving", on.Step(false, null, false, 1f).SetLocal == true);
	}

	private static int Main()
	{
		RuleTests();
		MirrorTests();
		Console.WriteLine("DONE pass=" + Passed + " fail=" + Failed);
		return Failed == 0 ? 0 : 1;
	}
}
