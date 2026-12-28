using System;
using System.Reflection;
using EFT.HandBook;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.Insurance;
using EFT.UI.Ragfair;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UIFixes;

public static class ConfirmDialogKeysPatches
{
    public static void Enable()
    {
        new DialogWindowPatch().Enable();
        new PaginationWindowPatch().Enable();
        new AcceptQuestChangeWindowPatch().Enable();
        new ItemUiContextWindowPatch().Enable();
        ErrorScreenKeysPatch.EnableInput();
        new AddOfferPatch().Enable();

        new ClickOutPatch().Enable();
        new ClickOutSplitDialogPatch().Enable();
        new ClickOutItemsListPatch().Enable();
        new ClickOutErrorScreenPatch().Enable();
    }

    private static bool ConfirmPressed(DialogWindow<DialogWindowContext> window = null)
    {
        if (!Input.GetKeyDown(KeyCode.Return) && !Input.GetKeyDown(KeyCode.KeypadEnter) && !Input.GetKeyDown(KeyCode.Space))
        {
            return false;
        }

        bool textboxActive = Plugin.TextboxActive();
        var moneyWindow = window?.TryCast<HandoverRagfairMoneyWindow>();
        TMP_InputField quantityField;
        bool processing;
        if (moneyWindow != null)
        {
            quantityField = moneyWindow._inputField;
            processing = moneyWindow._purchaseProcessing;
        }
        else
        {
            var exchangeWindow = window?.TryCast<HandoverExchangeableItemsWindow>();
            if (exchangeWindow == null || exchangeWindow._windowType != EExchangeableWindowType.Ragfair)
            {
                return !textboxActive;
            }

            quantityField = exchangeWindow._inputField;
            processing = exchangeWindow._purchaseProcessing;
        }

        var eventSystem = EventSystem.current;
        var selectedObject = textboxActive && eventSystem != null ? eventSystem.currentSelectedGameObject : null;
        bool ownQuantitySelected = selectedObject != null && quantityField != null &&
            quantityField.isActiveAndEnabled && quantityField.IsInteractable() && selectedObject == quantityField.gameObject;

        return CanConfirmPurchase(textboxActive, ownQuantitySelected, processing, Settings.PurchaseAllKeybind.Value.IsDown());
    }

    internal static bool CanConfirmPurchase(bool textboxActive, bool ownQuantitySelected, bool processing, bool allPressed)
    {
        return !processing && !allPressed && (!textboxActive || ownQuantitySelected);
    }

    private static MethodInfo Target<T>(string name, Type resultType, params Type[] parameterTypes)
    {
        var result = AccessTools.DeclaredMethod(typeof(T), name, parameterTypes);
        if (result is null || result.IsStatic || result.ReturnType != resultType)
        {
            throw new MissingMethodException(typeof(T).FullName, name);
        }

        return result;
    }

    private static void TryConfirm(DialogWindow<DialogWindowContext> window)
    {
        if (!window.isActiveAndEnabled || !window._availableToAccept || !ConfirmPressed(window) ||
            window.TryCast<StashSearchWindow>() != null)
        {
            return;
        }

        var eventSystem = UIEventSystem.Instance;
        if (eventSystem != null && eventSystem.CanProcessWindowInput(window))
        {
            window.Accept();
        }
    }

    public class DialogWindowPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            Target<DialogWindow<DialogWindowContext>>(nameof(DialogWindow<DialogWindowContext>.Update), typeof(void));

