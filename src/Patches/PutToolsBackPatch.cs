using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using JsonType;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

public class PutToolsBackPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        var target = AccessTools.DeclaredMethod(typeof(ProfileUpdatesHandler),
            nameof(ProfileUpdatesHandler.ManageNewItems), [typeof(Il2CppReferenceArray<FlatItem>)]);
        if (target is null || target.IsStatic || target.ReturnType != typeof(void))
        {
            throw new MissingMethodException("EFT.ProfileUpdatesHandler", "void ManageNewItems(Il2CppReferenceArray<FlatItem>)");
        }

        return target;
    }

    [PatchPrefix]
    public static void Prefix(ProfileUpdatesHandler __instance, ref Il2CppReferenceArray<FlatItem> newItems)
    {
        var inventory = __instance._profile.Inventory;
        var stash = inventory?.Stash;
        if (newItems.Length == 0 || stash == null)
        {
            return;
        }

        var knownContainers = new HashSet<MongoID>(newItems.Select(item => item._id));
        foreach (var root in new Item[] { stash, inventory.Equipment, inventory.QuestRaidItems, inventory.QuestStashItems, inventory.SortingTable })
        {
            if (root != null)
            {
                knownContainers.Add(root.Id);
            }
        }

        foreach (var areaStash in inventory.HideoutAreaStashes.Values)
        {
            knownContainers.Add(areaStash.Id);
        }

        var candidates = newItems.Where(item => item.parentId.HasValue && !knownContainers.Contains(item.parentId.Value)).ToArray();
        if (candidates.Length == 0)
        {
            return;
        }

        var handled = new HashSet<MongoID>();
        var stashItems = stash.GetNotMergedItems().ToList();
        var tree = __instance._itemFactory.FlatItemsToTree(new Il2CppReferenceArray<FlatItem>(candidates), true, null);
        foreach (var flat in candidates)
        {
            var parent = stashItems.FirstOrDefault(item => (MongoID)item.Id == flat.parentId.Value);
            if (parent is not ContainerCollection container ||
                container.GetContainer(flat.slotId) is not Grid grid ||
                !tree.Items.TryGetValue(flat._id, out var item) || item.CurrentAddress != null)
            {
                continue;
            }

            var location = ItemDeserializer.CreateItemLocation<LocationInGrid>(flat.location);
            var address = new Grid.ProtectedGridItemAddress(grid, location);
            var operation = ItemManipulator.Add(item, address, __instance._inventoryController, false);
            if (!operation.Succeeded)
            {
                continue;
            }

            handled.Add(flat._id);
            operation.Value.RaiseEvents(__instance._inventoryController, CommandStatus.Begin);
            operation.Value.RaiseEvents(__instance._inventoryController, CommandStatus.Succeed);
        }

        if (handled.Count > 0)
        {
            newItems = new Il2CppReferenceArray<FlatItem>(newItems.Where(item => !handled.Contains(item._id)).ToArray());
        }
    }
}
