using PlateUpQoL.Core.L10n;

namespace PlateUpQoL.Desks.UI;

/// <summary>F5 window text: the table lives in Core QolText (QolText.Desks.cs, keys "desk:" + English); follows the game language.</summary>
internal static class DeskText
{
	public static string T(string english)
	{
		string key = QolText.DeskPrefix + english;
		return QolText.Has(key) ? QolText.T(key) : english;
	}

	public static string F(string english, params object[] args)
	{
		return string.Format(T(english), args);
	}
}
