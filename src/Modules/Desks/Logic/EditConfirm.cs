namespace PlateUpQoL.Desks.Logic;

/// <summary>
/// Client side of an F5 edit: the edit is shown at once (optimistic) and must be confirmed by a host snapshot
/// within <see cref="Timeout" /> seconds. The host answers every client edit with a snapshot (even a refused or
/// no-op one), so silence means the edit never reached a host that handles it: the window then goes back to the
/// host's last snapshot and says so, instead of showing a choice the host doesn't have. Pure, testable.
/// </summary>
public sealed class EditConfirm
{
	public const float Timeout = 4f;

	private float _deadline = -1f;

	public bool Pending => _deadline >= 0f;

	/// <summary>An edit was sent at <paramref name="now" />; the oldest unconfirmed edit sets the deadline.</summary>
	public void Sent(float now)
	{
		if (_deadline < 0f)
		{
			_deadline = now + Timeout;
		}
	}

	/// <summary>A host snapshot arrived: everything sent so far is answered.</summary>
	public void Confirmed()
	{
		_deadline = -1f;
	}

	/// <summary>True once (then cleared) when the deadline passed without a snapshot.</summary>
	public bool Expired(float now)
	{
		if (_deadline < 0f || now <= _deadline)
		{
			return false;
		}
		_deadline = -1f;
		return true;
	}
}
