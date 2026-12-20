using System;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.Ragfair;
using UnityEngine;

namespace UIFixes;

internal static class EmptySlotMenu
{
    private const string InteractionKey = nameof(EItemInfoButton.LinkedSearch);

    private static bool IsAvailable(Slot slot, ItemUiContext uiContext)
    {
        return Settings.EnableSlotSearch.Value && slot != null && slot.ContainedItem == null &&
            uiContext != null && !Plugin.InRaid() &&
            uiContext.ContextType is EItemUiContextType.TraderScreen or EItemUiContextType.InventoryScreen
                or EItemUiContextType.RagfairScreen or EItemUiContextType.Hideout or EItemUiContextType.TransferItemsScreen &&
            uiContext.Session?.RagFair != null;
    }

    public static void Show(Slot slot, ItemUiContext uiContext, Vector2 position)
    {
        if (!IsAvailable(slot, uiContext))
        {
            return;
        }

        var ragfair = uiContext.Session.RagFair;
        var interactions = new ContextInteractions<EItemInfoButton>(uiContext);
        Il2CppSystem.Action search = (Il2CppSystem.Action)new Action(() =>
        {
            uiContext.ContextMenu.Close();
            Search(slot, uiContext);
        });
        interactions.AddDynamicInteraction(InteractionKey, InteractionKey, search, null, null,
            ragfair.Disabled ? ragfair.GetFormattedStatusDescription() : null);
        uiContext.ContextMenu.Show(position, interactions, uiContext._contextMenuCustomNames, slot.ParentItem);
    }

    public static bool Search(Slot slot, ItemUiContext uiContext)
    {
        if (!IsAvailable(slot, uiContext) || uiContext.Session.RagFair.Disabled)
        {
            return false;
        }

        var searchId = slot.ParentItem.TemplateId + ":" + slot.ID;
        uiContext.ExternalRagfairSearch(new RagfairSearch(EFilterType.LinkedSearch, searchId, true));
        return true;
    }
}
