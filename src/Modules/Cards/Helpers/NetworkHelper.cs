using Kitchen;
using Platforms;

namespace PlateUpQoL.Cards.Helpers;

internal class NetworkHelper
{
	/// <summary>
	/// True unless this machine joined someone else's game. (Session.HostIdentifier, used before, is never
	/// reset after leaving a game, so a former client kept being treated as one.)
	/// </summary>
	internal static bool IsHost()
	{
		return Session.NetworkedPlayState != NetworkedPlayState.Client;
	}
}
