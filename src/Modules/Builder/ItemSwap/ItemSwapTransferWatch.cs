using System.Collections.Generic;
using Kitchen;
using KitchenMods;
using Unity.Collections;
using Unity.Entities;

namespace PlateUpQoL.Builder.ItemSwap;

/// <summary>
/// Host: remembers what the game's transfer pipeline did since the last <see cref="ItemSwapSystem"/> update,
/// before <c>PostTransferTidy</c> destroys the proposals. Vanilla maps a put down / pick up that lost a
/// same-frame conflict with another chef to "possible", not "performed"; without this the losing chef could
/// swap against the item the winner just placed. Also records every holder a resolved transfer touched (any
/// chef, grabber or an earlier swap in the same frame), so one target is never swapped twice in a frame.
/// </summary>
[UpdateInGroup(typeof(ItemTransferPostResolve))]
[UpdateBefore(typeof(PostTransferTidy))]
public class ItemSwapTransferWatch : GenericSystemBase, IModSystem
{
	/// <summary>Interactors whose transfer was Conflicted.</summary>
	public static readonly HashSet<Entity> Conflicted = new HashSet<Entity>();

	/// <summary>Sources and destinations of Resolved transfers.</summary>
	public static readonly HashSet<Entity> Touched = new HashSet<Entity>();

	private EntityQuery Proposals;

	protected override void Initialise()
	{
		base.Initialise();
		Proposals = GetEntityQuery(typeof(CItemTransferProposal));
	}

	/// <summary>Called by <see cref="ItemSwapSystem"/> at the end of its update (= once per frame).</summary>
	public static void Clear()
	{
		Conflicted.Clear();
		Touched.Clear();
	}

	protected override void OnUpdate()
	{
		if (!global::PlateUpQoL.Core.QolGate.Builder) return;
		if (Proposals.IsEmpty)
		{
			return;
		}
		if (Touched.Count > 4096 || Conflicted.Count > 4096)
		{
			// The swap system did not run for a long time (other scene); start over.
			Clear();
		}
		using NativeArray<Entity> entities = Proposals.ToEntityArray(Allocator.Temp);
		using NativeArray<CItemTransferProposal> proposals = Proposals.ToComponentDataArray<CItemTransferProposal>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			CItemTransferProposal p = proposals[i];
			if (p.Status == ItemTransferStatus.Resolved)
			{
				Touched.Add(p.Source);
				Touched.Add(p.Destination);
			}
			else if (p.Status == ItemTransferStatus.Conflicted && Require(entities[i], out CInteractionTransferProposal interaction))
			{
				Conflicted.Add(interaction.Interactor);
			}
		}
	}
}
