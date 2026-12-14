using System.Runtime.InteropServices;
using KitchenMods;
using Unity.Entities;

namespace PlateUpQoL.Cards;

[StructLayout(LayoutKind.Sequential, Size = 1)]
public struct SAddingByCardsManager : IComponentData, IModComponent
{
}
