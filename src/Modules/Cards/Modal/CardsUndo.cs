using System;
using System.Collections.Generic;

namespace PlateUpQoL.Cards;

/// <summary>What an undo entry changed.</summary>
internal enum UndoKind
{
	/// <summary>Enabled √ / disabled × of one or more cards (single click, Enable all / Disable all).</summary>
	Enable,
	/// <summary>Auto-add of one card.</summary>
	AutoAdd,
	/// <summary>★ favourite of one card (personal, never sent to the host).</summary>
	Favourite,
	/// <summary>Vanilla / Blacklist / Whitelist.</summary>
	Mode,
	/// <summary>"+ Run" (Value true) / "- Run" (Value false) of one card in the current restaurant.</summary>
	Run
}

/// <summary>Which way an entry is applied.</summary>
internal enum UndoStep
{
	/// <summary>The player's own click: on success the entry is pushed on the undo stack.</summary>
	Do,
	/// <summary>Ctrl+Z: the inverse of the entry is applied; on success it moves to the redo stack.</summary>
	Undo,
	/// <summary>Ctrl+Y / Ctrl+Shift+Z: the entry is applied again; on success it moves back to the undo stack.</summary>
	Redo
}

/// <summary>Key combination read from the keyboard.</summary>
internal enum UndoKey
{
	None,
	Undo,
	Redo
}

/// <summary>
/// One operation of the cards window, stored as explicit target values so it can be applied either way:
/// the entry is "set <see cref="Ids" /> to <see cref="Value" />" (or mode to <see cref="Mode" />), its
/// inverse is "set them back". Only cards whose state actually changed are listed, so undoing
/// "Enable all" restores exactly the cards it switched. Pure, so it is checked offline.
/// </summary>
internal sealed class UndoEntry
{
	internal UndoKind Kind;

	internal readonly List<int> Ids = new List<int>();

	/// <summary>The new state: enabled / auto-add / favourite / in the run.</summary>
	internal bool Value;

	/// <summary>Mode after the operation (<see cref="UndoKind.Mode" /> only).</summary>
	internal int Mode;

	/// <summary>Mode before the operation (<see cref="UndoKind.Mode" /> only).</summary>
	internal int PreviousMode;

	/// <summary>Set by <see cref="UndoHistory" /> when the entry is made or taken, so a late result after a clear is ignored.</summary>
	internal int Epoch;

	internal int RunEpoch;

	/// <summary>Order of the player's clicks: results that arrive late (host reply, queued "+ Run") still take their place.</summary>
	internal long Seq;

	/// <summary>Redo generation when the entry was taken: an undo finishing after a newer operation cannot be redone.</summary>
	internal int RedoGeneration;

	/// <summary>Made by Enable all / Disable all (the notice says so even when only one card changed).</summary>
	internal bool Batch;

	/// <summary>"+ Run" only: parcels were posted at the door when the card was added (they stay when it is undone).</summary>
	internal bool Delivered;

	internal UndoEntry Inverse()
	{
		UndoEntry inverse = new UndoEntry
		{
			Kind = Kind,
			Value = !Value,
			Mode = PreviousMode,
			PreviousMode = Mode,
			Epoch = Epoch,
			RunEpoch = RunEpoch,
			Seq = Seq,
			RedoGeneration = RedoGeneration,
			Batch = Batch,
			Delivered = Delivered
		};
		inverse.Ids.AddRange(Ids);
		return inverse;
	}

	/// <summary>What <paramref name="step" /> actually applies.</summary>
	internal UndoEntry For(UndoStep step)
	{
		return (step == UndoStep.Undo) ? Inverse() : this;
	}

	/// <summary>Only meaningful inside the restaurant it was made in.</summary>
	internal bool IsRun => Kind == UndoKind.Run;

	/// <summary>True when the entry changes nothing (e.g. Enable all on cards that were all enabled already).</summary>
	internal bool IsEmpty => (Kind == UndoKind.Mode) ? (Mode == PreviousMode) : (Ids.Count == 0);

