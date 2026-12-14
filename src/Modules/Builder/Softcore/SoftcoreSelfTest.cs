using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Kitchen;
using RestaurantFreeBuild.Options;
using RestaurantFreeBuild.Pointer;
using TMPro;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RestaurantFreeBuild.Softcore;

/// <summary>
/// Softcore part of the FreeBuild self-test (results in <see cref="SelfTest"/>'s result.txt).
/// <see cref="PureChecks"/> runs in every self-test. The in-game phase runs only with
/// <c>--freebuild-softcore-selftest</c> (add <c>--freebuild-selftest-startrun</c> to start a fresh
/// run automatically) because it ENDS THE RUN: host / single player, restaurant at night.
/// 1) softcore off, real early day: a loss offers vanilla's retry (vanilla text); accepting reloads the night.
/// 2) softcore on, day 5: a loss offers the same retry with the mod's text; accepting reloads the night of day 4.
/// 3) softcore off, day 5: a loss is a normal game over.
/// </summary>
public sealed class SoftcoreSelfTest
{
	public const string Argument = "--freebuild-softcore-selftest";

	private const float WaitForGameSeconds = 3600f;

	private static void Check(string name, bool ok, string detail = "") => SelfTest.Check("softcore." + name, ok, detail);

	public static void PureChecks()
	{
		Check("rules.vanilla-limit", SoftcoreRules.LastRetryDay(false) == 3 && SoftcoreRules.OffersRetry(1, false) && SoftcoreRules.OffersRetry(3, false) && !SoftcoreRules.OffersRetry(4, false) && !SoftcoreRules.OffersRetry(15, false));
		Check("rules.softcore-every-day", SoftcoreRules.OffersRetry(4, true) && SoftcoreRules.OffersRetry(15, true) && SoftcoreRules.OffersRetry(100000, true));
		Check("rules.wire", SoftcoreRules.Decode(SoftcoreRules.Encode(true)) == true && SoftcoreRules.Decode(SoftcoreRules.Encode(false)) == false && !SoftcoreRules.Decode("x").HasValue);
		SoftcoreMirror m = new SoftcoreMirror();
		bool mirror = m.Step(remoteGame: true, host: true, local: false, now: 0f).SetLocal == true
			&& m.Step(true, true, true, 1f).IsNone
			&& m.Step(true, true, false, 2f).Request == false
			&& m.Step(true, true, false, 3f).IsNone
			&& m.Step(true, false, false, 4f).IsNone
			&& m.Step(false, null, false, 5f).IsNone
			&& m.Step(false, null, false, 5f + SoftcoreRules.LeaveGrace + 0.1f) is { SetLocal: null, ClearOwn: true }
			&& !m.IsMirroring;
		SoftcoreMirror r = new SoftcoreMirror();
		mirror &= r.Step(true, true, false, 0f).SetLocal == true && r.Step(false, null, true, 1f).IsNone && r.Step(false, null, true, 1f + SoftcoreRules.LeaveGrace + 0.1f).SetLocal == false;
		Check("mirror.host-wins-request-restore", mirror);
		bool registeredDefault = PointerOptions.RegisteredDefault(SoftcoreRules.Key);
		Check("default-off", !SoftcoreRules.Default && !registeredDefault, "registered default=" + registeredDefault + " current=" + SoftcoreMode.LocalOption);
		SoftcoreMirror g = new SoftcoreMirror();
		bool grace = g.Step(true, true, false, 0f).SaveOwn == false
			&& g.Step(false, null, true, 1f).IsNone
			&& g.Step(true, true, true, 2f).IsNone
			&& g.Step(false, null, true, 3f).IsNone
			&& g.Step(false, null, true, 3f + SoftcoreRules.LeaveGrace + 0.1f) is { SetLocal: false, ClearOwn: true }
			&& SoftcoreRules.StartupRestore("off", local: true) == false && !SoftcoreRules.StartupRestore("on", local: true).HasValue && !SoftcoreRules.StartupRestore("", local: true).HasValue;
		Check("mirror.scene-change-grace-backup", grace);
		Check("patch-applied", SoftcoreMode.PatchSites == 1, "patched comparisons=" + SoftcoreMode.PatchSites);
		bool l10n = true;
		foreach (PointerL10n.Lang lang in Enum.GetValues(typeof(PointerL10n.Lang)))
		{
			foreach (string key in new string[4] { "softcore", "softcoreInfo", "softcoreRetryTitle", "softcoreRetryBody" })
			{
				l10n &= PointerL10n.Has(key) && !string.IsNullOrEmpty(PointerL10n.T(key, lang)) && PointerL10n.T(key, lang) != key;
			}
		}
		Check("l10n", l10n, "current=" + PointerL10n.Current + " label=" + PointerL10n.Toggle("softcore", value: true, PointerL10n.Current));
		bool noDays = true;
		foreach (PointerL10n.Lang lang in Enum.GetValues(typeof(PointerL10n.Lang)))
		{
			KitchenData.PopupDetails mod = RetryPopupText.ModText(lang);
			noDays &= !(mod.Title + mod.Description).Any(char.IsDigit);
		}
		Check("popup-text.no-day-numbers", noDays, "zh=" + RetryPopupText.ModText(PointerL10n.Lang.Chinese).Title);
		RetryPopupText.Update(SoftcoreMode.PopupSoftcore);
		Check("popup-text.hook", RetryPopupText.Working, "vanilla title=" + (RetryPopupText.VanillaText?.Title ?? "<none>"));
	}

