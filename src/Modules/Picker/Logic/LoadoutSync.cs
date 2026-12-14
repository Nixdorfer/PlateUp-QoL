using System.Collections.Generic;

namespace PlateUpQoL.Picker.Logic;

/// <summary>
/// Client side of the starting loadout over the request channel: this player's changes that are still on their way
/// to the host, and what to do with each reply. Pure logic (no Unity), so the offline tests cover it.
/// </summary>
public sealed class LoadoutSync
{
	public enum Reply
	{
		/// <summary>Not about this player's loadout changes (another player's reply, a spawn result).</summary>
		Ignore,
		/// <summary>The host's state, but own changes are still on their way: an older state would undo them on screen.</summary>
		Hold,
		/// <summary>The host's state, nothing of ours outstanding: show it.</summary>
		Adopt,
		/// <summary>
		/// The host answered one of our loadout changes without a loadout: it refused the request. A host running an
		/// older version does this for an op it does not know (lo_bp / lo_orig): it falls through to "unknown request".
		/// </summary>
		Rejected
	}

	/// <summary>Replies older than this (seconds) no longer hold back the host's state.</summary>
	public const float Timeout = 10f;

	private readonly Dictionary<string, (float sent, string op)> _outstanding = new Dictionary<string, (float sent, string op)>();

	public int Outstanding => _outstanding.Count;

	/// <summary>A loadout change was sent (not for lo_get: it changes nothing).</summary>
	public void Sent(string requestId, string op, float now)
	{
		if (!string.IsNullOrEmpty(requestId))
		{
			_outstanding[requestId] = (now, op ?? "");
		}
	}

	public void Clear()
	{
		_outstanding.Clear();
	}

	/// <summary>Decides what a reply means for this player. rejectedOp: the op the host refused (only for Rejected).</summary>
	public Reply OnReply(string requestId, bool hasLoadout, float now, out string rejectedOp)
	{
		rejectedOp = null;
		requestId = requestId ?? "";
		if (!hasLoadout)
		{
			if (requestId.Length > 0 && _outstanding.TryGetValue(requestId, out var entry))
			{
				_outstanding.Remove(requestId);
				rejectedOp = entry.op;
				return Reply.Rejected;
			}
			return Reply.Ignore;
		}
		_outstanding.Remove(requestId);
		if (_outstanding.Count > 0)
		{
			List<string> stale = new List<string>();
			foreach (KeyValuePair<string, (float sent, string op)> pair in _outstanding)
			{
				if (now - pair.Value.sent > Timeout)
				{
					stale.Add(pair.Key);
				}
			}
			foreach (string key in stale)
			{
				_outstanding.Remove(key);
			}
		}
		return (_outstanding.Count > 0) ? Reply.Hold : Reply.Adopt;
	}
}
