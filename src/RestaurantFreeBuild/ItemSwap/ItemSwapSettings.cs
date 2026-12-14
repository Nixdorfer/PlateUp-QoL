namespace RestaurantFreeBuild.ItemSwap;

/// <summary>
/// The swap's single enable flag. For now a PreferenceSystem toggle on FreeBuild's "Pointer &amp;
/// interaction" options page (key <see cref="ItemSwapRules.OptionKey"/>, default on); the host's value
/// applies, because the swap runs where the interaction runs (host / single player).
/// Porting: replace <see cref="Enabled"/>'s source with the new settings menu, nothing else reads it.
/// </summary>
public static class ItemSwapSettings
{
	/// <summary>Self-test override (null = the stored option).</summary>
	public static bool? TestEnabled;

	public static bool Enabled => TestEnabled ?? Options.PointerOptions.GetOption(ItemSwapRules.OptionKey, ItemSwapRules.DefaultOn);
}
