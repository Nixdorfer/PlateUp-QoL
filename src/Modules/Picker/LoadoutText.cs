using System;
using System.Collections.Generic;
using System.Linq;
using PlateUpQoL.Core.L10n;

namespace PlateUpQoL.Picker;

/// <summary>
/// UI text of the starting loadout's modes (original furniture, blueprint mode), in the game's language. Same rows as
/// <see cref="L10n"/> ("pk:" + the English text in src/Core/L10n/QolText.Picker.cs); kept as its own entry point so the loadout
/// modes stay in one place.
/// </summary>
public static class LoadoutText
{
	public static string T(string english) => L10n.T(english);

	public static string F(string english, params object[] args)
	{
		return string.Format(T(english), args);
	}

	/// <summary>Every English key of the picker rows (self-test: each has a Chinese text).</summary>
	internal static IEnumerable<string> Keys => QolText.Keys.Where(k => k.StartsWith(QolText.PickerPrefix, StringComparison.Ordinal)).Select(k => k.Substring(QolText.PickerPrefix.Length));
}
