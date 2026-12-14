using System;
using System.Collections.Generic;
using KitchenData;
using PlateUpQoL.Core.L10n;
using UnityEngine;
using PlateUpQoL.Core.L10n;

namespace PlateUpQoL.Builder.GameMode;

/// <summary>
/// Text of the "retry the day?" popup in softcore game mode. Vanilla
/// <c>GenericChoiceView.FirstUpdate</c> (runs on every player, host and clients) reads the title and
/// description from <c>GameData.Main.GlobalLocalisation.PopupTextLocalisation.Text[PopupType.RestartRestaurantAfterFailure]</c>;
/// that dictionary is rebuilt by <c>PopupTextLocalisation.Localise</c> on every language change.
/// While softcore applies (<see cref="GameModeRules.Current"/>: the host's setting, on clients from Core's cfg.snapshot) the entry holds the mod's
/// text in the game language, otherwise the vanilla entry is put back. No Harmony: when the dictionary
/// or the vanilla entry is missing (game update) this logs once and leaves the vanilla text alone.
/// The cancel button keeps vanilla's generic "POPUP_CANCEL" text. Runs every frame (a dictionary lookup):
/// a popup that opens right after a language change or a toggle still reads the right entry.
/// </summary>
public static class RetryPopupText
{
	public const PopupType Type = PopupType.RestartRestaurantAfterFailure;

	private static Dictionary<PopupType, PopupDetails> Seen;

	private static PopupDetails Vanilla;

	private static bool HasVanilla;

	private static bool Disabled;

	private static bool LoggedMissing;

	/// <summary>Mod text per language, built once (no per-frame allocations).</summary>
	private static readonly Dictionary<QolLang, PopupDetails> ModCache = new Dictionary<QolLang, PopupDetails>();

	/// <summary>The vanilla text of the current language (self-test), if known.</summary>
	public static PopupDetails? VanillaText => HasVanilla ? Vanilla : null;

	/// <summary>False after an exception or when the vanilla entry was not found.</summary>
	public static bool Working => !Disabled && HasVanilla;

	public static PopupDetails ModText(QolLang lang)
	{
		return new PopupDetails
		{
			Title = QolText.T("gameMode.retry.title", lang),
			Description = QolText.T("gameMode.retry.body", lang)
		};
	}

	/// <summary>Called every frame.</summary>
	public static void Update(bool softcore)
	{
		if (Disabled)
		{
			return;
		}
		try
		{
			Dictionary<PopupType, PopupDetails> text = GameData.Main?.GlobalLocalisation?.PopupTextLocalisation?.Text;
			if (text == null)
			{
				return;
			}
			if (!ReferenceEquals(text, Seen))
			{
				// Leave the previous dictionary vanilla, so it can never be captured as "vanilla" with the mod text in it.
				if (Seen != null && HasVanilla)
				{
					Seen[Type] = Vanilla;
				}
				Seen = text;
				HasVanilla = text.TryGetValue(Type, out Vanilla);
				if (!HasVanilla && !LoggedMissing)
				{
					LoggedMissing = true;
					Debug.LogWarning("[QoL/GameMode] no popup text for " + Type + "; the retry popup keeps the vanilla text.");
				}
			}
			if (!HasVanilla)
			{
				return;
			}
			PopupDetails want = Vanilla;
			if (softcore)
			{
				QolLang lang = QolText.Current;
				if (!ModCache.TryGetValue(lang, out want))
				{
					want = ModCache[lang] = ModText(lang);
				}
			}
			if (!text.TryGetValue(Type, out PopupDetails have) || have.Title != want.Title || have.Description != want.Description)
			{
				text[Type] = want;
			}
		}
		catch (Exception ex)
		{
			Disabled = true;
			Debug.LogWarning("[QoL/GameMode] retry popup text unavailable, vanilla text kept: " + ex);
			try
			{
				if (Seen != null && HasVanilla)
				{
					Seen[Type] = Vanilla;
				}
			}
			catch
			{
			}
		}
	}
}