	public IEnumerator Run()
	{
		SelfTest.Line("PHASE softcore (WARNING: ends the loaded run)");
		SelfTest.Line("INFO waiting for: host/single player, restaurant at night, not practice mode");
		float deadline = Time.realtimeSinceStartup + WaitForGameSeconds;
		while (!ReadyAtNight() && Time.realtimeSinceStartup < deadline)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		if (!ReadyAtNight())
		{
			Check("game-state-ready", ok: false, "timed out waiting for a restaurant at night on the host");
			yield break;
		}
		yield return new WaitForSecondsRealtime(3f);
		Check("game-state-ready", ok: true, "day=" + Day() + " lives=" + Lives());
		try
		{
			// 1) vanilla control: softcore off, the real (early) day.
			SoftcoreMode.TestOverride = false;
			yield return ClosePopups();
			int night = Day();
			if (night <= 2)
			{
				yield return StartDay();
				if (Has<SIsDayTime>() && Day() <= SoftcoreRules.VanillaLastRetryDay)
				{
					yield return Lose();
					Check("off.early-day-offers-retry", RetryOffered() && !Has<SGameOver>(), "day=" + Day());
					yield return CheckPopupText(softcore: false, "off.early-day-popup-vanilla-text");
					yield return AcceptRetry(night, "off-early");
				}
				else
				{
					Check("off.early-day-started", ok: false, "day=" + Day() + " " + StartWarnings());
				}
			}
			else
			{
				SelfTest.Line("INFO skipped vanilla early-day control (night of day " + night + ")");
			}
			// 2) softcore on, day 5.
			SoftcoreMode.TestOverride = true;
			yield return ClosePopups();
			SetDay(4);
			yield return StartDay();
			Check("on.day5-started", Has<SIsDayTime>() && Day() == 5, "day=" + Day() + " " + StartWarnings());
			if (Has<SIsDayTime>() && Day() >= 4)
			{
				// Shown in Chinese (switched like the options menu does) to check the CJK glyphs too.
				KitchenData.Locale previous = KitchenData.Localisation.CurrentLocale;
				SetLocale(KitchenData.Locale.ChineseSimplified);
				yield return new WaitForSecondsRealtime(1f);
				try
				{
					yield return Lose();
					Check("on.day5-loss-offers-retry", RetryOffered() && !Has<SGameOver>(), "day=" + Day() + " gameOver=" + Has<SGameOver>());
					Check("on.lives-refilled", Lives() > 0, "lives=" + Lives());
					yield return CheckPopupText(softcore: true, "on.popup-mod-text");
					Check("on.popup-zh", PointerL10n.Current == PointerL10n.Lang.Chinese && PopupTexts().Contains(RetryPopupText.ModText(PointerL10n.Lang.Chinese).Title), "lang=" + PointerL10n.Current);
					Check("on.popup-zh-glyphs", AllGlyphsPresent(out string glyphs), glyphs);
					yield return SelfTest.Shot("softcore-01-retry-popup");
				}
				finally
				{
					SetLocale(previous);
				}
				yield return AcceptRetry(4, "on-day5");
				yield return SelfTest.Shot("softcore-02-restarted");
			}
			// 3) softcore off, day 5: vanilla game over.
			if (ReadyAtNight())
			{
				SoftcoreMode.TestOverride = false;
				yield return ClosePopups();
				SetDay(4);
				yield return StartDay();
				if (Has<SIsDayTime>() && Day() >= 4)
				{
					yield return Lose();
					// Vanilla leaves the restaurant right after the game over ("Restaurant Over" = scene Postgame) (the world is gone ~1 s later),
					// so the check uses what Lose() saw while waiting.
					Check("off.day5-loss-game-over", SawGameOver && !SawRetry, "day=" + Day() + " sawGameOver=" + SawGameOver + " sawRetry=" + SawRetry + " scene=" + GameInfo.CurrentScene);
					yield return SelfTest.Shot("softcore-03-game-over");
					float until = Time.realtimeSinceStartup + 90f;
					while (GameInfo.CurrentScene != SceneType.Postgame && GameInfo.CurrentScene != SceneType.Franchise && Time.realtimeSinceStartup < until)
					{
						yield return new WaitForSecondsRealtime(1f);
					}
					yield return new WaitForSecondsRealtime(3f);
					Check("off.day5-run-ended-postgame", (GameInfo.CurrentScene == SceneType.Postgame || GameInfo.CurrentScene == SceneType.Franchise) && !RetryOffered(), "scene=" + GameInfo.CurrentScene);
					yield return SelfTest.Shot("softcore-04-restaurant-over");
				}
				else
				{
					Check("off.day5-started", ok: false, "day=" + Day() + " " + StartWarnings());
				}
			}
			else
			{
				Check("off.day5-ready", ok: false, "not back at night after the restart");
			}
		}
		finally
		{
			SoftcoreMode.TestOverride = null;
		}
	}

