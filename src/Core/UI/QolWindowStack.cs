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
	/// <summary>Above the module windows that are not QolWindows yet (F5 / F6 / F7 / shop: 32000–32010), so F1 opens on top of them.</summary>
	public const int BaseOrder = 32100;

	private static readonly List<QolWindow> Stack = new List<QolWindow>();

	private static readonly List<(string id, Func<bool> isOpen, bool blocksInput)> External = new List<(string, Func<bool>, bool)>();

	/// <summary>Frame on which Esc went to a QolWindow (QolUiHost); external windows ignore that Esc.</summary>
	public static int EscapeFrame = -1;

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
			foreach ((string _, Func<bool> isOpen, bool _) in External)
			{
				if (SafeProbe(isOpen))
				{
					return true;
				}
			}
			return false;
		}
	}

	/// <summary>An external window that relies on the Core input blocker (registered with blocksInput) is open.</summary>
	public static bool BlockingExternalOpen
	{
		get
		{
			foreach ((string _, Func<bool> isOpen, bool blocks) in External)
			{
				if (blocks && SafeProbe(isOpen))
				{
					return true;
				}
			}
			return false;
		}
	}

	/// <summary>
	/// An external window may react to Esc on frame <paramref name="frame"/> (F-key hotkeys are read by <see cref="QolExclusiveWindows"/> only): no QolWindow
	/// is open (QolWindows always sit on top) and Esc did not already close / serve one this frame.
	/// </summary>
	public static bool ExternalKeysFree(int frame) => Stack.Count == 0 && EscapeFrame != frame;

	public static bool IsOpen(string id) => Stack.Any(w => w.Id == id) || External.Any(e => e.id == id && SafeProbe(e.isOpen));

	/// <summary>A module window not built on QolWindow. <paramref name="blocksInput"/> = the Core input blocker holds game input while it is open.</summary>
	public static void RegisterExternal(string id, Func<bool> isOpen, bool blocksInput = false)
	{
		External.RemoveAll(e => e.id == id);
		External.Add((id, isOpen, blocksInput));
	}

	/// <summary>Opens <paramref name="w"/> on top (already open = moved to the top).</summary>
	public static void Push(QolWindow w)
	{
		if (w == null)
		{
			return;
		}
		if (w.Exclusive && !w.IsOpen)
		{
			// One F-key window at a time: the others close before this one saves the cursor state.
			QolExclusiveWindows.Activating(w.Id);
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
