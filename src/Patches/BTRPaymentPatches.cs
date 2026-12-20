using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using NativeSlots = Il2CppSystem.Collections.Generic.IReadOnlyList<EFT.InventoryLogic.Slot>;

namespace UIFixes;

public static class BTRPaymentPatches
{
    public static void Enable() => new PaymentSlotsPatch().Enable();

    public class PaymentSlotsPatch : ModulePatch
    {
        private static readonly EquipmentSlot[] PaymentSlots = [EquipmentSlot.Backpack, EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.SecuredContainer];

        private sealed record PaymentState(InventoryEquipment Equipment, NativeSlots Slots);

        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(ItemManipulator), nameof(ItemManipulator.PurchaseTraderService),
                [typeof(ETraderServiceType), typeof(string), typeof(QuestController), typeof(InventoryController), typeof(bool), typeof(bool)]);

        [PatchPrefix]
        private static void Prefix(ETraderServiceType serviceType, InventoryController inventoryController, out PaymentState __state)
        {
            __state = null;
            if (serviceType is not (ETraderServiceType.BtrItemsDelivery or ETraderServiceType.PlayerTaxi or ETraderServiceType.BtrBotCover))
            {
                return;
            }

            var equipment = inventoryController.Inventory.Equipment;
            var slots = new Il2CppSystem.Collections.Generic.List<Slot>();
            foreach (var slot in PaymentSlots)
            {
                slots.Add(equipment.GetSlot(slot));
            }

            __state = new PaymentState(equipment, equipment._paymentSlots);
            equipment._paymentSlots = slots;
        }

        [PatchFinalizer]
        private static void Finalizer(PaymentState __state)
        {
            if (__state != null)
            {
                __state.Equipment._paymentSlots = __state.Slots;
            }
        }
    }
}