	private static World GameWorld => PointerNet.GameWorld;

	/// <summary>Texts shown by the open choice popups (the retry popup's title, description and cancel button).</summary>
	private static List<string> PopupTexts()
	{
		List<string> texts = new List<string>();
		try
		{
			foreach (GenericChoiceView view in UnityEngine.Object.FindObjectsOfType<GenericChoiceView>())
			{
				foreach (TMP_Text t in view.GetComponentsInChildren<TMP_Text>(includeInactive: false))
				{
					if (!string.IsNullOrEmpty(t.text))
					{
						texts.Add(t.text);
					}
				}
			}
		}
		catch (Exception ex)
		{
			SelfTest.Line("INFO reading popup texts failed: " + ex.Message);
		}
		return texts;
	}

	/// <summary>Game language switch the way the options menu applies it (locale + game data re-localised).</summary>
	private static void SetLocale(KitchenData.Locale locale)
	{
		try
		{
			KitchenData.Localisation.CurrentLocale = locale;
			KitchenData.GameData.Main?.ReLocalise(locale);
			SelfTest.Line("INFO game language -> " + locale + " (mod language " + PointerL10n.Current + ")");
		}
		catch (Exception ex)
		{
			SelfTest.Line("INFO language switch failed: " + ex.Message);
		}
	}

	/// <summary>Every visible character of the open popups exists in its TMP font or a fallback (no tofu boxes).</summary>
	private static bool AllGlyphsPresent(out string detail)
	{
		List<string> missing = new List<string>();
		int texts = 0;
		try
		{
			foreach (GenericChoiceView view in UnityEngine.Object.FindObjectsOfType<GenericChoiceView>())
			{
				foreach (TMP_Text t in view.GetComponentsInChildren<TMP_Text>(includeInactive: false))
				{
					if (string.IsNullOrEmpty(t.text) || t.font == null)
					{
						continue;
					}
					texts++;
					string visible = new string(t.text.Where(c => !char.IsWhiteSpace(c) && !char.IsControl(c)).ToArray());
					if (!t.font.HasCharacters(visible, out uint[] absent, searchFallbacks: true, tryAddCharacter: true) && absent != null)
					{
						missing.Add(t.font.name + ":" + string.Join("", absent.Select(u => ((char)u).ToString())));
					}
				}
			}
		}
		catch (Exception ex)
		{
			missing.Add("error " + ex.Message);
		}
		detail = "texts=" + texts + " missing=[" + string.Join(" | ", missing) + "]";
		return texts > 0 && missing.Count == 0;
	}

