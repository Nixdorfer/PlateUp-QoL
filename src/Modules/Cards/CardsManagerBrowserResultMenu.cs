using System.Collections.Generic;
using Kitchen.Modules;
using TMPro;
using UnityEngine;

namespace KitchenCardsManager;

internal sealed class CardsManagerBrowserResultMenu : CardsManagerLocalizedMenu
{
	private string SourceText;

	private bool Failure;

	private List<string> Pages;

	private int Page;

	internal CardsManagerBrowserResultMenu(Transform container, ModuleList moduleList)
		: base(container, moduleList)
	{
	}

	public override void Setup(int player_id)
	{
		SourceText = null;
		Page = 0;
		base.Setup(player_id);
	}

	public override void Update()
	{
		if (SourceText != OperationLog.ResultText || Failure != OperationLog.ResultFailure)
		{
			QueueRedraw();
		}
		base.Update();
	}

	protected override void BuildMenu()
	{
		if (SourceText != OperationLog.ResultText || Pages == null)
		{
			SourceText = OperationLog.ResultText;
			Pages = ResultTextPager.CreatePages(string.IsNullOrEmpty(SourceText) ? CMText.Choose("No operation has been recorded yet.", "暂无操作记录。") : SourceText);
			Page = 0;
		}
		Failure = OperationLog.ResultFailure;
		AddLabel(Failure ? CMText.Choose("Operation not completed", "操作未完成") : CMText.Choose("Operation details", "操作详情"));
		AddLabel(CMText.Choose("Page ", "第 ") + (Page + 1) + " / " + Pages.Count + CMText.Choose(string.Empty, " 页"));
		InfoBoxElement infoBoxElement = New<InfoBoxElement>(add_to_module_list: false);
		int num = Pages[Page].Split('\n').Length;
		infoBoxElement.SetSize(DefaultElementSize.x, (float)num * DefaultElementSize.y + 0.15f);
		infoBoxElement.SetStyle(Style);
		infoBoxElement.SetLabel(Pages[Page]);
		TMP_Text[] componentsInChildren = infoBoxElement.GetComponentsInChildren<TMP_Text>(includeInactive: true);
		foreach (TMP_Text obj in componentsInChildren)
		{
			obj.richText = false;
			obj.enableWordWrapping = true;
			obj.alignment = TextAlignmentOptions.TopLeft;
			obj.overflowMode = TextOverflowModes.Overflow;
			obj.fontSizeMax = obj.fontSize;
			obj.fontSizeMin = obj.fontSize * 0.75f;
			obj.enableAutoSizing = true;
		}
		ModuleList.AddModule(infoBoxElement);
		AddButton(CMText.Choose("Previous page", "上一页"), delegate
		{
			if (Page > 0)
			{
				Page--;
				QueueRedraw();
			}
		}).SetSelectable(Page > 0);
		AddButton(CMText.Choose("Next page", "下一页"), delegate
		{
			if (Page + 1 < Pages.Count)
			{
				Page++;
				QueueRedraw();
			}
		}).SetSelectable(Page + 1 < Pages.Count);
		Back();
		ArrangeContent(infoBoxElement);
	}

	private void ArrangeContent(InfoBoxElement body)
	{
		float num = 0f;
		foreach (ModuleInstance module in ModuleList.Modules)
		{
			if (module.Module is Element element)
			{
				TMP_Text[] componentsInChildren = element.GetComponentsInChildren<TMP_Text>(includeInactive: true);
				foreach (TMP_Text obj in componentsInChildren)
				{
					RectTransform rectTransform = obj.rectTransform;
					Vector2 vector = (rectTransform.pivot = new Vector2(0.5f, 0.5f));
					Vector2 anchorMin = (rectTransform.anchorMax = vector);
					rectTransform.anchorMin = anchorMin;
					Vector3 vector4 = element.transform.InverseTransformPoint(rectTransform.position);
					rectTransform.position = element.transform.TransformPoint(new Vector3(0f, 0f, vector4.z));
					obj.alignment = ((element == body) ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Center);
				}
			}
			float y = module.Module.BoundingBox.size.y;
			module.Position = new Vector2(0f, num - y * 0.5f);
			module.Module.Position = module.Position;
			num -= y + 0.15f;
		}
	}
}
