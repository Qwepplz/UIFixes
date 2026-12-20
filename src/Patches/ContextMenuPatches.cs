using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using Diz.LanguageExtensions;
using Diz.Utils;
using EFT;
using EFT.Builds;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.UI.Insurance;
using EFT.UI.Ragfair;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using TMPro;
using UnityEngine;

namespace UIFixes;

public static class ContextMenuPatches
{
    private static InsuranceInteractions CurrentInsuranceInteractions = null;
    private static RepairInteractions CurrentRepairInteractions = null;
    private static string CreatedButtonInteractionId = null;

    public static void Enable()
    {
        new ContextMenuNamesPatch().Enable();
        new PositionSubMenuPatch().Enable();

        new DeclareSubInteractionsInventoryPatch().Enable();
        new CreateSubInteractionsInventoryPatch().Enable();

        new DeclareSubInteractionsTradingPatch().Enable();
        new CreateSubInteractionsTradingPatch().Enable();

        new SniffInteractionButtonCreationPatch().Enable();
        new ChangeInteractionButtonCreationPatch().Enable();
        new CleanUpInteractionsPatch().Enable();

        new EnableInsureInnerItemsPatch().Enable();

        new DisableInsureOnUninsurable().Enable();
        new DisableLoadPresetOnBulletsPatch().Enable();


        new OpenWhileSearchingPatch().Enable();

        new ModdingSelectableItemContextPatch().Enable();

        new ContextMenuFontSizePatch().Enable();
    }

