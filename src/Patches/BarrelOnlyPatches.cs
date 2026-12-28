using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

public static class BarrelOnlyPatches
{
    public static void Enable()
    {
        new LoadBarrelPatch().Enable();

        new LoadAmmoIsActivePatch().Enable();
        new LoadAmmoIsInteractivePatch().Enable();
        new LoadAmmoSubInteractionsPatch().Enable();
        new UnloadAmmoPatch().Enable();
    }

    public class LoadBarrelPatch : ModulePatch
    {
        public static bool InPatch = false;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(ItemController), nameof(ItemController.LoadMultiBarrelWeapon),
                [typeof(Weapon), typeof(Ammo), typeof(int), typeof(bool)]);
        }

        [PatchPrefix]
        public static bool Prefix(ItemController __instance, Weapon weapon, Ammo ammo, int ammoCount, bool playSound, ref Il2CppSystem.Threading.Tasks.Task<IResult> __result)
        {
            if (InPatch || ammoCount < 1)
            {
                return true;
            }

            int count = Math.Min(ammoCount, weapon.FreeChamberSlotsCount);
            if (count < 1)
            {
                return true;
            }

            __result = LoadBarrels(__instance, weapon, ammo, count, playSound).ToIl2Cpp();
            return false;
        }

        private static async Task<IResult> LoadBarrels(ItemController controller, Weapon weapon, Ammo ammo, int count, bool playSound)
        {
            InPatch = true;
            try
            {
                if (playSound && Singleton<GUISounds>.Instantiated)
                {
                    Singleton<GUISounds>.Instance.PlayUILoadSound();
                }

                if (count == 1)
                {
                    return ammo.Parent?.Container?.ParentItem == weapon
                        ? SuccessfulResult.New
                        : await controller.LoadMultiBarrelWeapon(weapon, ammo, 1, false).AsManaged();
                }

                var serializer = TaskSerializerBase.Attach<LoadTaskSerializer>(ItemUiContext.Instance.gameObject);
                return await serializer.InitializeUntilFailure(Enumerable.Range(0, count),
                    step => controller.LoadMultiBarrelWeapon(weapon, ammo, count - step, false).AsManaged());
            }
            finally
            {
                InPatch = false;
            }
        }

        private class LoadTaskSerializer(System.IntPtr pointer) : TaskSerializerBase(pointer) { }
    }

    public class LoadAmmoIsActivePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemContextInteractionsSwitcher), nameof(ItemContextInteractionsSwitcher.IsActive));
        }

        [PatchPrefix]
        public static bool Prefix(ItemContextInteractionsSwitcher __instance, EItemInfoButton button, ref bool __result)
        {
            if (!Settings.LoadAmmoOnInternalMags.Value)
            {
                return true;
            }

            if (__instance.Gameplay || (button != EItemInfoButton.LoadAmmo && button != EItemInfoButton.UnloadAmmo))
            {
                return true;
            }

            if (__instance.Weapon == null || __instance.Weapon.ReloadMode != Weapon.EReloadMode.OnlyBarrel)
            {
                return true;
            }

            __result = true;
            return false;
        }
    }

    public class LoadAmmoIsInteractivePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemContextInteractionsSwitcher), nameof(ItemContextInteractionsSwitcher.IsInteractive));
        }

        [PatchPrefix]
        public static bool Prefix(ItemContextInteractionsSwitcher __instance, EItemInfoButton button, ref IResult __result)
        {
            if (!Settings.LoadAmmoOnInternalMags.Value)
            {
                return true;
            }

            if (button != EItemInfoButton.LoadAmmo && button != EItemInfoButton.UnloadAmmo)
            {
                return true;
            }

            if (__instance.Weapon == null || __instance.Weapon.ReloadMode != Weapon.EReloadMode.OnlyBarrel)
            {
                return true;
            }

            if (button == EItemInfoButton.LoadAmmo && __instance.Weapon.FreeChamberSlotsCount == 0)
            {
                __result = new FailedResult("InventoryError/You can't load ammo into this item", 0);
                return false;
            }

            if (button == EItemInfoButton.UnloadAmmo && __instance.Weapon.ChamberAmmoCount == 0)
            {
                __result = new FailedResult("InventoryError/You can't unload from this item", 0);
                return false;
            }

            __result = SuccessfulResult.New;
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
            if (parentInteraction != EItemInfoButton.LoadAmmo ||
                __instance.ItemContext.Item is not Weapon weapon ||
                weapon.ReloadMode != Weapon.EReloadMode.OnlyBarrel)
            {
                return true;
            }

            subInteractionsWrapper.SetSubInteractions(new BarrelLoadAmmoInteractions(weapon, __instance.ItemUiContext).Menu);
            return false;
        }

        private sealed class BarrelLoadAmmoInteractions
        {
            public ContextInteractions<EItemInfoButton> Menu { get; }
            private readonly Weapon _weapon;
            private readonly ItemUiContext _itemUiContext;

            public BarrelLoadAmmoInteractions(Weapon weapon, ItemUiContext itemUiContext)
            {
                Menu = DynamicContextInteractions.Create(itemUiContext);
                _weapon = weapon;
                _itemUiContext = itemUiContext;

                var compatibleAmmo = FindCompatibleAmmo();
                if (compatibleAmmo.Count == 0)
                {
                    Menu.AddDynamicInteraction("UIFixesNoCompatibleAmmo", "NoCompatibleAmmo", null, null, null, "NoCompatibleAmmo");
                }

                foreach (var (ammoTemplateId, count) in compatibleAmmo)
                {
                    string nameKey = ammoTemplateId + " Name";
                    string text = string.Format("<b><color=#C6C4B2>{0}</color> <color=#ADB8BC>({1})</color></b>", nameKey.Localized(), count);

                    Menu.AddDynamicInteraction(ammoTemplateId, text, (Il2CppSystem.Action)new Action(() =>
                        LoadAmmo(ammoTemplateId).ToIl2Cpp().HandleExceptions()), null, null, null);
                }
            }

            // BSG never wrote this for barrel-only guns
            private Dictionary<string, int> FindCompatibleAmmo()
            {
                var inventory = _itemUiContext.R().Inventory;

                var ammo = new Il2CppSystem.Collections.Generic.List<Ammo>();
                inventory.Stash.GetAllAssembledItems(ammo);
                inventory.Equipment.GetAllAssembledItems(ammo);

                Dictionary<string, int> results = [];
                foreach (var ammoItem in ammo)
                {
                    if (_itemUiContext.IsAvailable(ammoItem) && CheckCompatability(ammoItem))
                    {
                        if (!results.TryGetValue(ammoItem.TemplateId, out int existingCount))
                        {
                            existingCount = 0;
                        }

                        results[ammoItem.TemplateId] = existingCount + ammoItem.StackObjectsCount;
                    }
                }

                return results;
            }

            private bool CheckCompatability(Ammo ammo)
            {
                return _weapon.Chambers[0].Filters.CheckItemFilter(ammo);
            }

            public async Task LoadAmmo(string ammoTemplateId)
            {
                var inventory = _itemUiContext.R().Inventory;

                // try from stash, then equipment
                if (!await TryLoadFromContainer(inventory.Stash, ammoTemplateId))
                {
                    await TryLoadFromContainer(inventory.Equipment, ammoTemplateId);
                }

                if (Singleton<GUISounds>.Instantiated)
                {
                    Singleton<GUISounds>.Instance.PlayUILoadSound();
                }
            }

            private async Task<bool> TryLoadFromContainer(CompoundItem container, string ammoTemplateId)
            {
                var ammo = new Il2CppSystem.Collections.Generic.List<Ammo>();
                container.GetAllAssembledItems(ammo);

                var matchingAmmo = ammo.Where(a => a.TemplateId == ammoTemplateId && _itemUiContext.IsAvailable(a))
                    .OrderBy(a => a.SpawnedInSession)
                    .ThenBy(a => a.StackObjectsCount);

                var traderController = _itemUiContext.R().ItemController;

                foreach (var ammoItem in matchingAmmo)
                {
                    int stackCount;
                    do
                    {
                        stackCount = ammoItem.StackObjectsCount;
                        if (stackCount == 0)
                        {
                            break;

                        }

                        var operation = _weapon.Apply(traderController, ammoItem, int.MaxValue, true);
                        if (operation.Failed)
                        {
                            return true;
                        }

                        var result = await traderController.TryRunNetworkTransaction(operation).AsManaged();
                        if (result.Failed || _weapon.FreeChamberSlotsCount == 0)
                        {
                            return true;
                        }
                    } while (stackCount != ammoItem.StackObjectsCount);
                }

                return false;
            }

        }
    }

    public class UnloadAmmoPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemUiContext), nameof(ItemUiContext.UnloadAmmo));
        }

        [PatchPrefix]
        public static bool Prefix(ItemUiContext __instance, ItemContext itemContext, ref Il2CppSystem.Threading.Tasks.Task __result)
        {
            if (itemContext.Item is not Weapon weapon || weapon.ReloadMode != Weapon.EReloadMode.OnlyBarrel)
            {
                return true;
            }

            var equipmentBlocked = itemContext.ViewType == EItemViewType.InventoryDuringMatching;

            var taskSerializer = TaskSerializerBase.Attach<UnloadChambersTaskSerializer>(ItemUiContext.Instance.gameObject);
            __result = taskSerializer.Initialize(
                weapon.Chambers,
                c => UnloadChamber(c, __instance._inventoryController, equipmentBlocked)).ToIl2Cpp();

            return false;
        }

        public static async Task UnloadChamber(Slot chamber, InventoryController inventoryController, bool equipmentBlocked)
        {
            if (chamber.ContainedItem is not Ammo ammoItem)
            {
                return;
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


            if (!operation.Failed)
            {
                await inventoryController.TryRunNetworkTransaction(operation).AsManaged();
                Singleton<GUISounds>.Instance.PlayItemSound(ammoItem.ItemSound, EInventorySoundType.drop, false);
            }

            return;
        }

        private class UnloadChambersTaskSerializer(System.IntPtr pointer) : TaskSerializerBase(pointer) { }
    }
}