	/// <summary>The cards among <paramref name="states" /> (id, current state) that setting them to <paramref name="value" /> would change.</summary>
	internal static List<int> Changing(IEnumerable<KeyValuePair<int, bool>> states, bool value)
	{
		List<int> ids = new List<int>();
		HashSet<int> seen = new HashSet<int>();
		if (states == null)
		{
			return ids;
		}
		foreach (KeyValuePair<int, bool> state in states)
		{
			if (state.Key != 0 && state.Value != value && seen.Add(state.Key))
			{
				ids.Add(state.Key);
			}
		}
		return ids;
	}

	/// <summary>
	/// The state the entry sets is already there (e.g. undoing "+ Run" of a card another player has already
	/// taken out): applying it again would only fail, so the step counts as done. Null = state unknown.
	/// </summary>
	internal static bool AlreadyApplied(UndoEntry op, bool? current)
	{
		return op != null && op.Kind != UndoKind.Mode && current.HasValue && current.Value == op.Value;
	}

	/// <summary>Marker the "+ Run" completion text carries when parcels were posted at the door (every QoL language).</summary>
	internal const string DeliveredMarkerEn = " · delivered to the front door: ";

	internal const string DeliveredMarkerZh = " · 已送到门口：";

	/// <summary>DeliveredMarkerZh as zh-Hant shows it (CMText converts Simplified text before display; L10nTests checks it matches QolText.Hant).</summary>
	internal const string DeliveredMarkerHant = " · 已送到門口：";

	internal const string DeliveredMarkerDe = " · an die Eingangstür geliefert: ";

	/// <summary>The completion text of a "+ Run" says parcels were posted (host and client see the same text).</summary>
	internal static bool MentionsDelivery(string message)
	{
		return !string.IsNullOrEmpty(message) && (message.Contains(DeliveredMarkerEn) || message.Contains(DeliveredMarkerZh) || message.Contains(DeliveredMarkerHant) || message.Contains(DeliveredMarkerDe));
	}

	/// <summary>
	/// A failed undo / redo: only a failure that passes by itself (no reply from the host, the request could
	/// not be sent, another operation on the card still running) keeps the entry for another try. Anything
	/// else (the game refuses, the card is gone…) drops it, so one entry can never block the stack.
	/// </summary>
	internal static bool KeepAfterFailure(UndoStep step, bool transient, bool cannotEverApply)
	{
		return step != UndoStep.Do && transient && !cannotEverApply;
	}

	/// <summary>Ctrl+Z = undo; Ctrl+Y and Ctrl+Shift+Z = redo. Alt (AltGr) combinations are ignored.</summary>
	internal static UndoKey ReadKey(bool ctrl, bool shift, bool alt, bool zDown, bool yDown)
	{
		if (!ctrl || alt)
		{
			return UndoKey.None;
		}
		if (zDown)
		{
			return shift ? UndoKey.Redo : UndoKey.Undo;
		}
		return yDown ? UndoKey.Redo : UndoKey.None;
	}
}

/// <summary>
/// Bounded undo / redo stacks of one player (each player keeps their own: clients included, their entries
/// are applied through the host request channel like their clicks). A new operation clears the redo
/// stack. An entry is taken off its stack while it is being applied (results can arrive later from the
/// host or the restaurant); on success it is put on the other stack; on failure it is dropped, or put back
/// when the failure is transient. Entries keep the order of the clicks that made them (<see cref="UndoEntry.Seq" />),
/// whatever order their results arrive in. Pure.
/// </summary>
internal sealed class UndoHistory
{
	internal const int DefaultCapacity = 50;

	private readonly List<UndoEntry> _undo = new List<UndoEntry>();

	private readonly List<UndoEntry> _redo = new List<UndoEntry>();

	private readonly int _capacity;

	private int _epoch;

	private int _runEpoch;

	private long _seq;

	private int _redoGeneration;

	internal UndoHistory(int capacity = DefaultCapacity)
	{
		_capacity = Math.Max(1, capacity);
	}

	internal int UndoCount => _undo.Count;

	internal int RedoCount => _redo.Count;

	internal int Capacity => _capacity;

	/// <summary>Bumped by every clear: results of entries taken before it are ignored.</summary>
	internal int Epoch => _epoch;

	internal UndoEntry PeekUndo => (_undo.Count > 0) ? _undo[_undo.Count - 1] : null;

	internal UndoEntry PeekRedo => (_redo.Count > 0) ? _redo[_redo.Count - 1] : null;

