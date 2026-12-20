using System;
using System.Reflection;
using EFT;
using EFT.Hideout;
using EFT.InputSystem;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI;
using EFT.UI.Chat;
using EFT.UI.Ragfair;
using EFT.UI.Utilities.LightScroller;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TranslateResult = EFT.InputSystem.InputNode.ETranslateResult;

namespace UIFixes;

public static class ScrollPatches
{
    public static void Enable()
    {
        ClassInjector.RegisterTypeInIl2Cpp<KeyScrollListener>();

        new EnhanceStashScrollingPatch().Enable();
        new EnchanceTraderStashScrollingPatch().Enable();
        new EnhanceOfferAndMailScrollingPatch().Enable();

        new MouseScrollingSpeedPatch().Enable();
        new LightScrollerSpeedPatch().Enable();

        new EnhanceHideoutScrollingPatch().Enable();
        new EnhanceTaskListScrollingPatch().Enable();
        new OpenLastTaskPatch().Enable();
    }

    private static bool HandlesCommand(ECommand command) => command switch
    {
        ECommand.ScrollToStart or ECommand.ScrollToEnd => Settings.UseHomeEnd.Value,
        ECommand.ScrollPageUp or ECommand.ScrollPageDown => Settings.RebindPageUpDown.Value,
        _ => false
    };

    private static bool Scroll(ScrollRect scrollRect, ECommand command)
    {
        if (scrollRect == null || Plugin.TextboxActive())
        {
            return false;
        }

        switch (command)
        {
            case ECommand.ScrollToStart:
                scrollRect.verticalNormalizedPosition = 1f;
                return true;
            case ECommand.ScrollToEnd:
                scrollRect.verticalNormalizedPosition = 0f;
                return true;
            case ECommand.ScrollPageUp:
            case ECommand.ScrollPageDown:
                if (scrollRect.content == null || scrollRect.content.rect.height <= 0)
                {
                    return false;
                }

                var viewport = scrollRect.viewport;
                var viewHeight = viewport != null ? viewport.rect.height : scrollRect.GetComponent<RectTransform>().rect.height;
                var pageSize = viewHeight / scrollRect.content.rect.height;
                var direction = command == ECommand.ScrollPageUp ? 1 : -1;
                scrollRect.verticalNormalizedPosition = Mathf.Clamp01(scrollRect.verticalNormalizedPosition + direction * pageSize);
                return true;
            default:
                return false;
        }
    }

    private static bool Scroll(LightScroller scroller, ECommand command)
    {
        if (scroller == null || Plugin.TextboxActive())
        {
            return false;
        }

        bool straight = scroller._order == LightScroller.EScrollOrder.Straight;
        switch (command)
        {
            case ECommand.ScrollToStart:
                scroller.SetScrollPosition(straight ? 0f : 1f);
                return true;
            case ECommand.ScrollToEnd:
                scroller.SetScrollPosition(straight ? 1f : 0f);
                return true;
            case ECommand.ScrollPageUp:
            case ECommand.ScrollPageDown:
                var data = new PointerEventData(EventSystem.current)
                {
                    scrollDelta = new Vector2(0f, command == ECommand.ScrollPageUp ? 25f : -25f)
                };
                scroller.OnScroll(data);
                return true;
            default:
                return false;
        }
    }

    public class KeyScrollListener(IntPtr pointer) : MonoBehaviour(pointer)
    {
        private ScrollRect _scrollRect;

        public UnityEvent OnKeyScroll;

        public void Awake()
        {
            _scrollRect = GetComponent<ScrollRect>();
            OnKeyScroll = new UnityEvent();
        }

        public void Update()
        {
            var command = Input.GetKeyDown(KeyCode.Home) ? ECommand.ScrollToStart :
                Input.GetKeyDown(KeyCode.End) ? ECommand.ScrollToEnd :
                Input.GetKeyDown(KeyCode.PageUp) ? ECommand.ScrollPageUp :
                Input.GetKeyDown(KeyCode.PageDown) ? ECommand.ScrollPageDown : default;
            if (HandlesCommand(command) && Scroll(_scrollRect, command))
            {
                OnKeyScroll.Invoke();
            }
        }
    }