	/// <summary>Softcore on: the retry popup shows exactly the mod's title and description; off: vanilla's.</summary>
	private static IEnumerator CheckPopupText(bool softcore, string name)
	{
		KitchenData.PopupDetails mod = RetryPopupText.ModText(PointerL10n.Current);
		KitchenData.PopupDetails? vanilla = RetryPopupText.VanillaText;
		List<string> texts = PopupTexts();
		float until = Time.realtimeSinceStartup + 8f;
		while (texts.Count == 0 && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(0.25f);
			texts = PopupTexts();
		}
		bool ok = softcore
			? texts.Contains(mod.Title) && texts.Contains(mod.Description) && (!vanilla.HasValue || !texts.Contains(vanilla.Value.Title))
			: vanilla.HasValue && texts.Contains(vanilla.Value.Title) && !texts.Contains(mod.Title) && !texts.Contains(mod.Description);
		Check(name, ok, "popupSoftcore=" + SoftcoreMode.PopupSoftcore + " texts=[" + string.Join(" | ", texts.Select(t => t.Replace("\n", " "))) + "]");
	}

	private static bool ReadyAtNight()
	{
		try
		{
			return NetChannel.IsAuthority && GameInfo.CurrentScene == SceneType.Kitchen && GameWorld != null && Has<SIsNightTime>() && !Has<SIsDayTime>() && !Has<SGameOver>() && !Has<SPracticeMode>() && Count<SDay>() == 1 && Count<SKitchenStatus>() == 1;
		}
		catch
		{
			return false;
		}
	}

