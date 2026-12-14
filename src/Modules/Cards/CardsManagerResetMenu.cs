using Kitchen.Modules;
using UnityEngine;

namespace PlateUpQoL.Cards;

internal sealed class CardsManagerResetMenu : CardsManagerLocalizedMenu
{
	private bool Completed;

	/// <summary>Client: the reset was sent and the host has not answered yet.</summary>
	private bool Waiting;

	/// <summary>Client: why the host did not reset (shown until the menu is opened again).</summary>
	private string Failure;

	/// <summary>Answers to a request sent before the menu was opened again are ignored.</summary>
	private int Generation;

	internal CardsManagerResetMenu(Transform container, ModuleList moduleList)
		: base(container, moduleList)
	{
	}

	public override void Setup(int player_id)
	{
		Completed = false;
		Waiting = false;
		Failure = null;
		Generation++;
		base.Setup(player_id);
	}

	protected override void BuildMenu()
	{
		AddLabel(CMText.Get((Completed || Waiting) ? "cards.reset" : "cards.reset.title"));
		if (Completed)
		{
			AddInfo(CMText.Get("cards.reset.complete"));
			Back();
			return;
		}
		if (Waiting)
		{
			AddInfo(CMText.Get("net.waiting"));
			Back();
			return;
		}
		if (!string.IsNullOrEmpty(Failure))
		{
			AddInfo(Failure);
		}
		AddInfo(CMText.Get("cards.reset.help"));
		AddButton(CMText.Get("cancel"), delegate
		{
			RequestPreviousMenu();
		});
		AddButton(CMText.Get("cards.reset.accept"), delegate
		{
			if (Net.CardsNet.Connecting)
			{
				Fail(CMText.Get("net.connecting"));
				return;
			}
			if (Net.CardsNet.ClientMode)
			{
				// On a client the host's settings are reset (request channel); "done" only once the host confirms.
				int generation = Generation;
				bool sent = Net.CardsNet.Send(new Net.CardsRequest
				{
					Op = Net.CardsRequest.OpReset
				}, delegate(Net.CardsResult result)
				{
					if (!result.Ok)
					{
						OperationLog.SetResult(Net.CardsNet.Describe(result), failure: true);
					}
					if (generation != Generation)
					{
						return;
					}
					Waiting = false;
					if (result.Ok)
					{
						Completed = true;
						Failure = null;
					}
					else
					{
						Failure = Net.CardsNet.Describe(result);
					}
					QueueRedraw();
				});
				if (!sent)
				{
					OperationLog.SetResult(CMText.Get("net.unavailable"), failure: true);
					Fail(CMText.Get("net.unavailable"));
					return;
				}
				Failure = null;
				Waiting = true;
				QueueRedraw();
				return;
			}
			CardsModule.ResetCardSettings();
			Completed = true;
			QueueRedraw();
		});
	}

	private void Fail(string message)
	{
		Failure = message;
		QueueRedraw();
	}
}
