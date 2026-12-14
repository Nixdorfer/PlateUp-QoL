using System.Runtime.InteropServices;
using KitchenMods;
using Unity.Entities;

namespace KitchenCardsManager;

[StructLayout(LayoutKind.Sequential, Size = 1)]
public struct SAddingByCardsManager : IComponentData, IModComponent
{
}
