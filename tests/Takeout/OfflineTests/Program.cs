using System;
using System.Globalization;
using PlateUpQoL.Takeout.Logic;

namespace TakeoutOfflineTests;

/// <summary>Runs <see cref="TakeoutRuleChecks" /> (the same checks the in-game self-test repeats on Mono) in two cultures.</summary>
public static class Program
{
	private static int _pass;

	private static int _fail;

	public static int Main()
	{
		foreach (string culture in new[] { "en-US", "de-DE" })
		{
			CultureInfo.CurrentCulture = new CultureInfo(culture);
			Console.WriteLine("== culture " + culture);
			int before = _pass + _fail;
			TakeoutRuleChecks.Run(delegate(string name, bool ok, string detail)
			{
				if (ok)
				{
					_pass++;
				}
				else
				{
					_fail++;
				}
				Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (ok || string.IsNullOrEmpty(detail) ? "" : " - " + detail));
			});
			int ran = _pass + _fail - before;
			if (ran != TakeoutRuleChecks.Count)
			{
				_fail++;
				Console.WriteLine("FAIL check-count - ran " + ran + ", TakeoutRuleChecks.Count says " + TakeoutRuleChecks.Count);
			}
		}
		Console.WriteLine("passed=" + _pass + " failed=" + _fail);
		return _fail == 0 ? 0 : 1;
	}
}
