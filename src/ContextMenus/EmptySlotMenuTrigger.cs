using System;
using System.Reflection;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.EventSystems;

namespace UIFixes;

public class EmptySlotMenuTrigger(IntPtr pointer) : MonoBehaviour(pointer),
    IPointerClickHandler, IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler
{
    private Slot _slot;
    private ItemUiContext _uiContext;
    private bool _hovered;

    internal static void EnablePatches()
    {
        ClassInjector.RegisterTypeInIl2Cpp<EmptySlotMenuTrigger>(new RegisterTypeOptions
        {
            Interfaces = new Il2CppInterfaceCollection(new[]
            {
                typeof(IPointerClickHandler), typeof(IPointerDownHandler), typeof(IPointerUpHandler),
                typeof(IPointerEnterHandler), typeof(IPointerExitHandler)
            })
        });
        new SlotGraphicsPatch().Enable();
        new ModSlotShowPatch().Enable();
        new SlotClosePatch().Enable();
    }

    private static void UpdateTrigger(SlotView view, Slot slot, ItemUiContext uiContext)
    {
        var trigger = view.GetComponent<EmptySlotMenuTrigger>();
        if (slot == null || slot.ContainedItem != null)
        {
            if (trigger != null)
            {
                trigger._slot = null;
                trigger._uiContext = null;
                trigger.enabled = false;
            }

            return;
        }

        if (trigger == null)
        {
            trigger = view.gameObject.AddComponent<EmptySlotMenuTrigger>();
        }

        trigger._slot = slot;
        trigger._uiContext = uiContext;
        trigger.enabled = true;
    }

    public void Update()
    {
        if (_hovered && !Plugin.TextboxActive() && Settings.LinkedSearchKeyBind.Value.IsDown() &&
            EmptySlotMenu.Search(_slot, _uiContext))
        {
            _hovered = false;
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (enabled && eventData.button == PointerEventData.InputButton.Right)
        {
            EmptySlotMenu.Show(_slot, _uiContext, eventData.position);
        }
    }

    public void OnPointerDown(PointerEventData eventData) { }
    public void OnPointerUp(PointerEventData eventData) { }
    public void OnPointerEnter(PointerEventData eventData) => _hovered = true;
    public void OnPointerExit(PointerEventData eventData) => _hovered = false;
    public void OnDisable() => _hovered = false;

    private class SlotGraphicsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(SlotView), nameof(SlotView.SetSlotGraphics), [typeof(bool), typeof(bool)]);

        [PatchPostfix]
        private static void Postfix(SlotView __instance, bool fullSlot) =>
            UpdateTrigger(__instance, fullSlot ? null : __instance.Slot, __instance.ItemUiContext);
    }

    private class ModSlotShowPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(ModSlotView), nameof(ModSlotView.Show), [typeof(Slot), typeof(ItemContext), typeof(ItemController), typeof(ItemUiContext)]);

        [PatchPostfix]
        private static void Postfix(ModSlotView __instance, Slot slot, ItemUiContext itemUiContext) =>
            UpdateTrigger(__instance, slot, itemUiContext);
    }

    private class SlotClosePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(SlotView), nameof(SlotView.Close), Type.EmptyTypes);

        [PatchPostfix]
        private static void Postfix(SlotView __instance) => UpdateTrigger(__instance, null, null);
    }
}