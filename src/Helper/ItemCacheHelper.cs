using System.Collections.Generic;
using EFT.InventoryLogic;

namespace UIFixes;

public static class ItemCacheHelper
{
    private static readonly List<Item> AllItemsCache = [];
    private static readonly Il2CppSystem.Collections.Generic.List<Item> NativeItemsCache = new();

    public static void UpdateAllItemsCache(InventoryController inventoryController)
    {
        AllItemsCache.Clear();
        NativeItemsCache.Clear();
        inventoryController.Inventory.Stash.GetAllAssembledItemsNonAlloc(NativeItemsCache);
        inventoryController.Inventory.QuestStashItems.GetAllAssembledItemsNonAlloc(NativeItemsCache);
        inventoryController.Inventory.QuestRaidItems.GetAllAssembledItemsNonAlloc(NativeItemsCache);
        AllItemsCache.AddRange(NativeItemsCache);
        NativeItemsCache.Clear();
    }

    public static List<Item> GetAllItemsCache()
    {
        return AllItemsCache;
    }
}