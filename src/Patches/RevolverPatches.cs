using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Comfort.Common;
using Diz.LanguageExtensions;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

public static class RevolverPatches
{
    public static void Enable()
    {
        new CylinderMagApplyPatch().Enable();
        new CylinderMagApplyWithoutRestrictionsPatch().Enable();

        new LoadCylinderPatch().Enable();
        new UnloadCylinderPatch().Enable();

        new IsInteractivePatch().Enable();
        new LoadAmmoSubInteractionsPatch().Enable();
        new DisablePresetPatch().Enable();
    }

    public class CylinderMagApplyPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(CylinderMagazine), nameof(CylinderMagazine.Apply));
        }

        [PatchPrefix]
        public static bool Prefix(CylinderMagazine __instance, ItemController itemController, Item item, int count, bool simulate, ref OperationResult __result)
        {
            if (item is Ammo ammo && InternalMagPatches.IsLoadingAmmo(__instance, ammo))
            {
                __result = __instance.ApplyWithoutRestrictions(itemController, ammo, count, simulate);
                return false;
            }

            __result = __instance.ApplyItem(itemController, item, count, simulate);
            return false;
        }
    }

    public class CylinderMagApplyWithoutRestrictionsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(CylinderMagazine), nameof(CylinderMagazine.ApplyWithoutRestrictions));
        }

        [PatchPrefix]
        public static bool Prefix(CylinderMagazine __instance, ItemController itemController, Ammo ammo, int count, bool simulate, ref OperationResult __result)
        {
            var result = __instance.ApplyItemBase(itemController, ammo, count, simulate);
            __result = result.Succeeded ? result : result.Error;
            return false;
        }
    }

    public class LoadCylinderPatch : ModulePatch
    {
        public static bool InPatch = false;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(
                typeof(ItemController),
                nameof(ItemController.LoadMagazine),
                [typeof(Ammo), typeof(Magazine), typeof(int), typeof(bool)]);
        }

        [PatchPrefix]
        public static bool Prefix(
            ItemController __instance,
            Ammo ammo,
            Magazine magazine,
            int loadCount,
            bool ignoreRestrictions,
            ref Il2CppSystem.Threading.Tasks.Task<IResult> __result)
        {
            if (InPatch || loadCount < 1 || magazine is not CylinderMagazine cylinder)
            {
                return true;
            }

            int count = Math.Min(loadCount, cylinder.MaxCount - cylinder.Count);
            if (count < 1)
            {
                return true;
            }

            __result = LoadCylinder(__instance, ammo, magazine, count, ignoreRestrictions).ToIl2Cpp();
            return false;
        }

        private static async Task<IResult> LoadCylinder(ItemController controller, Ammo ammo, Magazine magazine, int count, bool ignoreRestrictions)
        {
            InPatch = true;
            try
            {
                if (Singleton<GUISounds>.Instantiated)
                {
                    Singleton<GUISounds>.Instance.PlayUILoadSound();
                }

                if (count == 1)
                {
                    return ammo.Parent?.Container?.ParentItem == magazine
                        ? SuccessfulResult.New
                        : await controller.LoadMagazine(ammo, magazine, 1, ignoreRestrictions).AsManaged();
                }

                var serializer = TaskSerializerBase.Attach<LoadTaskSerializer>(ItemUiContext.Instance.gameObject);
                return await serializer.InitializeUntilFailure(Enumerable.Range(0, count),
                    step => controller.LoadMagazine(ammo, magazine, count - step, ignoreRestrictions).AsManaged());
            }
            finally
            {
                InPatch = false;
            }
        }

        private class LoadTaskSerializer(System.IntPtr pointer) : TaskSerializerBase(pointer) { }
    }

    public class UnloadCylinderPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(InventoryController), nameof(InventoryController.UnloadMagazine));
        }

        [PatchPrefix]
        public static bool Prefix(InventoryController __instance, Magazine magazine, bool equipmentBlocked, ref Il2CppSystem.Threading.Tasks.Task<IResult> __result)
        {
            if (magazine is not CylinderMagazine cylinder)
            {
                return true;
            }

            __result = UnloadCylinder(__instance, cylinder, equipmentBlocked).ToIl2Cpp();
            return false;
        }

        private class UnloadCamorasTaskSerializer(System.IntPtr pointer) : TaskSerializerBase(pointer) { }

        private static Task<IResult> UnloadCylinder(InventoryController controller, CylinderMagazine cylinder, bool equipmentBlocked)
        {
            var serializer = TaskSerializerBase.Attach<UnloadCamorasTaskSerializer>(ItemUiContext.Instance.gameObject);
            return serializer.InitializeUntilFailure(cylinder.Camoras.Where(camora => camora.ContainedItem is Ammo),
                camora => UnloadCamora(controller, camora, equipmentBlocked));
        }

        private static async Task<IResult> UnloadCamora(InventoryController inventoryController, Slot camora, bool equipmentBlocked)
        {
            if (camora.ContainedItem is not Ammo ammoItem)
            {
                return SuccessfulResult.New;
            }

            var destinations = new Il2CppSystem.Collections.Generic.List<CompoundItem>();
            if (!equipmentBlocked)
            {
                destinations.Add(inventoryController.Inventory.Equipment);
            }

            if (inventoryController.Inventory.Stash != null)
            {
                destinations.Add(inventoryController.Inventory.Stash);
            }

            var operation = ItemManipulator.QuickFindAppropriatePlace(
                ammoItem,
                inventoryController,
                destinations,
                ItemManipulator.EMoveItemOrder.UnloadAmmo,
                true);

            if (operation.Failed)
            {
                return operation.ToResult();
            }

            var result = await inventoryController.TryRunNetworkTransaction(operation).AsManaged();
            if (result.Succeed)
            {
                Singleton<GUISounds>.Instance.PlayItemSound(ammoItem.ItemSound, EInventorySoundType.drop, false);
            }

            return result;
        }
    }

    public class IsInteractivePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemContextInteractionsSwitcher), nameof(ItemContextInteractionsSwitcher.IsInteractive));
        }

        [PatchPrefix]
        public static bool Prefix(ItemContextInteractionsSwitcher __instance, EItemInfoButton button, ref IResult __result)
        {
            return button switch
            {
                EItemInfoButton.LoadAmmo => LoadAmmoIsInteractive(__instance, ref __result),
                EItemInfoButton.UnloadAmmo => UnloadAmmoIsInteractive(__instance, ref __result),
                _ => true,
            };
        }

        private static bool LoadAmmoIsInteractive(ItemContextInteractionsSwitcher context, ref IResult result)
        {
            if (context.PlayerBusy)
            {
                result = new FailedResult("Inventory/PlayerIsBusy", 0);
                return false;
            }

            if (context._item is Magazine && context._item.Parent.Container is Slot)
            {
                result = new FailedResult("InventoryError/You can't load ammo into an installed magazine", 0);
                return false;
            }

            var magazine = context.Weapon != null ? context.Weapon.GetCurrentMagazine() : context._item as Magazine;
            if (magazine is CylinderMagazine cylinder)
            {
                result = cylinder.Count < cylinder.MaxCount ?
                    SuccessfulResult.New :
                    new FailedResult("InventoryError/You can't load ammo into this item", 0);
                return false;
            }
            else if (magazine != null && context.Weapon != null && context.Weapon.SupportsInternalReload)
            {
                result = magazine.Cartridges.Count < magazine.Cartridges.MaxCount ?
                    SuccessfulResult.New :
                    new FailedResult("InventoryError/You can't load ammo into this item", 0);
                return false;
            }

            return true;
        }

        private static bool UnloadAmmoIsInteractive(ItemContextInteractionsSwitcher context, ref IResult result)
        {
            if (context.PlayerBusy)
            {
                result = new FailedResult("Inventory/PlayerIsBusy", 0);
                return false;
            }

            if (context._item is Magazine && context._item.Parent.Container is Slot)
            {
                result = new FailedResult("InventoryError/You can't unload ammo from an installed magazine", 0);
                return false;
            }

            CylinderMagazine cylinder = context._item as CylinderMagazine ?? context.Weapon?.GetCurrentMagazine() as CylinderMagazine;
            if (cylinder == null)
            {
                return true;
            }

            result = cylinder.Camoras.Any(c => c.ContainedItem != null)
                ? SuccessfulResult.New
                : new FailedResult("InventoryError/You can't unload from this item", 0);

            return false;
        }
    }

    public class LoadAmmoSubInteractionsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(BaseInventoryItemContextInteractions), nameof(BaseInventoryItemContextInteractions.CreateSubInteractions));
        }

        [PatchPrefix]
        public static bool Prefix(BaseInventoryItemContextInteractions __instance, EItemInfoButton parentInteraction, ISubInteractionsWrapper subInteractionsWrapper)
        {
            if (parentInteraction != EItemInfoButton.LoadAmmo || __instance.ItemContext.Item is not Weapon weapon || !weapon.SupportsInternalReload)
            {
                return true;
            }

            Magazine magazine = weapon.GetCurrentMagazine();
            subInteractionsWrapper.SetSubInteractions(new LoadMagContextInteractions(magazine, __instance.ItemContext, __instance.ItemUiContext));
            return false;
        }
    }

    // Presets fundamentally don't know how to apply to cylinders and I ain't doing that
    public class DisablePresetPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemContextInteractionsSwitcher), nameof(ItemContextInteractionsSwitcher.IsActive));
        }

        [PatchPostfix]
        public static void Postfix(ItemContextInteractionsSwitcher __instance, EItemInfoButton button, ref bool __result)
        {
            if (button == EItemInfoButton.ApplyMagPreset && __instance.Weapon is Revolver)
            {
                __result = false;
            }
        }
    }
}