    // Update display strings with multiselect multipliers
    public class ContextMenuNamesPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ContextMenuButton), nameof(ContextMenuButton.Show));
        }

        // The way this detects the action is not great, the caption matching the enum string.
        // But it's all I have at this point without doing a lot more work.
        [PatchPostfix]
        public static void Postfix(ContextMenuButton __instance, string caption)
        {
            if (MultiSelect.Count < 1)
            {
                return;
            }

            int count = 0;
            if (caption == EItemInfoButton.Insure.ToString())
            {
                InsuranceCompany insurance = ItemUiContext.Instance.Session.InsuranceCompany;
                count = MultiSelect.ItemContexts.Select(ic => InsuredItem.FindOrCreate(ic.Item))
                    .Count(i => insurance.ItemTypeAvailableForInsurance(i) && !insurance.InsuredItems.Contains(i));

            }
            else if (caption == EItemInfoButton.Repair.ToString())
            {
                count = MultiSelect.InteractionCount(EItemInfoButton.Repair, ItemUiContext.Instance);
            }
            else if (caption == EItemInfoButton.Load.ToString())
            {
                count = MultiSelect.InteractionCount(EItemInfoButton.Load, ItemUiContext.Instance);
            }
            else if (caption == EItemInfoButton.Unload.ToString())
            {
                count = MultiSelect.InteractionCount(EItemInfoButton.Unload, ItemUiContext.Instance);
            }
            else if (caption == EItemInfoButton.Equip.ToString())
            {
                count = MultiSelect.InteractionCount(EItemInfoButton.Equip, ItemUiContext.Instance);
            }
            else if (caption == EItemInfoButton.Unequip.ToString())
            {
                count = MultiSelect.InteractionCount(EItemInfoButton.Unequip, ItemUiContext.Instance);
            }
            else if (caption == EItemInfoButton.LoadAmmo.ToString())
            {
                count = MultiSelect.InteractionCount(EItemInfoButton.LoadAmmo, ItemUiContext.Instance);
            }
            else if (caption == EItemInfoButton.UnloadAmmo.ToString())
            {
                count = MultiSelect.InteractionCount(EItemInfoButton.UnloadAmmo, ItemUiContext.Instance);
            }
            else if (caption == EItemInfoButton.Install.ToString())
            {
                count = MultiSelect.InteractionCount(EItemInfoButton.Install, ItemUiContext.Instance);
            }
            else if (caption == EItemInfoButton.Uninstall.ToString())
            {
                count = MultiSelect.InteractionCount(EItemInfoButton.Uninstall, ItemUiContext.Instance);
            }
            else if (caption == EItemInfoButton.ApplyMagPreset.ToString())
            {
                count = MultiSelect.InteractionCount(EItemInfoButton.ApplyMagPreset, ItemUiContext.Instance);
            }
            else if (caption == EItemInfoButton.Unpack.ToString())
            {
                count = MultiSelect.InteractionCount(EItemInfoButton.Unpack, ItemUiContext.Instance);
            }
            else if (MultiSelect.AreSameTemplate() && caption.StartsWith("ADDOFFER".Localized()))
            {
                count = MultiSelect.Count;
            }

            if (count > 0)
            {
                __instance._text.text += " (x" + count + ")";
            }
        }
    }

    // Turn Repair and Insure into sub-menus (inventory screen)
    public class DeclareSubInteractionsInventoryPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredProperty(typeof(BaseInventoryItemContextInteractions), nameof(BaseInventoryItemContextInteractions.SubInteractions)).GetMethod;
        }

        [PatchPostfix]
        public static void Postfix(BaseInventoryItemContextInteractions __instance, ref Il2CppSystem.Collections.Generic.IEnumerable<EItemInfoButton> __result)
        {
            var submenuOptions = WithInventorySubmenus(__result);

            if (__instance.Item is CompoundItem container && container.Grids.Any())
            {
                var innerContainers = container.GetFirstLevelItems()
                    .Where(i => i != container)
                    .Where(i => i is CompoundItem innerContainer && innerContainer.Grids.Any());
                if (innerContainers.Count() == 1)
                {
                    submenuOptions.Add(EItemInfoButton.Open);
                }
            }

            __result = submenuOptions;
        }
    }

    private static Il2CppSystem.Collections.Generic.List<EItemInfoButton> WithInventorySubmenus(
        Il2CppSystem.Collections.Generic.IEnumerable<EItemInfoButton> interactions)
    {
        var submenuOptions = new Il2CppSystem.Collections.Generic.List<EItemInfoButton>();
        foreach (var interaction in interactions)
        {
            submenuOptions.Add(interaction);
        }

        if (!submenuOptions.Contains(EItemInfoButton.Repair))
        {
            submenuOptions.Add(EItemInfoButton.Repair);
        }

        if (!submenuOptions.Contains(EItemInfoButton.Insure))
        {
            submenuOptions.Add(EItemInfoButton.Insure);
        }

        return submenuOptions;
    }

    // Create the submenu options (inventory screen)
    public class CreateSubInteractionsInventoryPatch : ModulePatch
    {
        private static bool LoadingInsuranceActions = false;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(BaseInventoryItemContextInteractions), nameof(BaseInventoryItemContextInteractions.CreateSubInteractions));
        }

        [PatchPrefix]
        public static bool Prefix(BaseInventoryItemContextInteractions __instance, EItemInfoButton parentInteraction, ISubInteractionsWrapper subInteractionsWrapper)
        {
            // Clear this, since something else should be active (even a different mouseover of the insurance button) 
            LoadingInsuranceActions = false;

            if (parentInteraction == EItemInfoButton.Insure)
            {
                int playerRubles = GetPlayerRubles(__instance.ItemUiContext);

                CurrentInsuranceInteractions = MultiSelect.Active ?
                    new(MultiSelect.ItemContexts.Select(ic => ic.Item), __instance.ItemUiContext, playerRubles) :
                    new(__instance.Item, __instance.ItemUiContext, playerRubles);

                // Because this is async, need to protect against a different subInteractions activating before loading is done
                // This isn't thread-safe at all but now the race condition is a microsecond instead of hundreds of milliseconds.
                LoadingInsuranceActions = true;
                var insuranceInteractions = CurrentInsuranceInteractions;
                insuranceInteractions.LoadAsync(() =>
                {
                    if (LoadingInsuranceActions && ReferenceEquals(CurrentInsuranceInteractions, insuranceInteractions))
                    {
                        LoadingInsuranceActions = false;
                        subInteractionsWrapper.SetSubInteractions(insuranceInteractions.Menu);
                        PositionContextMenuFlyout(subInteractionsWrapper);
                    }
                });

                return false;
            }

            if (parentInteraction == EItemInfoButton.Repair)
            {
                int playerRubles = GetPlayerRubles(__instance.ItemUiContext);

                CurrentRepairInteractions = MultiSelect.Active ?
                    new(MultiSelect.ItemContexts.Select(ic => ic.Item), __instance.ItemUiContext, playerRubles) :
                    new(__instance.Item, __instance.ItemUiContext, playerRubles);

                subInteractionsWrapper.SetSubInteractions(CurrentRepairInteractions.Menu);

                return false;
            }

            if (Settings.OpenAllContextMenu.Value && parentInteraction == EItemInfoButton.Open)
            {
                subInteractionsWrapper.SetSubInteractions(OpenInteractions.Create(__instance.ItemContext, __instance.ItemUiContext));
                return false;
            }

            return true;
        }
    }

    // Give Repair/Insure submenus (trading screen)
    public class DeclareSubInteractionsTradingPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredPropertyGetter(
                typeof(TradingPlayerContextInteractions), nameof(TradingPlayerContextInteractions.SubInteractions));
        }

        [PatchPostfix]
        public static void Postfix(ref Il2CppSystem.Collections.Generic.IEnumerable<EItemInfoButton> __result)
        {
            __result = WithInventorySubmenus(__result);
        }
    }

    // Create submenu options (trading screen)
    public class CreateSubInteractionsTradingPatch : ModulePatch
    {
        private static bool LoadingInsuranceActions = false;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(TradingPlayerContextInteractions), nameof(TradingPlayerContextInteractions.CreateSubInteractions));
        }

        [PatchPrefix]
        public static bool Prefix(
            TradingPlayerContextInteractions __instance,
            EItemInfoButton parentInteraction,
            ISubInteractionsWrapper subInteractionsWrapper)
        {
            // Clear this, since something else should be active (even a different mouseover of the insurance button) 
            LoadingInsuranceActions = false;

            if (parentInteraction == EItemInfoButton.Insure)
            {
                int playerRubles = GetPlayerRubles(__instance.UIContext);

                CurrentInsuranceInteractions = MultiSelect.Active ?
                    new(MultiSelect.ItemContexts.Select(ic => ic.Item), __instance.UIContext, playerRubles) :
                    new(__instance.Item, __instance.UIContext, playerRubles);

                // Because this is async, need to protect against a different subInteractions activating before loading is done
                // This isn't thread-safe at all but now the race condition is a microsecond instead of hundreds of milliseconds.
                LoadingInsuranceActions = true;
                var insuranceInteractions = CurrentInsuranceInteractions;
                insuranceInteractions.LoadAsync(() =>
                {
                    if (LoadingInsuranceActions && ReferenceEquals(CurrentInsuranceInteractions, insuranceInteractions))
                    {
                        LoadingInsuranceActions = false;
                        subInteractionsWrapper.SetSubInteractions(insuranceInteractions.Menu);
                        PositionContextMenuFlyout(subInteractionsWrapper);
                    }
                });

                return false;
            }

            if (parentInteraction == EItemInfoButton.Repair)
            {
                int playerRubles = GetPlayerRubles(__instance.UIContext);

                CurrentRepairInteractions = new(__instance.Item, __instance.UIContext, playerRubles);
                subInteractionsWrapper.SetSubInteractions(CurrentRepairInteractions.Menu);

                return false;
            }

            return true;
        }
    }

    // Grab the interaction ID of the last created button for later use
    public class SniffInteractionButtonCreationPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(InteractionButtonsContainer), nameof(InteractionButtonsContainer.CreateDynamicContextButton));
        }

        [PatchPrefix]
        public static void Prefix(DynamicContextInteraction interaction)
        {
            if (interaction.IsInsuranceInteraction() || interaction.IsRepairInteraction())
            {
                CreatedButtonInteractionId = interaction.Id;
            }
        }

        [PatchPostfix]
        public static void Postfix()
        {
            CreatedButtonInteractionId = null;
        }
    }

    // Set the button interaction of the recently created button
    public class ChangeInteractionButtonCreationPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(InteractionButtonsContainer), nameof(InteractionButtonsContainer.BindButton));
        }

        [PatchPrefix]
        public static void Prefix(SimpleContextMenuButton button)
        {
            if (!String.IsNullOrEmpty(CreatedButtonInteractionId))
            {
                if (InsuranceInteractions.IsInsuranceInteractionId(CreatedButtonInteractionId) && CurrentInsuranceInteractions != null)
                {
                    button.SetButtonInteraction(CurrentInsuranceInteractions.GetButtonInteraction(CreatedButtonInteractionId));
                }
                else if (RepairInteractions.IsRepairInteractionId(CreatedButtonInteractionId) && CurrentRepairInteractions != null)
                {
                    button.SetButtonInteraction(CurrentRepairInteractions.GetButtonInteraction(CreatedButtonInteractionId));
                }
            }
        }
    }

    public class CleanUpInteractionsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(SimpleContextMenu), nameof(SimpleContextMenu.Close));
        }

        [PatchPostfix]
        public static void Postfix(SimpleContextMenu __instance)
        {
            if (__instance != ItemUiContext.Instance?.ContextMenu)
            {
                return;
            }

            CurrentInsuranceInteractions = null;
            CurrentRepairInteractions = null;
            CreatedButtonInteractionId = null;
        }
    }

    // Make Insure check if there are inner items to insure, not just the top item
    public class EnableInsureInnerItemsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemContextInteractionsSwitcher), nameof(ItemContextInteractionsSwitcher.IsInteractive));
        }

        [PatchPrefix]
        public static bool Prefix(ItemContextInteractionsSwitcher __instance, EItemInfoButton button, ref IResult __result)
        {
            if (button != EItemInfoButton.Insure)
            {
                return true;
            }

            IEnumerable<Item> items = MultiSelect.Active ? MultiSelect.ItemContexts.Select(ic => ic.Item) : [__instance._item];
            var insurableItems = __instance._insurance.GetUninsuredItems(items);

            if (insurableItems.Any())
            {
                __result = SuccessfulResult.New;
                return false;
            }

            return true;
        }
    }

    public class DisableInsureOnUninsurable : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemContextInteractionsSwitcher), nameof(ItemContextInteractionsSwitcher.IsActive));
        }

        [PatchPostfix]
        public static void Postfix(ItemContextInteractionsSwitcher __instance, EItemInfoButton button, ref bool __result)
        {
            if (button != EItemInfoButton.Insure || !__result)
            {
                return;
            }

            // This check is taken directly from IsInteractive, why they didn't check this here in IsActive I have no idea
            if (__instance._insurance == null || !__instance._insurance.ItemTypeAvailableForInsurance(__instance._item))
            {
                __result = false;
            }
        }
    }

    // What does Load From Preset mean on a bullet? Remove it
    public class DisableLoadPresetOnBulletsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(MagBuildsStorage), nameof(MagBuildsStorage.TryFindPresetSource));
        }

        [PatchPrefix]
        public static bool Prefix(Item selectedItem, ref Option<Item> __result)
        {
            if (Settings.LoadMagPresetOnBullets.Value)
            {
                return true;
            }

            if (selectedItem is Ammo)
            {
                __result = new MagBuildsStorage.PresetSourceError(selectedItem);
                return false;
            }

            return true;
        }
    }

    // Fix submenus to prefer being on the right. BSG messed up the code that detects the edge case where it should be on the left, and always does it
    public class PositionSubMenuPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(BaseInventoryItemContextInteractions), nameof(BaseInventoryItemContextInteractions.CreateSubInteractions));
        }

        // Existing logic tries to place it on the right, moving to the left if necessary. They didn't do it correctly, so it always goes on the left.
        [PatchPostfix]
        public static void Postfix(ISubInteractionsWrapper subInteractionsWrapper)
        {
            PositionContextMenuFlyout(subInteractionsWrapper);
        }
    }

    public class OpenWhileSearchingPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemUiContext), nameof(ItemUiContext.ShowContextMenu));
        }

        [PatchPrefix]
        public static bool Prefix(
            ItemUiContext __instance,
            ItemContext itemContext,
            Vector2 position)
        {
            if (!Settings.ContextMenuWhileSearching.Value)
            {
                return true;
            }

            // Default impl would have skipped this. Do it anyway
            if (__instance._itemController.SearchController is IPlayerSearchController playerSearchController && playerSearchController.SearchOperations.Any())
            {
                var wrappedInstance = __instance.R();
                wrappedInstance.ItemInfoInteractions = __instance.GetItemContextInteractions(itemContext);

                // Yes, they really special case add-offer here
                if (wrappedInstance.ItemInfoInteractions.AllInteractions.Contains(EItemInfoButton.AddOffer))
                {
                    RagFair ragFair = __instance.Session.RagFair;
                    if (ragFair != null && ragFair.Available)
                    {
                        __instance._contextMenuCustomNames[EItemInfoButton.AddOffer] = string.Format("AddOfferButton{0}/{1}".Localized(null), ragFair.MyOffersCount, ragFair.MaxOffersCount);
                    }
                }

                __instance.ContextMenu.Show(position, wrappedInstance.ItemInfoInteractions, __instance._contextMenuCustomNames, itemContext.Item);
                return false;
            }

            return true;
        }
    }

    public class ModdingSelectableItemContextPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(ModdingSelectableItemContext),
                nameof(ModdingSelectableItemContext.GetItemContextInteractions), [typeof(Il2CppSystem.Action)]);

        [PatchPostfix]
        private static void Postfix(ModdingSelectableItemContext __instance, ContextInteractions<EItemInfoButton> __result)
        {
            if (__result == null || __result.AllInteractions.Contains(EItemInfoButton.AddToWishlist))
            {
                return;
            }

            var context = __result.UIContext;
            var label = nameof(EItemInfoButton.AddToWishlist);
            __result.AddDynamicInteraction("UIFixesModdingWishlist", label,
                (Il2CppSystem.Action)new Action(() => ShowWishlist(context, __instance)), null, null, null);
        }

        private static void ShowWishlist(ItemUiContext context, ModdingSelectableItemContext itemContext)
        {
            Vector2 position = Input.mousePosition;
            context.WaitOneFrame((Il2CppSystem.Action)new Action(() =>
            {
                if (itemContext.Item != null && context.ContextMenu != null)
                {
                    var choices = new WishlistContextInteractions(itemContext, context);
                    context.ContextMenu.Show(position, choices, choices.CustomNames, itemContext.Item);
                }
            }));
        }
    }

    public class ContextMenuFontSizePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(ContextMenuButton), nameof(ContextMenuButton.Show));
        }

        [PatchPostfix]
        public static void Postfix(ContextMenuButton __instance)
        {
            __instance.R().UI.AddDisposable((Il2CppSystem.Action)(Settings.ContextMenuFontSize.Bind(fontSize => __instance._text.fontSize = fontSize)));
        }
    }

    private static void PositionContextMenuFlyout(ISubInteractionsWrapper subInteractions)
    {
        if (subInteractions is not InteractionButtonsContainer buttonsContainer)
        {
            return;
        }

        var wrappedContainer = buttonsContainer.R();
        SimpleContextMenuButton button = wrappedContainer.ContextMenuButton;
        SimpleContextMenu flyoutMenu = wrappedContainer.ContextMenu;

        if (button == null || flyoutMenu == null)
        {
            return;
        }

        PositionContextMenuFlyout(button, flyoutMenu);
    }

    private static void PositionContextMenuFlyout(SimpleContextMenuButton button, SimpleContextMenu flyoutMenu)
    {
        RectTransform buttonTransform = button.RectTransform();
        RectTransform flyoutTransform = flyoutMenu.RectTransform();

        Vector2 leftPosition = flyoutTransform.position; // BSG's code will always put it on the left
        leftPosition = new Vector2((float)Math.Round((double)leftPosition.x), (float)Math.Round((double)leftPosition.y));

        Vector2 size = buttonTransform.rect.size;
        Vector2 rightPosition = size - size * buttonTransform.pivot;
        rightPosition = buttonTransform.TransformPoint(rightPosition);

        // Round vector the way that CorrectPosition does
        rightPosition = new Vector2((float)Math.Round((double)rightPosition.x), (float)Math.Round((double)rightPosition.y));

        if (Settings.ContextMenuOnRight.Value)
        {
            // Try on the right
            flyoutTransform.position = rightPosition;
            flyoutMenu.CorrectPosition();

            // This means CorrectPosition() moved it
            if (!(flyoutTransform.position.x - rightPosition.x).IsZero())
            {
                flyoutTransform.position = leftPosition;
            }
        }
        else
        {
            flyoutTransform.position = leftPosition;
            flyoutMenu.CorrectPosition();

            if (!(flyoutTransform.position.x - leftPosition.x).IsZero())
            {
                flyoutTransform.position = rightPosition;
            }
        }
    }

    private static int GetPlayerRubles(ItemUiContext itemUiContext)
    {
        Stash stash = itemUiContext.R().InventoryController.Inventory.Stash;
        return stash == null ? 0 : InventoryExtension.GetMoneySums(stash.Grid.ContainedItems.Keys)[ECurrencyType.RUB];
    }
}