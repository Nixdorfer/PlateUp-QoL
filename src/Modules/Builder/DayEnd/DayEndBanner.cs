using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kitchen;
using Kitchen.Modules;
using TMPro;
using UnityEngine;

namespace PlateUpQoL.Builder.DayEnd;

/// <summary>
/// Every game instance: vanilla's start-day view ("Start Day Display": title "Start day", the ready key
/// icon below it, the ready bar with one tick per player) shows "Closed for today" as its title and
/// "Press [K] to end the day" in the key's row (the player's own binding, vanilla's icon) when its view
/// data carries <see cref="DayEndRules.ClosedMarker"/>. The ticks, the bar and the animations stay
/// vanilla's. Texts follow the game language (re-applied when it changes). A view that later shows
/// vanilla data again (if the game reuses the object) gets its own texts back.
/// </summary>
public static class DayEndBanner
{
	private static class Refs
	{
		public static readonly AccessTools.FieldRef<StartDayWarningView, StartDayWarningView.ViewData> Data = AccessTools.FieldRefAccess<StartDayWarningView, StartDayWarningView.ViewData>("Data");

		public static readonly AccessTools.FieldRef<StartDayWarningView, InputPromptElement> Prompt = AccessTools.FieldRefAccess<StartDayWarningView, InputPromptElement>("PromptElement");

		public static readonly AccessTools.FieldRef<InputPromptElement, TextMeshPro> PromptLabel = AccessTools.FieldRefAccess<InputPromptElement, TextMeshPro>("Label");
	}

	/// <summary>Vanilla state of a view's title and key row, put back when the view shows vanilla data again.</summary>
	private sealed class Original
	{
		public string Title;

		public bool Wrap;

		public TextOverflowModes Overflow;

		public TextAlignmentOptions Alignment;

		public Vector2 Size;

		/// <summary>The key row (vanilla animates it: the lone key icon wobbles for attention).</summary>
		public Transform Row;

		/// <summary>The ready key icon vanilla's prompt put into the key row on its last update.</summary>
		public string Key;
	}

	private static readonly ConditionalWeakTable<StartDayWarningView, Original> Originals = new ConditionalWeakTable<StartDayWarningView, Original>();

	/// <summary>Path of the ready state's title in vanilla's prefab ("Start day", <c>AutoGlobalLocal</c>).</summary>
	public const string TitlePath = "No Warning/Title";

	private static bool Broken;

	/// <summary>How much wider than vanilla's one-icon box the key row is while closed.</summary>
	public const float WidthFactor = 10f;

	/// <summary>Times the closed texts were applied (self-test).</summary>
	public static int Applied;

	/// <summary>Times a reused view got vanilla's texts back (self-test).</summary>
	public static int Restored;

	/// <summary>Last start-day view that showed the closed banner (self-test).</summary>
	public static StartDayWarningView LastView;

	public static bool IsClosed(StartDayWarningView view)
	{
		try
		{
			return view != null && DayEndRules.IsClosedBanner((int)Refs.Data(view).WarningLevel);
		}
		catch
		{
			return false;
		}
	}

