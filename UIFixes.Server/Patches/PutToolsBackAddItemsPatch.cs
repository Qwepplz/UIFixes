using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Inventory;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;

namespace UIFixes.Server;

[Injectable]
public class PutToolsBackAddItemsPatch : AbstractPatch
{
    private static ISptLogger<PutToolsBackAddItemsPatch> Logger;
    private static ItemHelper ItemHelper;
    private static ProfileDataHelper ProfileDataHelper;
    private static ICloner Cloner;
    private static HttpResponseUtil HttpResponseUtil;

    public PutToolsBackAddItemsPatch(
        ISptLogger<PutToolsBackAddItemsPatch> logger,
        ItemHelper itemHelper,
        ProfileDataHelper profileDataHelper,
        ICloner cloner,
        HttpResponseUtil httpResponseUtil)
    {
        Logger = logger;
        ItemHelper = itemHelper;
        ProfileDataHelper = profileDataHelper;
        Cloner = cloner;
        HttpResponseUtil = httpResponseUtil;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.DeclaredMethod(
            typeof(InventoryHelper), nameof(InventoryHelper.AddItemToStash),
            [typeof(MongoId), typeof(AddItemDirectRequest), typeof(PmcData), typeof(ItemEventRouterResponse)]);
    }

    [PatchPrefix]
    public static bool Prefix(
        InventoryHelper __instance, MongoId sessionId, AddItemDirectRequest request,
        PmcData pmcData, ItemEventRouterResponse output, out MongoId? __state)
    {
        __state = null;
        if (request.ItemWithModsToAdd is not { Count: > 0 } items)
        {
            return true;
        }

        var profileId = pmcData.Id.Value;
        var tool = items[0];
        var profileData = ProfileDataHelper.GetProfileData(profileId);
        if (!profileData.OriginalToolLocations.TryGetValue(tool.Id, out var originalLocation))
        {
            return true;
        }

        __state = tool.Id;
        if (pmcData.Inventory.QuestStashItems.HasValue && __instance.BelongsInQuestStash(tool.Template))
        {
            return true;
        }

        var itemsToReturn = Cloner.Clone(items);
        try
        {
            if (!TryRestoreTool(__instance, originalLocation, itemsToReturn, pmcData))
            {
                return true;
            }

            SetFindInRaidStatusForItem(ItemHelper, itemsToReturn, request.FoundInRaid ?? false);
            RemoveTraderRagfairRelatedUpdProperties(itemsToReturn[0].Upd);
        }
        catch (Exception ex)
        {
            Logger.Error("UIFixes: Failed to put tool back, falling back to default behavior", ex);
            return true;
        }

        try
        {
            request.Callback?.Invoke((int)(itemsToReturn[0].Upd.StackObjectsCount ?? 0));
        }
        catch (Exception ex)
        {
            HttpResponseUtil.AppendErrorToOutput(output, ex.Message);
            Logger.Error("UIFixes: Tool return callback failed", ex);
            return false;
        }

        output.ProfileChanges[sessionId].Items.NewItems.AddRange(itemsToReturn);
        pmcData.Inventory.Items.AddRange(itemsToReturn);
        return false;
    }

    [PatchPostfix]
    public static void Postfix(PmcData pmcData, MongoId? __state)
    {
        if (__state is not { } toolId || !pmcData.Inventory.Items.Any(item => item.Id == toolId))
        {
            return;
        }

        try
        {
            var profileId = pmcData.Id.Value;
            var profileData = ProfileDataHelper.GetProfileData(profileId);
            if (profileData.OriginalToolLocations.Remove(toolId))
            {
                ProfileDataHelper.SaveProfileData(profileId);
            }
        }
        catch (Exception ex)
        {
            Logger.Error("UIFixes: Failed to clear the returned tool location", ex);
        }
    }