	private static int Count<T>() where T : struct, IComponentData
	{
		World world = GameWorld;
		if (world == null)
		{
			return 0;
		}
		using EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<T>());
		return q.CalculateEntityCount();
	}

	private static bool Has<T>() where T : struct, IComponentData
	{
		try
		{
			return Count<T>() > 0;
		}
		catch
		{
			return false;
		}
	}

	private static T Get<T>() where T : struct, IComponentData
	{
		using EntityQuery q = GameWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<T>());
		return q.GetSingleton<T>();
	}

	private static void Put<T>(T value) where T : struct, IComponentData
	{
		using EntityQuery q = GameWorld.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<T>());
		q.SetSingleton(value);
	}

	private static int Day()
	{
		try
		{
			return Get<SDay>().Day;
		}
		catch
		{
			return -1;
		}
	}

	private static int Lives()
	{
		try
		{
			return Get<SKitchenStatus>().RemainingLives;
		}
		catch
		{
			return -1;
		}
	}

	private static void SetDay(int day)
	{
		Put(new SDay
		{
			Day = day
		});
		SelfTest.Line("INFO night set to day " + day);
	}

	private static string StartWarnings()
	{
		try
		{
			if (Count<SStartDayWarnings>() != 1)
			{
				return "warnings=none";
			}
			SStartDayWarnings w = Get<SStartDayWarnings>();
			return "warnings=" + string.Join(",", typeof(SStartDayWarnings).GetFields(BindingFlags.Instance | BindingFlags.Public).Select(f => f.Name + ":" + f.GetValue(w)));
		}
		catch (Exception ex)
		{
			return "warnings=? " + ex.Message;
		}
	}

	/// <summary>Like a player pressing "ready": vanilla <c>StartNewDay</c> writes the full autosave and begins the day.</summary>
	private static IEnumerator StartDay()
	{
		int before = Day();
		GameWorld.EntityManager.CreateEntity(typeof(StartNewDay.STriggerStartDay));
		float until = Time.realtimeSinceStartup + 45f;
		while (!(Has<SIsDayTime>() && Day() == before + 1) && Time.realtimeSinceStartup < until)
		{
			yield return ClosePopups();
			yield return new WaitForSecondsRealtime(0.5f);
		}
		SelfTest.Line("INFO start day: " + before + " -> " + Day() + " daytime=" + Has<SIsDayTime>());
		yield return new WaitForSecondsRealtime(2f);
	}

	/// <summary>No lives left: the same state patience failures lead to (<c>HandleLifeLoseEvent</c>).</summary>
	private static IEnumerator Lose()
	{
		SKitchenStatus status = Get<SKitchenStatus>();
		SelfTest.Line("INFO forcing a loss on day " + Day() + " (lives " + status.RemainingLives + "/" + status.TotalLives + ", softcore=" + SoftcoreMode.Enabled + ")");
		status.RemainingLives = 0;
		Put(status);
		SawGameOver = false;
		SawRetry = false;
		float until = Time.realtimeSinceStartup + 10f;
		while (!SawRetry && !SawGameOver && Time.realtimeSinceStartup < until)
		{
			SawRetry = RetryOffered();
			SawGameOver = Has<SGameOver>();
			yield return null;
		}
		SelfTest.Line("INFO loss outcome: retry=" + SawRetry + " gameOver=" + SawGameOver);
		if (!SawGameOver)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
	}

	/// <summary>What the last <see cref="Lose"/> observed (the game-over world may be gone right after).</summary>
	private static bool SawGameOver;

	private static bool SawRetry;

	private static bool RetryOffered()
	{
		return Has<RestartDayPopup.SPopup>() || Has<COfferRestartDay>();
	}

	/// <summary>Accepts vanilla's retry popup and waits until the night before the lost day is loaded.</summary>
	private static IEnumerator AcceptRetry(int expectedNight, string label)
	{
		bool accepted = false;
		float until = Time.realtimeSinceStartup + 10f;
		while (!accepted && Time.realtimeSinceStartup < until)
		{
			accepted = DecideRetryPopup();
			if (!accepted)
			{
				yield return new WaitForSecondsRealtime(0.2f);
			}
		}
		Check(label + ".retry-accepted", accepted);
		until = Time.realtimeSinceStartup + 120f;
		yield return new WaitForSecondsRealtime(2f);
		while (!(ReadyAtNight() && Day() == expectedNight) && Time.realtimeSinceStartup < until)
		{
			yield return new WaitForSecondsRealtime(1f);
		}
		yield return new WaitForSecondsRealtime(3f);
		Check(label + ".restarted-from-day-start-save", ReadyAtNight() && Day() == expectedNight && !Has<SGameOver>() && Lives() > 0, "scene=" + GameInfo.CurrentScene + " day=" + Day() + " night=" + Has<SIsNightTime>() + " gameOver=" + Has<SGameOver>() + " lives=" + Lives());
	}

	private static bool DecideRetryPopup()
	{
		try
		{
			EntityManager em = GameWorld.EntityManager;
			using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RestartDayPopup.SPopup>(), ComponentType.ReadWrite<CGenericChoicePopup>());
			using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
			foreach (Entity e in all)
			{
				CGenericChoicePopup c = em.GetComponentData<CGenericChoicePopup>(e);
				c.Decision = GenericChoiceDecision.Accept;
				em.SetComponentData(e, c);
				return true;
			}
		}
		catch (Exception ex)
		{
			SelfTest.Line("INFO accept retry popup failed: " + ex.Message);
		}
		return false;
	}

	/// <summary>Closes vanilla popups (day cards etc.) that pause the game; never the retry popup.</summary>
	private static IEnumerator ClosePopups()
	{
		for (int round = 0; round < 6; round++)
		{
			int closed = 0;
			try
			{
				EntityManager em = GameWorld.EntityManager;
				using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<CPopup>());
				using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
				foreach (Entity e in all)
				{
					if (em.HasComponent<RestartDayPopup.SPopup>(e))
					{
						continue;
					}
					if (em.HasComponent<CGenericChoicePopup>(e))
					{
						CGenericChoicePopup c = em.GetComponentData<CGenericChoicePopup>(e);
						if (c.Decision == GenericChoiceDecision.None)
						{
							c.Decision = GenericChoiceDecision.Accept;
							em.SetComponentData(e, c);
							closed++;
						}
						continue;
					}
					CPopup p = em.GetComponentData<CPopup>(e);
					if (!p.Dismiss)
					{
						p.Dismiss = true;
						em.SetComponentData(e, p);
						closed++;
					}
				}
			}
			catch (Exception ex)
			{
				SelfTest.Line("INFO close popups failed: " + ex.Message);
			}
			if (closed == 0)
			{
				yield break;
			}
			SelfTest.Line("INFO closed " + closed + " popup(s)");
			yield return new WaitForSecondsRealtime(1.5f);
		}
	}
}