	public static void UpdateDataPostfix(StartDayWarningView __instance, StartDayWarningView.ViewData view_data)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		if (DayEndRules.IsClosedBanner((int)view_data.WarningLevel))
		{
			// Vanilla just rebuilt the key row ("<sprite …K>"): remember the key, then write the hint.
			Original o = Remember(__instance);
			string key = PromptLabel(__instance)?.text;
			if (o != null && !string.IsNullOrEmpty(key) && key != HintFor(o.Key))
			{
				o.Key = key;
			}
			Apply(__instance);
		}
		else
		{
			Restore(__instance);
		}
	}

	public static void SetNextWarningPostfix(StartDayWarningView __instance)
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		if (IsClosed(__instance))
		{
			Apply(__instance);
		}
	}

	public static TextMeshPro TitleText(StartDayWarningView view) => view != null ? view.transform.Find(TitlePath)?.GetComponent<TextMeshPro>() : null;

	public static TextMeshPro PromptLabel(StartDayWarningView view)
	{
		InputPromptElement prompt = view != null ? Refs.Prompt(view) : null;
		return prompt != null ? Refs.PromptLabel(prompt) : null;
	}

	/// <summary>The ready key as vanilla's prompt shows it (controller icon), or null.</summary>
	public static string ReadyKey(StartDayWarningView view)
	{
		return view != null && Originals.TryGetValue(view, out Original o) ? o.Key : null;
	}

	public static string Title() => UiText.Get("dayend.closed");

	public static string HintFor(string key) => DayEndRules.Hint(UiText.Get("dayend.hint"), key);

	public static string Hint(StartDayWarningView view) => HintFor(ReadyKey(view));

	/// <summary>Every frame: re-applies the texts if the language changed or something wrote over them.</summary>
	public static void Tick()
	{
		if (Broken || LastView == null)
		{
			return;
		}
		try
		{
			if (!LastView.gameObject.activeInHierarchy || !IsClosed(LastView))
			{
				return;
			}
			if (TitleText(LastView)?.text != Title() || PromptLabel(LastView)?.text != Hint(LastView))
			{
				Apply(LastView);
			}
			// A whole sentence must not tilt like the lone key icon does: after the animation, level it.
			if (Originals.TryGetValue(LastView, out Original o) && o.Row != null)
			{
				o.Row.localRotation = Quaternion.identity;
			}
		}
		catch
		{
		}
	}

	private static Original Remember(StartDayWarningView view)
	{
		if (Originals.TryGetValue(view, out Original o))
		{
			return o;
		}
		TextMeshPro title = TitleText(view);
		TextMeshPro label = PromptLabel(view);
		InputPromptElement prompt = Refs.Prompt(view);
		o = new Original
		{
			Title = title != null ? title.text : null,
			Wrap = label != null && label.enableWordWrapping,
			Overflow = label != null ? label.overflowMode : TextOverflowModes.Overflow,
			Alignment = label != null ? label.alignment : TextAlignmentOptions.Center,
			Size = label != null ? label.rectTransform.sizeDelta : Vector2.zero,
			Row = prompt != null && prompt.Animator != null ? prompt.Animator.transform : null
		};
		Originals.Add(view, o);
		return o;
	}

	private static void Apply(StartDayWarningView view)
	{
		if (Broken)
		{
			return;
		}
		try
		{
			LastView = view;
			Remember(view);
			TextMeshPro title = TitleText(view);
			if (title != null && title.text != Title())
			{
				title.text = Title();
			}
			TextMeshPro label = PromptLabel(view);
			if (label != null)
			{
				// One line, centred under the title like the key icon alone, at the icon's size: the box is
				// sized for one icon and TMP auto-size would shrink the sentence to a third of it.
				Original o = Remember(view);
				label.enableWordWrapping = false;
				label.overflowMode = TextOverflowModes.Overflow;
				label.alignment = TextAlignmentOptions.Center;
				Vector2 wide = new Vector2(Mathf.Max(o.Size.x, 1f) * WidthFactor, o.Size.y);
				if (label.rectTransform.sizeDelta != wide)
				{
					label.rectTransform.sizeDelta = wide;
				}
				string hint = Hint(view);
				if (label.text != hint)
				{
					label.text = hint;
				}
			}
			Applied++;
		}
		catch (Exception ex)
		{
			Broken = true;
			Debug.LogWarning("[FreeBuild] Day end: banner texts not set: " + ex.Message);
		}
	}

	private static void Restore(StartDayWarningView view)
	{
		if (view == null || !Originals.TryGetValue(view, out Original o))
		{
			return;
		}
		try
		{
			TextMeshPro title = TitleText(view);
			if (title != null && o.Title != null)
			{
				title.text = o.Title;
			}
			TextMeshPro label = PromptLabel(view);
			if (label != null)
			{
				label.enableWordWrapping = o.Wrap;
				label.overflowMode = o.Overflow;
				label.alignment = o.Alignment;
				label.rectTransform.sizeDelta = o.Size;
			}
			Originals.Remove(view);
			if (LastView == view)
			{
				LastView = null;
			}
			Restored++;
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[FreeBuild] Day end: banner texts not restored: " + ex.Message);
		}
	}
}
