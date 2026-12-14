using System.Collections.Generic;

namespace PlateUpQoL.Core.Settings;

/// <summary>
/// Carries a module's own text payload (e.g. Desks' "desk.op|…" / "desk.snap|…") over the Core channel,
/// whose messages are JSON objects with an "op" (see <see cref="SettingsSync.TryDecode"/>):
/// <c>{"op": op, "p": payload}</c>. Plus the Core "hello" a client sends when its channel view appears,
/// so the host can resend what a late joiner missed. Pure (offline-tested).
/// </summary>
public static class ChannelEnvelope
{
	/// <summary>Client → host: this machine's channel view just appeared (joined / new host).</summary>
	public const string OpHello = "core.hello";

	public static string Wrap(string op, string payload)
	{
		return MiniJson.Serialize(new Dictionary<string, object>
		{
			["op"] = op,
			["p"] = payload ?? ""
		});
	}

	public static string Hello() => MiniJson.Serialize(new Dictionary<string, object> { ["op"] = OpHello });

	/// <summary>The op and the module payload of a wrapped message (payload "" when there is none).</summary>
	public static bool TryUnwrap(string text, out string op, out string payload)
	{
		payload = null;
		if (!SettingsSync.TryDecode(text, out Dictionary<string, object> msg, out op))
		{
			return false;
		}
		payload = msg.TryGetValue("p", out object p) && p is string s ? s : "";
		return true;
	}
}