    public class EnhanceStashScrollingPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(SimpleStashPanel), nameof(SimpleStashPanel.TranslateCommand), [typeof(ECommand)]);

        [PatchPrefix]
        public static bool Prefix(SimpleStashPanel __instance, ECommand command, ref TranslateResult __result)
        {
            if (!HandlesCommand(command))
            {
                return true;
            }

            if (__instance._itemUiContext?.ContextType == EItemUiContextType.TraderScreen)
            {
                __result = TranslateResult.Ignore;
                return false;
            }

            var scroller = __instance._stashScroll ?? __instance.GetComponentInChildren<ScrollRect>();
            __result = Scroll(scroller, command) ? TranslateResult.Block : TranslateResult.Ignore;
            return false;
        }
    }

    public class EnchanceTraderStashScrollingPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(TraderDealScreen), nameof(TraderDealScreen.TranslateCommand), [typeof(ECommand)]);

        [PatchPrefix]
        public static bool Prefix(TraderDealScreen __instance, ECommand command, ref TranslateResult __result)
        {
            if (!HandlesCommand(command))
            {
                return true;
            }

            var scroller = __instance.TradeMode == ETradeMode.Purchase ? __instance._traderScroll : __instance._stashScroll;
            __result = Scroll(scroller, command) ? TranslateResult.Block : TranslateResult.Ignore;
            return false;
        }
    }

    public class EnhanceOfferAndMailScrollingPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(ScrollInput), nameof(ScrollInput.TryApply), [typeof(LightScroller), typeof(ECommand)]);

        [PatchPrefix]
        public static bool Prefix(LightScroller scroller, ECommand command, ref bool __result)
        {
            if (scroller == null || !HandlesCommand(command))
            {
                return true;
            }

            var offers = scroller.GetComponentInParent<OfferViewList>();
            var messages = scroller.GetComponentInParent<MessagesContainer>();
            if (offers?._scroller != scroller && messages?._scroller != scroller)
            {
                return true;
            }

            __result = Plugin.TextboxActive() || Scroll(scroller, command);
            return false;
        }
    }

    private static void AttachKeyScroller(ScrollRect scrollRect)
    {
        if (scrollRect != null && scrollRect.GetComponent<KeyScrollListener>() == null)
        {
            scrollRect.gameObject.AddComponent<KeyScrollListener>();
        }
    }

    public class EnhanceHideoutScrollingPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(AreaScreenSubstrate), nameof(AreaScreenSubstrate.Awake), Type.EmptyTypes);

        [PatchPostfix]
        public static void Postfix(AreaScreenSubstrate __instance)
        {
            var scrollRect = __instance.transform.Find("Content/CurrentLevel/CurrentContainer/Scrollview")?.GetComponent<ScrollRect>();
            AttachKeyScroller(scrollRect);
        }
    }

    private static int MouseScrollMultiplier() => Settings.UseRaidMouseScrollMulti.Value && Plugin.InRaid()
        ? Settings.MouseScrollMultiInRaid.Value
        : Settings.MouseScrollMulti.Value;

    public class MouseScrollingSpeedPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(ScrollRectNoDrag), nameof(ScrollRectNoDrag.OnScroll), [typeof(PointerEventData)]);

        [PatchPrefix]
        public static void Prefix(PointerEventData data)
        {
            data.scrollDelta *= MouseScrollMultiplier();
        }
    }

    public class LightScrollerSpeedPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(LightScroller), nameof(LightScroller.Scroll), [typeof(float)]);

        [PatchPrefix]
        public static void Prefix(ref float deltaPixels)
        {
            deltaPixels *= MouseScrollMultiplier();
        }
    }

    public class EnhanceTaskListScrollingPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(TasksPanel), nameof(TasksPanel.Show), [typeof(Il2CppSystem.Func<Quest, bool>)]);

        [PatchPostfix]
        public static void Postfix(TasksPanel __instance)
        {
            AttachKeyScroller(__instance._scrollRect);
        }
    }

    public class OpenLastTaskPatch : ModulePatch
    {
        private static string LastQuestId;

        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(NotesTask), nameof(NotesTask.Show), [typeof(Quest), typeof(IEftSession), typeof(InventoryController),
                typeof(QuestController), typeof(NotesTaskDescriptionShort), typeof(FavoriteQuestManager), typeof(bool)]);

        [PatchPostfix]
        public static void Postfix(NotesTask __instance, Quest quest)
        {
            var toggle = __instance.GetComponent<Toggle>();
            var selectionChanged = (UnityAction<bool>)new Action<bool>(open => LastQuestId = open ? quest.Id : null);
            toggle.onValueChanged.AddListener(selectionChanged);
            Il2CppSystem.Action unsubscribe = (Il2CppSystem.Action)new Action(() => toggle.onValueChanged.RemoveListener(selectionChanged));
            __instance.UI.AddDisposable(unsubscribe);
            if (quest.Id == LastQuestId)
            {
                toggle.isOn = true;
            }
        }
    }
}