	/// <summary>A new entry for an operation that is about to be applied (stamped with the current epochs).</summary>
	internal UndoEntry Create(UndoKind kind)
	{
		UndoEntry entry = new UndoEntry
		{
			Kind = kind,
			Seq = ++_seq
		};
		Stamp(entry);
		return entry;
	}

	/// <summary>
	/// The operation of a <see cref="Create" />d entry succeeded: it becomes the newest undo entry and the
	/// redo stack is cleared. Ignored when it changed nothing or the history was cleared meanwhile.
	/// </summary>
	internal bool Push(UndoEntry entry)
	{
		if (entry == null || entry.IsEmpty || !Current(entry))
		{
			return false;
		}
		_redo.Clear();
		_redoGeneration++;
		Insert(_undo, entry);
		return true;
	}

	internal bool TryTakeUndo(out UndoEntry entry)
	{
		return Take(_undo, out entry);
	}

	internal bool TryTakeRedo(out UndoEntry entry)
	{
		return Take(_redo, out entry);
	}

	/// <summary>
	/// The undo of a taken entry succeeded: it can be redone, unless a newer operation was recorded while
	/// it was running (a new operation clears redo).
	/// </summary>
	internal bool CompleteUndo(UndoEntry entry)
	{
		if (!Current(entry) || entry.RedoGeneration != _redoGeneration)
		{
			return false;
		}
		Add(_redo, entry);
		return true;
	}

	/// <summary>The redo of a taken entry succeeded: it can be undone again (the redo stack is kept).</summary>
	internal bool CompleteRedo(UndoEntry entry)
	{
		if (!Current(entry))
		{
			return false;
		}
		Insert(_undo, entry);
		return true;
	}

	/// <summary>
	/// Applying a taken entry failed for a reason that passes (<see cref="UndoEntry.KeepAfterFailure" />):
	/// it goes back to its place (under any newer operation), so Ctrl+Z / Ctrl+Y can try again. A redo
	/// entry is not put back once a newer operation cleared the redo stack.
	/// </summary>
	internal bool Restore(UndoEntry entry, UndoStep step)
	{
		if (step == UndoStep.Do || !Current(entry))
		{
			return false;
		}
		if (step == UndoStep.Undo)
		{
			Insert(_undo, entry);
			return true;
		}
		if (entry.RedoGeneration != _redoGeneration)
		{
			return false;
		}
		Add(_redo, entry);
		return true;
	}

	/// <summary>Forgets everything (e.g. the settings now belong to another host).</summary>
	internal void Clear()
	{
		_undo.Clear();
		_redo.Clear();
		_epoch++;
	}

	/// <summary>Forgets the "+ Run" / "- Run" entries (the restaurant they were made in is gone). Returns how many.</summary>
	internal int RemoveRunEntries()
	{
		int removed = _undo.RemoveAll((UndoEntry e) => e.IsRun) + _redo.RemoveAll((UndoEntry e) => e.IsRun);
		_runEpoch++;
		return removed;
	}

	private bool Current(UndoEntry entry)
	{
		return entry != null && entry.Epoch == _epoch && (!entry.IsRun || entry.RunEpoch == _runEpoch);
	}

	private void Stamp(UndoEntry entry)
	{
		entry.Epoch = _epoch;
		entry.RunEpoch = _runEpoch;
	}

	private bool Take(List<UndoEntry> stack, out UndoEntry entry)
	{
		entry = null;
		if (stack.Count == 0)
		{
			return false;
		}
		entry = stack[stack.Count - 1];
		stack.RemoveAt(stack.Count - 1);
		Stamp(entry);
		entry.RedoGeneration = _redoGeneration;
		return true;
	}

	private void Add(List<UndoEntry> stack, UndoEntry entry)
	{
		stack.Add(entry);
		Trim(stack);
	}

	/// <summary>Into the undo stack in click order: an older operation finishing late goes under newer ones.</summary>
	private void Insert(List<UndoEntry> stack, UndoEntry entry)
	{
		int index = stack.Count;
		while (index > 0 && stack[index - 1].Seq > entry.Seq)
		{
			index--;
		}
		stack.Insert(index, entry);
		Trim(stack);
	}

	private void Trim(List<UndoEntry> stack)
	{
		if (stack.Count > _capacity)
		{
			stack.RemoveRange(0, stack.Count - _capacity);
		}
	}
}