    private static bool TryRestoreTool(InventoryHelper inventory, Location original, List<Item> items, PmcData pmcData)
    {
        if (original.Position is not { X: int x, Y: int y } position)
        {
            var gridMap = FindGridFS2DForItems(inventory, original.ParentId, original.SlotId, items, pmcData, out var slotId);
            if (gridMap == null)
            {
                return false;
            }

            var placed = inventory.PlaceItemInContainer(gridMap, items, original.ParentId, slotId);
            return placed.Success == true && items[0].ParentId == original.ParentId;
        }

        var container = pmcData.Inventory.Items.Find(item => item.Id == original.ParentId);
        if (container == null)
        {
            return false;
        }

        var (found, containerTemplate) = ItemHelper.GetItem(container.Template);
        var grid = found ? containerTemplate?.Properties?.Grids?.FirstOrDefault(itemGrid => itemGrid.Name == original.SlotId) : null;
        if (grid == null)
        {
            return false;
        }

        var contents = pmcData.Inventory.Items.Where(item => item.ParentId == original.ParentId && item.SlotId == original.SlotId);
        var occupied = inventory.GetContainerMap(grid.Properties.CellsH.Value, grid.Properties.CellsV.Value, contents, original.ParentId);
        var tool = items[0];
        var (width, height) = inventory.GetItemSize(tool.Template, tool.Id, items);
        if (position.R == ItemRotation.Vertical)
        {
            (width, height) = (height, width);
        }

        if (x < 0 || y < 0 || x + width > occupied.GetLength(1) || y + height > occupied.GetLength(0))
        {
            return false;
        }

        for (int row = y; row < y + height; row++)
        {
            for (int column = x; column < x + width; column++)
            {
                if (occupied[row, column] != 0)
                {
                    return false;
                }
            }
        }

        tool.ParentId = original.ParentId;
        tool.SlotId = original.SlotId;
        tool.Location = new ItemLocationOrIndex(position with { });
        return true;
    }

    private static int[,] FindGridFS2DForItems(
        InventoryHelper inventoryHelper,
        string containerId,
        string startingGrid,
        List<Item> items,
        PmcData pmcData,
        out string gridName)
    {
        gridName = null;

        var container = pmcData.Inventory.Items.Find(i => i.Id == containerId);
        if (container == null)
        {
            return null;
        }

        var (found, containerTemplate) = ItemHelper.GetItem(container.Template);
        if (!found || containerTemplate == null)
        {
            return null;
        }

        var grids = containerTemplate.Properties.Grids.ToList(); // IEnumerable isn't really appropriate for grids...

        var originalGridIndex = grids.FindIndex(g => g.Name == startingGrid);
        if (originalGridIndex < 0)
        {
            originalGridIndex = 0;
        }

        // Loop through grids, starting from the original grid
        for (int gridIndex = originalGridIndex; gridIndex < grids.Count + originalGridIndex; gridIndex++)
        {
            var grid = grids[gridIndex % grids.Count];
            var gridItems = pmcData.Inventory.Items.Where(i => i.ParentId == containerId && i.SlotId == grid.Name);

            var containerFS2D = inventoryHelper.GetContainerMap(
                grid.Properties.CellsH.Value,
                grid.Properties.CellsV.Value,
                gridItems,
                containerId);

            // will change the array so clone it
            if (inventoryHelper.CanPlaceItemInContainer(Cloner.Clone(containerFS2D), items))
            {
                gridName = grid.Name;
                return containerFS2D;
            }
        }

        return null;
    }

    // Copied from InventoryHelper.SetFindInRaidStatusForItem
    private static void SetFindInRaidStatusForItem(ItemHelper itemHelper, IEnumerable<Item> itemWithChildren, bool foundInRaid)
    {
        foreach (var item in itemWithChildren)
        {
            // Ensure item has upd object
            item.AddUpd();

            // Ammo / currency can NEVER be FiR or have a 'SpawnedInSession' property
            item.Upd.SpawnedInSession = itemHelper.IsOfBaseclass(item.Template, BaseClasses.AMMO) ? null : foundInRaid;
        }
    }

    // Copied from InventoryHelper.RemoveTraderRagfairRelatedUpdProperties
    private static void RemoveTraderRagfairRelatedUpdProperties(Upd upd)
    {
        if (upd.UnlimitedCount is not null)
        {
            upd.UnlimitedCount = null;
        }

        if (upd.BuyRestrictionCurrent is not null)
        {
            upd.BuyRestrictionCurrent = null;
        }

        if (upd.BuyRestrictionMax is not null)
        {
            upd.BuyRestrictionMax = null;
        }
    }
}
