using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Diz.LanguageExtensions;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

public static class RebindConsumablesPatches
{
    private static readonly EquipmentSlot[] Slots = [EquipmentSlot.Pockets, EquipmentSlot.TacticalVest, EquipmentSlot.Backpack, EquipmentSlot.SecuredContainer, EquipmentSlot.ArmBand];

    [ThreadStatic]
    private static Item _consumedItem;

    private static IntPtr _lastReboundUnbindPtr;

    public static void Enable()
    {
        new ConsumableRemovalPatch().Enable();
        new RebindFoodMedsPatch().Enable();
        new RebindGrenadesPatch().Enable();
        new RebindGrenadesThrowPatch().Enable();
    }

    public class ConsumableRemovalPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(MedEffectHelper), nameof(MedEffectHelper.RemoveItem), [typeof(Item)]);
        }

        [PatchPrefix]
        public static void Prefix(Item item, out Item __state)
        {
            __state = _consumedItem;
            _consumedItem = item;
        }

        [PatchFinalizer]
        public static void Finalizer(Item __state)
        {
            _consumedItem = __state;
        }
    }

    public class RebindFoodMedsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(ItemManipulator), nameof(ItemManipulator.Discard),
                [typeof(Item), typeof(ItemController), typeof(bool), typeof(bool)]);
        }

        [PatchPostfix]
        public static void Postfix(Item item, bool simulate, OperationResult<DiscardResult> __result)
        {
            if (!Settings.RebindConsumables.Value || simulate || !__result.Succeeded ||
                _consumedItem == null || _consumedItem.Pointer != item.Pointer)
            {
                return;
            }

            if (item.TryCast<Meds>() == null && item.TryCast<FoodDrink>() == null)
            {
                return;
            }

            var unbindOperation = __result.Value._unbindResults.FirstOrDefault();
            Rebind(unbindOperation);
        }
    }

    public class RebindGrenadesPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(Player.GrenadeThrowResult), nameof(Player.GrenadeThrowResult.RaiseEvents));
        }

        // This is a grenade specific event emitter that has all the info needed to do this
        [PatchPostfix]
        public static void Postfix(Player.GrenadeThrowResult __instance, CommandStatus status)
        {
            if (!Settings.RebindGrenades.Value || status != CommandStatus.Succeed)
            {
                return;
            }

            var unbindOperation = __instance._discardResult._unbindResults.FirstOrDefault();
            Rebind(unbindOperation);
        }
    }

    // Companion for RebindGrenadesPatch: Player.GrenadeThrowResult.RaiseEvents is AOT-inlined into BaseGrenadeHandsController.ThrowGrenade.
    public class RebindGrenadesThrowPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(
                typeof(Player),
                nameof(Player.ThrowGrenade),
                [typeof(ThrowWeap), typeof(bool), typeof(bool)]);
        }

        [PatchPostfix]
        public static void Postfix(bool simulate, OperationResult<Player.GrenadeThrowResult> __result)
        {
            if (!Settings.RebindGrenades.Value || simulate || !__result.Succeeded)
            {
                return;
            }

            var unbindOperation = __result.Value?._discardResult?._unbindResults?.FirstOrDefault();
            Rebind(unbindOperation);
        }
    }

    private static void Rebind(UnbindResult unbindOperation)
    {
        if (unbindOperation == null || unbindOperation.Pointer == _lastReboundUnbindPtr)
        {
            return;
        }

        _lastReboundUnbindPtr = unbindOperation.Pointer;

        InventoryController controller = unbindOperation._controller;

        // Don't run the rebind on fika remote - the remote client will run this and send the rebind separately
        if (controller.IsObserved())
        {
            return;
        }

        ItemUiContext.Instance.WaitOneFrame((Il2CppSystem.Action)new System.Action(() =>
        {
            List<Item> matchItems = [];
            controller.GetAcceptableItemsDeep(Slots, matchItems, g => g.TemplateId == unbindOperation.Item.TemplateId);

            var nextItem = matchItems.FirstOrDefault(g => controller.IsAtBindablePlace(g));
            if (nextItem != null)
            {
                controller.TryRunNetworkTransaction(BindResult.Run(controller, nextItem, unbindOperation.Index, true), null);
            }
        }));
    }
}