        [PatchPostfix]
        public static void Postfix(DialogWindow<DialogWindowContext> __instance)
        {
            if (__instance.TryCast<PaginationWindow>() == null && __instance.TryCast<AcceptQuestChangeWindow>() == null)
            {
                TryConfirm(__instance);
            }
        }
    }

    public class PaginationWindowPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => Target<PaginationWindow>(nameof(PaginationWindow.Update), typeof(void));

        [PatchPostfix]
        public static void Postfix(PaginationWindow __instance) => TryConfirm(__instance);
    }

    public class AcceptQuestChangeWindowPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            Target<AcceptQuestChangeWindow>(nameof(AcceptQuestChangeWindow.Update), typeof(void));

        [PatchPostfix]
        public static void Postfix(AcceptQuestChangeWindow __instance) => TryConfirm(__instance);
    }

    public class ItemUiContextWindowPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => Target<ItemUiContext>(nameof(ItemUiContext.Update), typeof(void));

        [PatchPostfix]
        public static void Postfix(ItemUiContext __instance)
        {
            if (!ConfirmPressed())
            {
                return;
            }

            var split = __instance._splitDialog;
            if (split != null && split.gameObject.activeSelf)
            {
                split.Accept();
            }
            else if (__instance.ItemsListWindow != null && __instance.ItemsListWindow.isActiveAndEnabled)
            {
                __instance.ItemsListWindow.Close();
            }
        }
    }

    public class AddOfferPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => Target<AddOfferWindow>(nameof(AddOfferWindow.Update), typeof(void));

        [PatchPostfix]
        public static void Postfix(AddOfferWindow __instance)
        {
            var addButton = __instance._addOfferButton;
            if (addButton.isActiveAndEnabled && addButton.Interactable && ConfirmPressed())
            {
                __instance.AddOffer();
            }
        }
    }

    public class ClickOutPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => Target<BaseMessageWindow>(
            nameof(BaseMessageWindow.Show), typeof(DialogWindowContext), typeof(string), typeof(string),
            typeof(bool), typeof(float), typeof(bool));

        [PatchPostfix]
        public static void Postfix(BaseMessageWindow __instance)
        {
            if (Settings.ClickOutOfDialogs.Value && __instance.TryCast<MessageWindow>() is { } window)
            {
                var background = window.transform.Find("Firewall ") ?? window.transform.Find("Window/Firewall ");
                AttachClickOut(background, window.UI, window.Close);
            }
        }
    }

    public class ClickOutSplitDialogPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => Target<SplitDialog>(nameof(SplitDialog.Awake), typeof(void));

        [PatchPostfix]
        public static void Postfix(SplitDialog __instance)
        {
            var background = ClickSurface(__instance.transform.Find("Background"));
            if (background != null)
            {
                background.onClick.AddListener((UnityAction)new Action(() =>
                {
                    if (Settings.ClickOutOfDialogs.Value)
                    {
                        __instance._closeButton.onClick.Invoke();
                    }
                }));
            }
        }
    }

    public class ClickOutItemsListPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => Target<ItemsListWindow>(nameof(ItemsListWindow.Show), typeof(void),
            typeof(Il2CppSystem.Collections.Generic.IEnumerable<Item>), typeof(Handbook),
            typeof(InventoryController), typeof(ItemUiContext), typeof(InsuranceCompany));

        [PatchPostfix]
        public static void Postfix(ItemsListWindow __instance)
        {
            if (Settings.ClickOutOfDialogs.Value)
            {
                AttachClickOut(__instance.transform.Find("Firewall "), __instance.UI, __instance.Close);
            }
        }
    }

    public class ClickOutErrorScreenPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => Target<ErrorScreen>(nameof(ErrorScreen.Show), typeof(ErrorWindowContext),
            typeof(string), typeof(string), typeof(float), typeof(ErrorScreen.EButtonType), typeof(bool));

        [PatchPostfix]
        public static void Postfix(ErrorScreen __instance)
        {
            if (Settings.ClickOutOfDialogs.Value)
            {
                AttachClickOut(__instance.transform.Find("Firewall "), __instance.UI, __instance.CloseSilent);
            }
        }
    }

    private static Button ClickSurface(Transform background)
    {
        if (background == null)
        {
            return null;
        }

        var button = background.GetComponent<Button>();
        if (button == null)
        {
            button = background.gameObject.AddComponent<Button>();
        }

        button.transition = Selectable.Transition.None;
        return button;
    }

    private static void AttachClickOut(Transform background, UIParent lifetime, Action close)
    {
        var button = ClickSurface(background);
        if (button != null)
        {
            var listener = (UnityAction)close;
            button.onClick.AddListener(listener);
            Il2CppSystem.Action unsubscribe = (Il2CppSystem.Action)new Action(() => button.onClick.RemoveListener(listener));
            lifetime.AddDisposable(unsubscribe);
        }
    }
}
