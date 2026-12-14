namespace PlateUpQoL.Core.Settings.Registry;

/// <summary>
/// Registers every descriptor table in F1 order (general first). Each table keeps typed handles in
/// static fields, e.g. <c>BuilderSettings.Facing.On</c>; WP-4 replaces the old PreferenceSystem /
/// PlayerPrefs reads with these handles (see the Legacy string on each descriptor for the old source).
/// </summary>
public static class QolSettingsRegistry
{
	private static bool _done;

	/// <summary>F1 tree order of the modules.</summary>
	public static readonly string[] ModuleOrder = { "general", "builder", "picker", "cards", "desks" };

	public static void RegisterAll()
	{
		if (_done)
		{
			return;
		}
		_done = true;
		GeneralSettings.Register();
		BuilderSettings.Register();
		PickerSettings.Register();
		CardsSettings.Register();
		DesksOptions.Register();
	}

	/// <summary>Tests only: allow registering again after QolSettings.ResetForTests().</summary>
	public static void ResetForTests() => _done = false;
}
