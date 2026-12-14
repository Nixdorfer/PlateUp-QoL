using System;
using System.Collections.Generic;
using System.Linq;

namespace PlateUpQoL.Core.UI;

/// <summary>
/// Open QoL windows, bottom to top (merge-plan §3.6). The top one gets Esc and Ctrl+Z / Ctrl+Y; sorting
/// orders follow the stack. Windows not yet ported to <see cref="QolWindow"/> (Picker F6 / free-buy shop,
/// Cards F7 until WP-4b/4c) register an "is open" probe with <see cref="RegisterExternal"/>, so
/// <see cref="AnyOpen"/> (the input blocker, Builder's UiBlockers) covers them too.
/// </summary>
public static class QolWindowStack
{
	public const int BaseOrder = 31000;

	private static readonly List<QolWindow> Stack = new List<QolWindow>();

	private static readonly List<(string id, Func<bool> isOpen)> External = new List<(string, Func<bool>)>();

	/// <summary>Raised after every push / remove.</summary>
	public static event Action Changed;

	public static QolWindow Top => Stack.Count > 0 ? Stack[Stack.Count - 1] : null;

	public static int Count => Stack.Count;

	public static IReadOnlyList<QolWindow> Windows => Stack;

	/// <summary>A QoL window (or a registered external one) is open.</summary>
	public static bool AnyOpen => Stack.Count > 0 || AnyExternalOpen;

	public static bool AnyExternalOpen
	{
		get
		{
			foreach ((string _, Func<bool> isOpen) in External)
			{
				try
				{
					if (isOpen())
					{
						return true;
					}
				}
				catch (Exception)
				{
				}
			}
			return false;
		}
	}

	public static bool IsOpen(string id) => Stack.Any(w => w.Id == id) || External.Any(e => e.id == id && SafeProbe(e.isOpen));

	public static void RegisterExternal(string id, Func<bool> isOpen)
	{
		External.RemoveAll(e => e.id == id);
		External.Add((id, isOpen));
	}

	/// <summary>Opens <paramref name="w"/> on top (already open = moved to the top).</summary>
	public static void Push(QolWindow w)
	{
		if (w == null)
		{
			return;
		}
		Stack.Remove(w);
		Stack.Add(w);
		QolInputBlocker.MoveToFront();
		w.Show(OrderOf(Stack.Count - 1));
		Reorder();
		Changed?.Invoke();
	}

	public static void Remove(QolWindow w)
	{
		if (w == null || !Stack.Remove(w))
		{
			return;
		}
		w.Hide();
		QolInputBlocker.NotifyClosed();
		Reorder();
		Changed?.Invoke();
	}

	public static void Pop() => Remove(Top);

	public static void CloseAll()
	{
		while (Stack.Count > 0)
		{
			Remove(Top);
		}
	}

	private static int OrderOf(int index) => BaseOrder + index * 10;

	private static void Reorder()
	{
		for (int i = 0; i < Stack.Count; i++)
		{
			Stack[i].SetOrder(OrderOf(i));
		}
	}

	private static bool SafeProbe(Func<bool> f)
	{
		try
		{
			return f();
		}
		catch (Exception)
		{
			return false;
		}
	}
}
