using Kitchen;
using Kitchen.Modules;
using KitchenLib;
using UnityEngine;

namespace KitchenCardsManager;

/// <summary>
/// Stand-in for the pause menu's "Active Cards" entry: opens the cards window on the
/// "In this run" category and immediately returns to the previous pause menu page,
/// so closing the window leaves the player where they were.
/// </summary>
internal sealed class CardsModalLauncherMenu : KLMenu<MenuAction>
{
	private readonly string _category;

	private bool _returned;

	public CardsModalLauncherMenu(Transform container, ModuleList moduleList, string category)
		: base(container, moduleList)
	{
		_category = category;
	}

	public override void Setup(int player_id)
	{
		_returned = false;
		AddLabel(CMText.Get("launcher.opened"));
		AddButton(CMText.Get("back"), delegate
		{
			ReturnToPrevious();
		});
		CardsModal.Open(_category);
	}

	public override void Update()
	{
		ReturnToPrevious();
	}

	private void ReturnToPrevious()
	{
		if (!_returned)
		{
			_returned = true;
			RequestPreviousMenu();
		}
	}
}
