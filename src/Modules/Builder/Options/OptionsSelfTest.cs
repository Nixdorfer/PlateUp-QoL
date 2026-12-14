using System;
using System.Collections.Generic;
using System.Linq;
using RestaurantFreeBuild.Pointer;

namespace RestaurantFreeBuild.Options;

/// <summary>
/// Self-test of the paged options menu (run from the collision phase next to
/// options.menu-button-follows-game-language): the pages PreferenceSystem really holds match
/// <see cref="OptionLayout"/>, every page fits, every old option is registered exactly once,
/// stored values were kept, labels are short enough and page texts follow the game language.
/// </summary>
internal static class OptionsSelfTest
{
	/// <summary>Elements a page may hold (Back button not counted).</summary>
	public const int MaxElements = (int)OptionLayout.MaxRows - 1;

	public static void Run()
	{
		MenuReport r = PointerOptions.MenuStructure();
		if (r == null)
		{
			SelfTest.Check("options.pages.registered", ok: false, "PreferenceSystem not available");
			return;
		}
		bool originals = !string.IsNullOrEmpty(PointerOptions.CollisionOriginalsInfo?.Invoke(PointerL10n.Current));
		// Structure: top page + one list per page, each with the layout's items.
		int top = r.PageElements.TryGetValue("", out int t) ? t : -1;
		bool shape = r.PageElements.Count == OptionLayout.Pages.Length + 1 && top == OptionLayout.Elements(OptionLayout.Top, originals);
		string counts = string.Join(" ", r.PageElements.Select(kv => (kv.Key == "" ? "top" : kv.Key) + "=" + kv.Value));
		bool fitCount = true;
		foreach (OptionPage page in OptionLayout.Pages)
		{
			int expected = OptionLayout.Elements(page.Items, originals);
			shape &= r.PageElements.TryGetValue(page.Id, out int n) && n == expected;
			fitCount &= n <= MaxElements;
		}
		fitCount &= top <= MaxElements;
		SelfTest.Check("options.pages.structure-matches-layout", shape, counts + " originals=" + originals);
		SelfTest.Check("options.pages.element-count-fits", fitCount, counts + " max=" + MaxElements);
		// Page buttons on the top page, in the game language.
		List<string> expectedButtons = OptionLayout.Pages.Select(p => PointerL10n.T(p.ButtonKey)).ToList();
		SelfTest.Check("options.pages.top-page-buttons", r.PageButtons.SequenceEqual(expectedButtons), string.Join(" | ", r.PageButtons));
		// Every option (old ones, the camera centring per mode, the day flow) registered exactly once, on the layout's page.
		List<string> wrong = new List<string>();
		foreach (string key in OptionLayout.AllKeys())
		{
			OptionPage page = OptionLayout.Pages.FirstOrDefault(p => p.Items.Any(i => i.IsOption && i.Key == key));
			if (!r.KeyCounts.TryGetValue(key, out int n) || n != 1 || !r.KeyPage.TryGetValue(key, out string on) || on != page?.Id)
			{
				wrong.Add(key + "x" + n + "@" + (r.KeyPage.TryGetValue(key, out string at) ? at : "-"));
			}
		}
		foreach (string key in r.KeyCounts.Keys)
		{
			if (Array.IndexOf(OptionLayout.AllKeys(), key) < 0)
			{
				wrong.Add("unexpected " + key);
			}
		}
		SelfTest.Check("options.pages.every-option-once", wrong.Count == 0, wrong.Count == 0 ? r.KeyCounts.Count + " options" : string.Join(", ", wrong));
		// Stored values kept: what PreferenceSystem loaded equals its save file (same keys, same types).
		List<string> lost = new List<string>();
		foreach (string key in OptionLayout.LegacyKeys)
		{
			r.Current.TryGetValue(key, out string now);
			if (now == null)
			{
				lost.Add(key + "=unreadable");
			}
			else if (r.Saved != null && r.Saved.TryGetValue(key, out string saved) && !string.Equals(saved, now, StringComparison.OrdinalIgnoreCase))
			{
				lost.Add(key + " saved=" + saved + " now=" + now);
			}
		}
		if (r.Saved == null)
		{
			SelfTest.Line("INFO options: no PreferenceSystem save file yet (" + (r.SavedFile ?? "?") + ") - defaults in use" + (r.SavedError != null ? " error=" + r.SavedError : ""));
		}
		SelfTest.Check("options.pages.values-preserved", lost.Count == 0 && r.SavedError == null, (lost.Count == 0 ? string.Join(" ", r.Current.Select(kv => kv.Key + "=" + kv.Value)) : string.Join(", ", lost)) + (r.SavedError != null ? " error=" + r.SavedError : ""));
		// Every page fits and every label keeps the normal font, in all four languages.
		List<string> problems = new List<string>();
		foreach (PointerL10n.Lang lang in Enum.GetValues(typeof(PointerL10n.Lang)))
		{
			PointerL10n.Lang l = lang;
			string originalsText = PointerOptions.CollisionOriginalsInfo?.Invoke(l);
			foreach (string p in OptionLayout.Problems(key => key == "collOriginal" ? OptionLayout.OriginalsText(PointerL10n.T(key, l), originalsText) : PointerL10n.T(key, l), item => item.Kind == OptionKind.Arm ? Enumerable.Range(PointerMath.MinArm, PointerMath.MaxArm - PointerMath.MinArm + 1).Select(n => PointerL10n.Arm(n, l)) : item.Kind == OptionKind.Centre ? OptionLayout.CentreValueKeys.Select(k => PointerL10n.T(k, l)) : new[] { PointerL10n.T("on", l), PointerL10n.T("off", l) }, originalsShown: !string.IsNullOrEmpty(originalsText)))
			{
				problems.Add(l + ":" + p);
			}
		}
		SelfTest.Check("options.pages.fit-and-normal-font", problems.Count == 0, problems.Count == 0 ? "max rows " + OptionLayout.MaxRows + ", label " + OptionLayout.MaxLabelEm + " em, value " + OptionLayout.MaxValueEm + " em, info " + OptionLayout.MaxInfoLines + " lines of " + OptionLayout.MaxInfoLineEmLatin + " / " + OptionLayout.MaxInfoLineEm + " (CJK) em" : string.Join("; ", problems));
		// Page buttons and page headings follow the game language (zh / en), then back to the current one.
		PointerL10n.Lang current = PointerL10n.Current;
		bool follows = true;
		string seen = "";
		foreach (PointerL10n.Lang lang in new[] { PointerL10n.Lang.Chinese, PointerL10n.Lang.English })
		{
			PointerOptions.TestRelabel(lang);
			MenuReport rl = PointerOptions.MenuStructure();
			List<string> want = OptionLayout.Pages.Select(p => PointerL10n.T(p.ButtonKey, lang)).ToList();
			follows &= rl != null && rl.PageButtons.SequenceEqual(want) && PointerOptions.MenuText("centredInfo") == PointerL10n.T("centredInfo", lang);
			seen += lang + "=" + string.Join("|", rl?.PageButtons ?? new List<string>()) + " ";
		}
		PointerOptions.TestRelabel(current);
		SelfTest.Check("options.pages.buttons-follow-game-language", follows, seen);
		SelfTest.Check("options.pages.c-and-x-labels", PointerL10n.T("facing").Contains("C") && PointerL10n.T("centred").Contains("X"), PointerL10n.T("facing") + " / " + PointerL10n.T("centred"));
	}
}
