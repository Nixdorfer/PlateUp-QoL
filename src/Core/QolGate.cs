namespace PlateUpQoL.Core;

/// <summary>
/// Runtime on/off switch per module. Every ECS system of a module (OnUpdate, HandleStateUpdate) returns at once while
/// its gate is closed, so a module can be switched off without unloading anything. Default: all open.
/// </summary>
public static class QolGate
{
	public static bool Builder = true;

	public static bool Picker = true;

	public static bool Cards = true;

	public static bool Desks = true;

	public static bool IsOpen(string moduleId)
	{
		switch (moduleId)
		{
		case ModuleIds.Builder:
			return Builder;
		case ModuleIds.Picker:
			return Picker;
		case ModuleIds.Cards:
			return Cards;
		case ModuleIds.Desks:
			return Desks;
		default:
			return true;
		}
	}

	public static void Set(string moduleId, bool open)
	{
		switch (moduleId)
		{
		case ModuleIds.Builder:
			Builder = open;
			break;
		case ModuleIds.Picker:
			Picker = open;
			break;
		case ModuleIds.Cards:
			Cards = open;
			break;
		case ModuleIds.Desks:
			Desks = open;
			break;
		}
	}
}

public static class ModuleIds
{
	public const string Builder = "builder";

	public const string Picker = "picker";

	public const string Cards = "cards";

	public const string Desks = "desks";
}
