namespace PlateUpQoL.Core;

/// <summary>Identity of the merged mod.</summary>
public static class QolInfo
{
	public const string ModId = "nixdorfer.plateup.qol";

	public const string ModName = "PlateUp QoL";

	public const string Author = "Nixdorfer";

	public const string Version = "1.0.0";

	public const string GameVersion = ">=1.1.1";

	/// <summary>Harmony ids are this prefix + module id (+ ".feature" for the hand-made patches).</summary>
	public const string HarmonyPrefix = "nixdorfer.plateup.qol.";
}
