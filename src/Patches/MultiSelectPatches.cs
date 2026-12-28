using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Comfort.Common;
using Diz.LanguageExtensions;
using EFT;
using EFT.Communications;
using EFT.InventoryLogic;
using EFT.InventoryLogic.Operations;
using EFT.Trading;
using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.UI.Insurance;
using EFT.UI.Ragfair;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
using SPTushonka.Reflection.Utils;
using UnityEngine;
using Grid = EFT.InventoryLogic.Grid;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UIFixes;

public static class MultiSelectPatches
{
    // Used to prevent infinite recursion of CanAccept/AcceptItem
    private static bool InPatch = false;

    // Keep track of preview images when dragging
    private static readonly List<Image> Previews = [];

    // Point that various QuickFindPlace overrides should start at
    private static GridItemAddress FindOrigin = null;
    private static bool FindVerticalFirst = false;

    // Prevents QuickFind from attempting a merge
    public static bool DisableMerge = false;

    // Prevents quick moves from considering the current container
    public static bool IgnoreItemParent = false;

    private static bool DisableMagnify = false; // Causes issues during multi drag

    private static readonly Color ValidMoveColor = new(0.06f, 0.38f, 0.06f, 0.57f);

    public static void Enable()
    {
        new MultiSelectItemContext.CanQuickMovePatch().Enable();
        // Initialization
        new InitializeCommonUIPatch().Enable();
        new InitializeMenuUIPatch().Enable();

        // Selection
        new SelectOnMouseDownPatch().Enable();
        new DeselectOnTradingItemViewClickPatch().Enable();
        new HandleItemViewInitPatch().Enable();
        new HandleItemViewKillPatch().Enable();
        new BeginDragPatch().Enable();
        new EndDragPatch().Enable();
        new DraggedItemViewKillPatch().Enable();
        new DeselectOnLockPatch().Enable();
        new SelectAllPatch().Enable();

        // Workarounds
        new DisableSplitPatch().Enable();
        new DisableSplitTargetPatch().Enable();
        new DisableMagnifyPatch().Enable();
        new MoveOperationDontForgetAboutPinsPatch().Enable();
        new RememberPinOperationsPatch().Enable();

        // Actions
        new ItemViewClickPatch().Enable();
        new ContextActionsPatch().Enable();
        new MoreContextActionsPatch().Enable();
        new ContextActionsInteractivePatch().Enable();
        new AddOfferPatch().Enable();
        new StopProcessesPatch().Enable();

        // GridView
        GridViewCanAcceptPatch.RegisterError();
        new GridViewCanAcceptPatch().Enable();
        new GridViewAcceptItemPatch().Enable();
        new GridViewDisableHighlightPatch().Enable();
        new GridViewClearTooltipPatch().Enable();

        // SlotView
        new SlotViewCanAcceptPatch().Enable();
        new SlotViewAcceptItemPatch().Enable();

        // Bullets are special
        new LoadMagazinePatch().Enable();
        new LoadWeaponWithAmmoPatch().Enable();
        new LoadMultiBarrelWeaponPatch().Enable();

        // TradingTableGridView
        new TradingTableCanAcceptPatch().Enable();
        new TradingTableAcceptItemPatch().Enable();
        new TradingTableGetHighlightColorPatch().Enable();

        // Various location finding
        new FindSpotKeepRotationPatch().Enable();
        new FindPlaceToPutPatch().Enable();
        new AdjustQuickFindFlagsPatch().Enable();
        new ReorderContainersPatch().Enable();
        new AllowFindSameSpotPatch().Enable();

        // Cylinders
        new ReloadCylinderPatch().Enable();
    }

    public class InitializeCommonUIPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(CommonUI), nameof(CommonUI.Awake));
        }

        [PatchPostfix]
        public static void Postfix(CommonUI __instance)
        {
            Settings.EnableMultiSelect.Bind(enabled =>
            {
                if (enabled)
                {
                    MultiSelect.Initialize();
                }

                var inventoryMultiSelect = __instance.InventoryScreen.transform.Find("Items Panel").gameObject.GetOrAddComponent<DrawMultiSelect>();
                inventoryMultiSelect.enabled = enabled;
                inventoryMultiSelect.Block<AddOfferWindow>();

                __instance.TransferItemsInRaidScreen.GetOrAddComponent<DrawMultiSelect>().enabled = enabled;
                __instance.TransferItemsScreen.GetOrAddComponent<DrawMultiSelect>().enabled = enabled;
                __instance.ScavengerInventoryScreen.GetOrAddComponent<DrawMultiSelect>().enabled = enabled;
            });

            Settings.ShowMultiSelectDebug.Bind(enabled =>
            {
                if (enabled)
                {
                    Singleton<PreloaderUI>.Instance.GetOrAddComponent<MultiSelectDebug>();
                }
                else
                {
                    var debug = Singleton<PreloaderUI>.Instance.GetComponent<MultiSelectDebug>();
                    UnityEngine.Object.Destroy(debug);
                }
            });
        }
    }

    public class InitializeMenuUIPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(MenuUI), nameof(MenuUI.Awake));
        }

        [PatchPostfix]
        public static void Postfix(MenuUI __instance)
        {
            Settings.EnableMultiSelect.Bind(enabled =>
            {
                __instance.TraderScreensGroup.transform.Find("TraderDealScreen").gameObject.GetOrAddComponent<DrawMultiSelect>().enabled = enabled;
                __instance.HideoutMannequinEquipmentScreen.GetOrAddComponent<DrawMultiSelect>().enabled = enabled;
                __instance.HideoutCircleOfCultistsScreen.GetOrAddComponent<DrawMultiSelect>().enabled = enabled;
                __instance.HideoutAreaTransferItemsScreen.GetOrAddComponent<DrawMultiSelect>().enabled = enabled;
            });
        }
    }

    public class SelectOnMouseDownPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemView), nameof(ItemView.OnPointerDown));
        }

        [PatchPostfix]
        public static void Postfix(ItemView __instance, PointerEventData eventData)
        {
            if (!MultiSelect.Enabled || __instance is RagfairNewOfferItemView || __instance is InsuranceItemView)
            {
                return;
            }

            bool ctrlDown = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shiftDown = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool altDown = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

            // If sorting table is open and default shift-click behavior is enabled, don't multiselect
            bool couldBeSortingTableMove = false;
            if (Settings.DefaultSortingTableBind.Value &&
                shiftDown &&
                eventData.button == PointerEventData.InputButton.Left &&
                __instance.ItemController is InventoryController inventoryController)
            {
                SortingTable sortingTable = inventoryController.Inventory.SortingTable;
                if (sortingTable != null && sortingTable.IsNotEmpty && !Plugin.InRaid())
                {
                    couldBeSortingTableMove = true;
                }
            }

            if (Settings.EnableMultiClick.Value &&
                !couldBeSortingTableMove &&
                __instance is GridItemView gridItemView &&
                eventData.button == PointerEventData.InputButton.Left &&
                shiftDown && !ctrlDown && !altDown)
            {
                MultiSelect.Toggle(gridItemView);
                return;
            }

            // Mainly this tests for when selection box is rebound to another mouse button, to enable secondary selection
            if (!couldBeSortingTableMove && shiftDown && Settings.SelectionBoxKey.Value.IsDownIgnoreOthers())
            {
                return;
            }

            if (__instance is not GridItemView gridItemView2 || !MultiSelect.IsSelected(gridItemView2))
            {
                MultiSelect.Clear();
            }
        }
    }

    public class ItemViewClickPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(GridItemView), nameof(GridItemView.OnClick));
        }

        [PatchPrefix]
        [HarmonyPriority(Priority.Last)] // Run last so that other click handlers run before I potentially clear the multi-select
        public static bool Prefix(GridItemView __instance, PointerEventData.InputButton button)
        {
            if (!MultiSelect.Active || button != PointerEventData.InputButton.Left || __instance.ItemUiContext == null || !__instance.IsSearched)
            {
                return true;
            }

            bool ctrlDown = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shiftDown = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool altDown = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

            if (ctrlDown && !shiftDown && !altDown)
            {
                QuickMove(__instance, __instance.ItemUiContext, __instance.ItemController);
                return false;
            }

            if (altDown && !shiftDown && !ctrlDown)
            {
                MultiSelect.EquipAll(__instance.ItemUiContext, true);
                return false;
            }

            if (shiftDown && !ctrlDown && !altDown)
            {
                if (Settings.DefaultSortingTableBind.Value)
                {
                    QuickMove(__instance, __instance.ItemUiContext, __instance.ItemController, true);
                    return false;
                }

                return true;
            }

            // if neither ctrl or shift is down, this is a click to clear
            MultiSelect.Clear();
            return true;
        }

        private static void QuickMove(GridItemView gridItemView, ItemUiContext itemUiContext, ItemController itemController, bool moveToSortingTable = false)
        {
            bool succeeded = true;
            DisableMerge = !Settings.MultiQuickMoveMerge.Value;
            IgnoreItemParent = true;
            Stack<OperationResult> operations = new();
            foreach (var selectedItemContext in MultiSelect.SortedItemContexts())
            {
                OperationResult operation = moveToSortingTable ?
                    itemUiContext.QuickMoveToSortingTable(selectedItemContext, itemController, false /*simulate*/) :
                    itemUiContext.QuickFindAppropriatePlace(selectedItemContext, itemController, false /*forceStash*/, false /*showWarnings*/, false /*simulate*/);
                if (operation.Succeeded)
                {
                    operations.Push(operation);
                }

                // Operations can succeed but then not be allowed to execute for various reasons
                if (operation.Failed || !itemController.CanExecute(operation.Value))
                {
                    succeeded = false;
                    break;
                }

                // Check for partial stack move, move the rest
                if (operation.Value is TransferResult transferResult && transferResult.Item.StackObjectsCount > 0)
                {

                    operation = moveToSortingTable ?
                        itemUiContext.QuickMoveToSortingTable(selectedItemContext, itemController, false /*simulate*/) :
                        itemUiContext.QuickFindAppropriatePlace(selectedItemContext, itemController, false /*forceStash*/, false /*showWarnings*/, false /*simulate*/);
                    if (operation.Succeeded)
                    {
                        operations.Push(operation);
                    }

                    // Operations can succeed but then not be allowed to execute for various reasons
                    if (operation.Failed || !itemController.CanExecute(operation.Value))
                    {
                        succeeded = false;
                        break;
                    }
                }

                if (operation.Value is IDestroyResult destroyResult && destroyResult.ItemsDestroyRequired)
                {
                    NotificationManager.DisplayWarningNotification(new DiscardLimitsReachedError(gridItemView.Item, destroyResult.ItemsToDestroy).GetLocalizedDescription(), ENotificationDurationType.Default);
                    succeeded = false;
                    break;
                }
            }

            DisableMerge = false;
            IgnoreItemParent = false;

            if (succeeded)
            {
                string itemSound = gridItemView.Item.ItemSound;

                // We didn't simulate because we needed each result to depend on the last, but we have to undo before we actually do :S
                Stack<OperationResult> networkOps = new();
                while (operations.Any())
                {
                    OperationResult operation = operations.Pop();
                    operation.Value.RollBack();
                    networkOps.Push(operation);
                }

                while (networkOps.Any())
                {
                    itemController.RunNetworkTransaction(networkOps.Pop().Value, null);
                }

                itemUiContext.Tooltip?.Close();

                Singleton<GUISounds>.Instance.PlayItemSound(itemSound, EInventorySoundType.pickup, false);
            }
            else
            {
                while (operations.Any())
                {
                    operations.Pop().Value?.RollBack();
                }
            }
        }
    }

    public class SelectAllPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(ItemView), nameof(ItemView.Update));
        }

        [PatchPostfix]
        public static void Postfix(ItemView __instance)
        {
            if (!MultiSelect.Enabled || __instance is not GridItemView gridItemView || !gridItemView.IsSearched)
            {
                return;
            }

            if (!Settings.SelectAllOfTypeKeyBind.Value.IsDown())
            {
                return;
            }

            if (__instance.Item == null || //empty 
                __instance.ItemUiContext == null || // UI not initialized
                __instance.ItemUiContext.CurrentItemContext != __instance.ItemContext || // different item is under cursor
                __instance.ItemUiContext.R().DragItemContext != null) // something is being dragged
            {
                return;
            }

            // Some places have a GridsView, some have one grid
            GridView[] grids = null;
            var gridsView = __instance.GetComponentInParent<ContainedGridsView>();
            if (gridsView != null)
            {
                grids = gridsView.GridViews;
            }
            else
            {
                var grid = __instance.GetComponentInParent<GridView>();
                if (grid != null)
                {
                    grids = [grid];
                }
            }

            MultiSelect.SelectAll(__instance.Item.TemplateId, grids);
        }
    }

    public class ContextActionsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(BaseItemContextInteractions), nameof(BaseItemContextInteractions.ExecuteInteractionInternal));
        }

        [PatchPrefix]
        public static bool Prefix(BaseItemContextInteractions __instance, EItemInfoButton interaction)
        {
            if (!MultiSelect.Active)
            {
                return true;
            }

            switch (interaction)
            {
                case EItemInfoButton.Unload:
                    MultiSelect.UnloadAll(__instance.ItemUiContext, false);
                    return false;
                case EItemInfoButton.Equip:
                    MultiSelect.EquipAll(__instance.ItemUiContext, false);
                    return false;
                case EItemInfoButton.Unequip:
                    MultiSelect.UnequipAll(__instance.ItemUiContext, false);
                    return false;
                case EItemInfoButton.UnloadAmmo:
                    MultiSelect.UnloadAmmoAll(__instance.ItemUiContext, false);
                    return false;
                case EItemInfoButton.Uninstall:
                    MultiSelect.UninstallAll(__instance.ItemUiContext, false);
                    return false;
                case EItemInfoButton.Unpack:
                    MultiSelect.UnpackAll(__instance.ItemUiContext, false);
                    return false;
                case EItemInfoButton.SetPin:
                case EItemInfoButton.SetUnPin:
                    MultiSelect.PinAll(__instance.ItemUiContext);
                    return false;
                case EItemInfoButton.SetLock:
                case EItemInfoButton.SetUnLock:
                    MultiSelect.LockAll(__instance.ItemUiContext);
                    return false;
                default:
                    // Add Offer is implemented in its own patch
                    return true;
            }
        }
    }

    public class MoreContextActionsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(BaseInventoryItemContextInteractions), nameof(BaseInventoryItemContextInteractions.ExecuteInteractionInternal));
        }

        [PatchPrefix]
        public static bool Prefix(BaseInventoryItemContextInteractions __instance, EItemInfoButton interaction)
        {
            if (!MultiSelect.Active)
            {
                return true;
            }

            switch (interaction)
            {
                case EItemInfoButton.Load:
                    MultiSelect.LoadAll(__instance.ItemUiContext, __instance._collections, false);
                    return false;
                case EItemInfoButton.Install:
                    MultiSelect.InstallAll(__instance.ItemUiContext, false);
                    return false;
                default:
                    return true;
            }
        }
    }

    public class ContextActionsInteractivePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(BaseItemContextInteractions), nameof(BaseItemContextInteractions.IsInteractive));
        }

        // Postfix so it only runs on failure and can possibly retain original error
        [PatchPostfix]
        public static void Postfix(BaseItemContextInteractions __instance, EItemInfoButton button, ref IResult __result)
        {
            if (__result.Succeed || !MultiSelect.Active || MultiSelect.CountingInteractions)
            {
                return;
            }

            if (MultiSelect.InteractionCount(button, __instance.ItemUiContext) > 0)
            {
                __result = SuccessfulResult.New;
            }
        }
    }

    public class AddOfferPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(AddOfferWindow), nameof(AddOfferWindow.Show));
        }

        [PatchPostfix]
        public static void Postfix(AddOfferWindow __instance, Item itemToSelect, ItemUiContext itemUiContext)
        {
            if (itemToSelect == null || !MultiSelect.Active || !MultiSelect.AreSameTemplate())
            {
                return;
            }

            var taskSerializer = MultiSelect.CreateTaskSerializer(itemUiContext.gameObject);
            taskSerializer?.Initialize(
                MultiSelect.ItemContexts.Where(ic => ic.Item != itemToSelect),
                ic => __instance._offerContext.SelectItem(ic.Item));
        }
    }

    public class StopProcessesPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(Player.PlayerInventoryController), nameof(Player.PlayerInventoryController.StopProcesses));
        }

        [PatchPostfix]
        public static void Postfix(Player.PlayerInventoryController __instance)
        {
            if (__instance.Profile == PatchConstants.BackEndSession.Profile)
            {
                MultiSelect.StopLoading();
            }
        }
    }

    // TradingItemView overrides GridItemView.OnClick and doesn't call base
    public class DeselectOnTradingItemViewClickPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(TradingItemView), nameof(TradingItemView.OnClick));
        }

        [PatchPostfix]
        public static void Postfix(TradingItemView __instance, PointerEventData.InputButton button)
        {
            if (__instance is not TradingPlayerItemView)
            {
                return;
            }

            // Mousedown handles most things, just need to handle the non-shift click of a selected item
            if (button == PointerEventData.InputButton.Left && !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift))
            {
                MultiSelect.Clear();
            }
        }
    }

    public class HandleItemViewInitPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(ItemView), nameof(ItemView.Init));
        }

        [PatchPostfix]
        public static void Postfix(ItemView __instance)
        {
            if (!MultiSelect.Active || __instance is not GridItemView gridItemView)
            {
                return;
            }

            MultiSelect.OnNewItemView(gridItemView);
        }
    }

    public class HandleItemViewKillPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemView), nameof(ItemView.Kill));
        }

        [PatchPrefix]
        public static void Prefix(ItemView __instance)
        {
            if (!MultiSelect.Active)
            {
                return;
            }

            if (__instance is GridItemView gridItemView)
            {
                MultiSelect.OnKillItemView(gridItemView);
            }
        }
    }

    private static nint DragContext(ItemView view)
    {
        var dragged = view.DraggedItemView;
        return dragged != null ? dragged.ItemContext?.Pointer ?? 0 : 0;
    }

    public class BeginDragPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemView), nameof(ItemView.OnBeginDrag));
        }

        [PatchPrefix]
        public static bool Prefix(ItemView __instance, out nint __state)
        {
            __state = DragContext(__instance);
            return !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift);
        }

        [PatchPostfix]
        public static void Postfix(ItemView __instance, PointerEventData eventData, nint __state, bool __runOriginal)
        {
            var context = DragContext(__instance);
            if (!__runOriginal || context == __state || !CurrentDrop.BeginDrag(eventData.button == PointerEventData.InputButton.Left, context))
            {
                return;
            }

            GridDropErrorLogged = false;
            MultiSelect.ShowDragCount(__instance.DraggedItemView);
        }
    }

    public class EndDragPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemView), nameof(ItemView.OnEndDrag));
        }

        [PatchPrefix]
        public static void Prefix(ItemView __instance, PointerEventData eventData, out (nint Context, DraggedItemView View) __state)
        {
            __state = (DragContext(__instance), __instance.DraggedItemView);
            if (eventData.button == PointerEventData.InputButton.Left)
            {
                CurrentDrop.BeginRelease(__state.Context);
            }
        }

        [PatchPostfix]
        public static void Postfix(ItemView __instance, PointerEventData eventData, (nint Context, DraggedItemView View) __state, bool __runOriginal)
        {
            if (__runOriginal)
            {
                Finish(__instance, eventData, __state);
            }
        }

        [PatchFinalizer]
        public static void Finalizer(ItemView __instance, PointerEventData eventData, (nint Context, DraggedItemView View) __state, Exception __exception)
        {
            if (__exception != null)
            {
                Finish(__instance, eventData, __state);
            }
        }

        private static void Finish(ItemView instance, PointerEventData eventData, (nint Context, DraggedItemView View) state)
        {
            if (CurrentDrop.EndDrag(eventData.button == PointerEventData.InputButton.Left, state.Context))
            {
                HidePreviews();
                MultiSelect.ClearDragCount(state.View != null ? state.View : instance.DraggedItemView);
            }
        }
    }

    public class DraggedItemViewKillPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(DraggedItemView), nameof(DraggedItemView.Kill));
        }

        [PatchPostfix]
        public static void Postfix(DraggedItemView __instance)
        {
            HidePreviews();
            MultiSelect.ClearDragCount(__instance);
        }
    }

    public class DeselectOnLockPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemManipulator), nameof(ItemManipulator.SetPinLockState));
        }

        [PatchPostfix]
        public static void Postfix(Item item, EItemPinLockState state, bool simulate)
        {
            if (state == EItemPinLockState.Locked && !simulate)
            {
                MultiSelect.OnItemLocked(item);
            }
        }
    }

    // MagnifyIfPossible gets called when a dynamic grid (sorting table) resizes. It causes GridViews to be killed and recreated asynchronously (!)
    // This causes all sorts of issues with multiselect move, as there are race conditions and items get dropped and views duplicated
    // I'm not 100% sure what it does, it appears to be trying to unload items that may now be out of sight, an optimization I'm willing
    // to sacrifice for this actually work properly.
    public class DisableMagnifyPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(GridView), nameof(GridView.MagnifyIfPossible), []);
        }

        [PatchPrefix]
        public static bool Prefix()
        {
            return !DisableMagnify;
        }
    }

    // ItemManipulator.Move doesn't properly rollback pin changes in the case of errors. The pin changes get remembered by the MoveResult,
    // but if there is an error before that object is created, the list of pin operations is dropped on the ground
    private static readonly Stack<IRollable> MovePinOperations = [];

    public class MoveOperationDontForgetAboutPinsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemManipulator), nameof(ItemManipulator.Move));
        }

        [PatchPrefix]
        public static bool Prefix(Item item, ref OperationResult<MoveResult> __result, bool __runOriginal, out bool __state)
        {
            __state = false;
            if (!__runOriginal)
            {
                return false;
            }

            // Move needs a source address. A world item's address can have no parent item.
            if (item is { CurrentAddress: null })
            {
                __result = new NoPossibleActionsError(item);
                return false;
            }

            __state = true;
            RememberPinOperationsPatch.Enabled = true;
            return true;
        }

        [PatchPostfix]
        public static void Postfix(OperationResult<MoveResult> __result, bool simulate, bool __state)
        {
            if (!__state)
            {
                return;
            }

            if (!simulate && __result.Failed)
            {
                while (MovePinOperations.Count > 0)
                {
                    MovePinOperations.Pop().RollBack();
                }
            }
            else
            {
                MovePinOperations.Clear();
            }

            RememberPinOperationsPatch.Enabled = false;
        }
    }

    public class RememberPinOperationsPatch : ModulePatch
    {
        public static bool Enabled = false;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemManipulator), nameof(ItemManipulator.SetPinLockState));
        }

        [PatchPostfix]
        public static void Postfix(OperationResult<SetPinLockResult> __result, bool simulate)
        {
            if (Enabled && !simulate && __result.Succeeded)
            {
                MovePinOperations.Push(__result.Value);
            }
        }
    }

    private static readonly GridDrop CurrentDrop = new();
    private static bool GridDropErrorLogged;

    private static object ActiveOwner
    {
        get
        {
            var owner = MultiSelect.TaskSerializer;
            return owner != null && owner.isActiveAndEnabled ? owner : null;
        }
    }

    private static string ChildItemId(DragItemContext context)
    {
        return context is { IgnoreLocation: true } ? context.Item?.Id : null;
    }

    private static DropRoute RouteDrop(nint view, DragItemContext context, bool validating = false)
    {
        return CurrentDrop.Route(view, context?.Pointer ?? 0, !InPatch && MultiSelect.Active, ActiveOwner,
            validating, validating ? ChildItemId(context) : null);
    }

    private static GridSearch SearchParameters(GridItemAddress origin, bool verticalFirst, bool disableMerge)
    {
        var location = origin?.LocationInGrid;
        return new(origin?.Grid.Pointer ?? 0, location?.x ?? 0, location?.y ?? 0, verticalFirst, disableMerge);
    }

    private static GridSearch ActiveSearch => CurrentDrop.Search ?? SearchParameters(FindOrigin, FindVerticalFirst, DisableMerge);

    private static bool IsLocalGrid(GridView view)
    {
        if (Plugin.InRaid())
        {
            var player = Singleton<GameWorld>.Instance?.MainPlayer;
            return player != null && player.InventoryController != null &&
                view._itemController?.Pointer == player.InventoryController.Pointer;
        }

        var uiContext = view._itemUiContext;
        return GridDrop.IsInventoryGrid(uiContext?.ContextType == EItemUiContextType.InventoryScreen,
            view._itemController?.Pointer ?? 0, uiContext?.R().InventoryController?.Pointer ?? 0);
    }

    private static bool IsOrdinaryGrid(GridView view)
    {
        return view is not (TradingGridView or TradingTableGridView or ArenaEftItemTransferGridView or ArenaEftItemTransferStashGridView) &&
            view.Grid is { ParentItem: { } parent } grid && grid is not ReferenceGrid && parent is not SortingTable && IsLocalGrid(view);
    }

    private static bool IsGridDrop(GridView view, DragItemContext dragged, ItemContext target)
    {
        if (target != null || MultiSelect.Count < 2 || SwapPatches.IsForceSwapPressed() ||
            dragged.IgnoreLocation || !IsOrdinaryGrid(view))
        {
            return false;
        }

        bool inRaid = Plugin.InRaid();
        return MultiSelect.ItemContexts.Any(context => context.Item == dragged.Item) &&
            MultiSelect.ItemContexts.All(context => context.ItemAddress is GridItemAddress source &&
                !context.IgnoreLocation && context.Item is not CollectiveItem &&
                (inRaid || source.Grid is not ReferenceGrid && source.Grid.ParentItem is not SortingTable &&
                    context.Source is null or { ViewType: EItemViewType.Inventory or EItemViewType.InventoryWithoutDiscard })) &&
            (view.Grid.ParentItem is not SearchableItem container || view._itemController.SearchController.IsSearched(container));
    }

    private static bool CanMoveItem(ItemController controller, DragItemContext context)
    {
        var item = context?.Item;
        var source = context?.Source;
        bool restoreSource = source != null && !Plugin.InRaid() && source.Item != item;
        using var itemSource = restoreSource ? source.CreateChild(item) : null;
        var permissionSource = restoreSource ? itemSource : source;

        bool? contextSearched = permissionSource is { ModificationAvailable: true, DragAvailable: true }
            ? permissionSource.Searched
            : null;
        bool? knownAtOrigin = restoreSource && contextSearched.HasValue
            ? item.Parent is GridItemAddress address && controller.SearchController.IsItemKnown(item, address)
            : null;

        return GridDrop.IsSourceSearched(contextSearched, knownAtOrigin) &&
            item.PinLockState != EItemPinLockState.Locked && !controller.HasItemBlockInteractionsAction(item);
    }

    private static GridView ViewForGrid(GridView view, Grid grid)
    {
        return view.Grid.Pointer == grid.Pointer ? view :
            view.transform.parent.GetComponentsInChildren<GridView>().FirstOrDefault(other => other.Grid?.Pointer == grid.Pointer);
    }

    private static bool CanDropAt(GridView view, DragItemContext context, ItemRotation rotation)
    {
        if (view == null || !view.isActiveAndEnabled || view._nonInteractable || !IsOrdinaryGrid(view) ||
            view.SourceContext is not { ModificationAvailable: true } source || !source.IsDropAvailable(context))
        {
            return false;
        }

        var locked = source.RotationLock;
        return locked == null || !locked.HasValue || locked.Value == context.ItemRotation && locked.Value == rotation;
    }

    private static GridCell Cell(GridItemAddress address)
    {
        var location = address.LocationInGrid;
        return new(address.Grid.ParentItem.Id, address.Grid.ID, location.x, location.y, location.r == ItemRotation.Vertical);
    }

    private static bool RequiresOriginalDrop(OperationResult operation)
    {
        return operation?.Value is SplitResult or TransferResult or MergeResult or SwapResult or IMagOperationResult
            or MoveResult { ItemsDestroyRequired: true } or MoveResult { DestroysMainItem: true };
    }

#nullable enable annotations
    private static GridMove[]? ProbeGridDrop(GridView view, DragItemContext dragged, GridItemAddress hovered,
        bool preview, out OperationResult operation)
    {
        operation = default;
        var previous = (FindOrigin, FindVerticalFirst, DisableMerge, DisableMagnify, InPatch);
        var operations = new Stack<OperationResult>();
        OperationResult current = default;
        OperationResult first = default;

        void Rollback() => GridDrop.Rollback(operations, applied => applied.Value.RollBack());

        try
        {
            var controller = view._itemController;
            var hover = Cell(hovered);
            bool inRaid = Plugin.InRaid();
            if (MultiSelect.TaskSerializer != null || controller.Locked ||
                dragged.Item.CurrentAddress is not GridItemAddress source ||
                !view.Grid.LiesWithinGrid(dragged.Item, hovered.LocationInGrid) ||
                !GridDrop.CanUseOrigin(new(dragged.Item.Id, Cell(source), hover), view.Grid.GetItemAt(hovered.LocationInGrid)?.Id))
            {
                return null;
            }

            if (!ItemManipulator.CanTransferTo(hovered, controller, out var error))
            {
                operation = new(error);
                return null;
            }

            InPatch = DisableMerge = DisableMagnify = true;
            var ordered = MultiSelect.SortedItemContexts(dragged).Select(context => (
                Context: context,
                Id: context.Item.Id,
                From: Cell((GridItemAddress)context.Item.CurrentAddress),
                Origin: GetTargetGridAddress(dragged, context, hovered),
                Vertical: context.ItemRotation == ItemRotation.Vertical));

            var moves = CurrentDrop.Probe(ordered, entry =>
            {
                var context = entry.Context;
                if (!CanMoveItem(controller, context) || !CanDropAt(view, context, context.ItemRotation))
                {
                    return null;
                }

                FindOrigin = entry.Origin;
                FindVerticalFirst = entry.Vertical;
                current = first == null
                    ? controller.ExecutePossibleAction(context, hovered, false, false)
                    : controller.ExecutePossibleAction(context, view.Grid.ParentItem, false, false);
                FindOrigin = null;
                FindVerticalFirst = false;

                GridCell to;
                if (current.Error is ItemManipulator.ItemAlreadyThereError)
                {
                    current = new(new IgnoreDiscardLimitsResult());
                    to = entry.From;
                }
                else
                {
                    if (current.Failed)
                    {
                        return null;
                    }

                    operations.Push(current);
                    if (current.Value is not MoveResult move || RequiresOriginalDrop(current) ||
                        move.Item.Id != entry.Id || move.To is not GridItemAddress target ||
                        target.Grid.ParentItem.Id != view.Grid.ParentItem.Id || !controller.CanExecute(current.Value))
                    {
                        return null;
                    }

                    if ((target.Grid.Pointer != view.Grid.Pointer || target.LocationInGrid.r != context.ItemRotation) &&
                        !CanDropAt(ViewForGrid(view, target.Grid), context, target.LocationInGrid.r))
                    {
                        return null;
                    }

                    to = Cell(target);
                }

                if (!inRaid && first == null && to != hover)
                {
                    return null;
                }

                if (preview && first != null)
                {
                    ShowPreview(view, context, current);
                }

                first ??= current;
                return new GridMove(entry.Id, entry.From, to);
            }, Rollback);

            operation = moves != null ? first : current;
            if (moves == null && current?.Succeeded == true && !RequiresOriginalDrop(current))
            {
                operation = new NoPossibleActionsError(dragged.Item);
            }
            else if (operation?.Error is NoFreeSpaceError noRoom)
            {
                operation = new(new GridViewCanAcceptPatch.DisplayableErrorWrapper(noRoom));
            }

            if (moves == null)
            {
                HidePreviews();
            }

            return moves;
        }
        catch (Exception exception)
        {
            operation = default;
            HidePreviews();
            if (!GridDropErrorLogged || CurrentDrop.RollbackFailed)
            {
                GridDropErrorLogged = true;
                Plugin.Instance.Logger.LogError(exception);
            }

            return null;
        }
        finally
        {
            (FindOrigin, FindVerticalFirst, DisableMerge, DisableMagnify, InPatch) = previous;
        }
    }

    private static GridMove[]? MatchGridRelease(GridView view, DragItemContext dragged, ItemContext target,
        DropRoute route, bool consume, out OperationResult operation)
    {
        operation = default;
        GridCell hover = default;
        GridMove[]? moves = null;
        if (route == DropRoute.Selection && view.isActiveAndEnabled && !view._nonInteractable &&
            IsGridDrop(view, dragged, target) && view.GetTargetItem(target) == null)
        {
            var address = new Grid.ProtectedGridItemAddress(view.Grid, view.CalculateItemLocation(dragged));
            if (dragged.Item.CheckAction(address).Succeeded)
            {
                hover = Cell(address);
                MultiGrid.Cache(view);
                moves = ProbeGridDrop(view, dragged, address, false, out operation);
            }
        }

        return CurrentDrop.MatchPreview(dragged.Pointer, view.Pointer, hover, moves, consume);
    }
#nullable restore annotations

    public class GridViewCanAcceptPatch : ModulePatch
    {
        internal static void RegisterError() => ClassInjector.RegisterTypeInIl2Cpp<DisplayableErrorWrapper>();

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(GridView), nameof(GridView.CanAccept));
        }

        [PatchPrefix]
        internal static bool Prefix(
            GridView __instance,
            DragItemContext itemContext,
            ItemContext targetItemContext,
            ref OperationResult operation,
            ref bool __result,
            out GridSearch? __state)
        {
            nint context = itemContext?.Pointer ?? 0;
            var route = CurrentDrop.BeginGridValidation(__instance.Pointer, context,
                !InPatch && MultiSelect.Active, ActiveOwner, ChildItemId(itemContext), out __state);
            if (!InPatch)
            {
                CurrentDrop.ClearPreview(context);
            }

            if (CurrentDrop.IsReleasingGrid(context))
            {
                __result = MatchGridRelease(__instance, itemContext, targetItemContext, route, false, out operation) != null;
                return false;
            }

            if (route == DropRoute.Reject)
            {
                operation = default;
                __result = false;
                return false;
            }

            if (route == DropRoute.Native)
            {
                return true;
            }

            operation = default;
            __result = false;

            HidePreviews();

            if (__instance.Grid == null || __instance._nonInteractable)
            {
                return false;
            }

            if (targetItemContext != null && !targetItemContext.ModificationAvailable)
            {
                operation = new Grid.ModificationUnavailable(__instance.Grid);
                return false;
            }

            Item item = itemContext.Item;
            ItemAddress itemAddress = itemContext.ItemAddress;
            if (itemAddress == null)
            {
                return false;
            }

            LocationInGrid hoveredLocation = __instance.CalculateItemLocation(itemContext);
            if (itemAddress.Container?.Pointer == __instance.Grid.Pointer && __instance.Grid.GetItemLocation(item) == hoveredLocation)
            {
                return false;
            }

            GridItemAddress hoveredAddress = new Grid.ProtectedGridItemAddress(__instance.Grid, hoveredLocation);
            if (item.CheckAction(hoveredAddress).Failed)
            {
                return false;
            }

            MultiGrid.Cache(__instance);
            Item targetItem = __instance.GetTargetItem(targetItemContext);
            if (targetItem == null && IsGridDrop(__instance, itemContext, targetItemContext))
            {
                bool inRaid = Plugin.InRaid();
                bool releasing = !inRaid && CurrentDrop.IsReleasing(context);
                var moves = ProbeGridDrop(__instance, itemContext, hoveredAddress, !releasing, out operation);
                if (!RequiresOriginalDrop(operation))
                {
                    if (!inRaid && !releasing && moves != null)
                    {
                        CurrentDrop.RememberPreview(context, __instance.Pointer, Cell(hoveredAddress), moves);
                    }

                    __result = moves != null && !releasing;
                    return false;
                }
            }

            DisableMerge = targetItem == null;
            DisableMagnify = true;
            bool isGridPlacement = targetItem == null;

            // If everything selected is the same type and is a stackable type, allow partial success
            bool allowPartialSuccess = targetItem != null && itemContext.Item is StackableItem && MultiSelect.ItemContexts.All(ic => ic.Item.TemplateId == itemContext.Item.TemplateId);

            Stack<OperationResult> operations = new();
            foreach (DragItemContext selectedItemContext in MultiSelect.SortedItemContexts(itemContext))
            {
                if (isGridPlacement)
                {
                    FindOrigin = GetTargetGridAddress(itemContext, selectedItemContext, hoveredAddress);
                    FindVerticalFirst = selectedItemContext.ItemRotation == ItemRotation.Vertical;
                }

                if (targetItem is SortingTable)
                {
                    operation = __instance._itemUiContext.QuickMoveToSortingTable(selectedItemContext, __instance._itemController, false /* simulate */);
                }
                else
                {
                    operation = targetItem != null
                        ? __instance._itemController.ExecutePossibleAction(selectedItemContext, targetItem, false /* splitting */, false /* simulate */)
                        : __instance._itemController.ExecutePossibleAction(selectedItemContext, hoveredAddress, false /* splitting */, false /* simulate */);
                }

                FindOrigin = null;
                FindVerticalFirst = false;

                // Moving item to the same place, not a problem. Use a no-op move
                if (operation.Error is ItemManipulator.ItemAlreadyThereError)
                {
                    operation = new(new IgnoreDiscardLimitsResult());
                }

                if (__result = operation.Succeeded)
                {
                    operations.Push(operation);
                    if (targetItem != null && isGridPlacement) // targetItem was originally null so this is the rest of the items
                    {
                        ShowPreview(__instance, selectedItemContext, operation);
                    }
                }
                else
                {
                    if (operation.Error is NoFreeSpaceError noRoomError)
                    {
                        // Wrap this error to display it
                        operation = new(new DisplayableErrorWrapper(noRoomError));
                    }

                    break;
                }

                // Set this after the first one
                targetItem ??= __instance.Grid.ParentItem;
            }

            DisableMerge = false;

            if (allowPartialSuccess && operations.Any())
            {
                __result = true;
            }

            if (!__result)
            {
                HidePreviews();
            }
            else
            {
                // In success, we want operation to be the first (last in stack), to represent the item being dragged
                operation = operations.Last();
            }

            // Didn't simulate so now undo
            while (operations.Any())
            {
                operations.Pop().Value?.RollBack();
            }

            DisableMagnify = false;

            // result and operation are set to the last one that completed - so success if they all passed, or the first failure
            return false;
        }

        [PatchFinalizer]
        internal static void Finalizer(GridSearch? __state)
        {
            CurrentDrop.RestoreSearch(__state);
        }

        // GridView.HighlightItemViewPosition has a blacklist of errors it won't show, but it shows other types.
        // Wrapping an error can get past that
        public sealed class DisplayableErrorWrapper : InventoryError
        {
            private readonly InventoryError error;

            public DisplayableErrorWrapper(IntPtr pointer) : base(pointer) { }

            public DisplayableErrorWrapper(InventoryError error) : base(ClassInjector.DerivedConstructorPointer<DisplayableErrorWrapper>())
            {
                ClassInjector.DerivedConstructorBody(this);
                this.error = error;
            }

            public override string ToString()
            {
                return error.ToString();
            }

            public override string GetLocalizedDescription()
            {
                return error.GetLocalizedDescription();
            }
        }
    }

    private static IEnumerable<string> MemberIds(CollectiveItem collective)
    {
        foreach (var member in collective.Items)
        {
            yield return member.Id;
        }
    }

    private static async Task AcceptQueuedItem(MultiSelectItemContextTaskSerializer owner, nint view,
        DragItemContext context, ItemContext target, Func<Il2CppSystem.Threading.Tasks.Task> accept, GridSearch? search = null)
    {
        var memberIds = context.Item is CollectiveItem collective ? MemberIds(collective) : null;
        using var watcher = !Plugin.InRaid() || context.Item is not Ammo ? NetworkTransactionWatcher.WatchNext() : null;
        await CurrentDrop.InvokeNative(owner, view, context.Pointer, memberIds, () => accept().AsManaged(), search);

        if (watcher != null)
        {
            if (watcher.Started())
            {
                await watcher.Task;
            }

            return;
        }

        if (target?.Item is Magazine)
        {
            await (LoadMagazinePatch.CurrentTask ?? Task.CompletedTask);
            LoadMagazinePatch.CurrentTask = null;
        }
        else if (target?.Item is Weapon weapon)
        {
            if (weapon.SupportsInternalReload)
            {
                await (LoadWeaponWithAmmoPatch.CurrentTask ?? Task.CompletedTask);
                LoadWeaponWithAmmoPatch.CurrentTask = null;
            }
            else if (weapon.IsMultiBarrel)
            {
                await (LoadMultiBarrelWeaponPatch.CurrentTask ?? Task.CompletedTask);
                LoadMultiBarrelWeaponPatch.CurrentTask = null;
            }
        }
    }

    public class GridViewAcceptItemPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(GridView), nameof(GridView.AcceptItem));
        }

        [PatchPrefix]
        public static bool Prefix(
            GridView __instance,
            DragItemContext itemContext,
            ItemContext targetItemContext,
            ref Il2CppSystem.Threading.Tasks.Task __result)
        {
            var route = RouteDrop(__instance.Pointer, itemContext);
            if (CurrentDrop.IsReleasingGrid(itemContext?.Pointer ?? 0))
            {
                HidePreviews();
                var matched = MatchGridRelease(__instance, itemContext, targetItemContext, route, true, out _);
                __result = matched != null ? StartGridDrop(__instance, matched) : Il2CppSystem.Threading.Tasks.Task.CompletedTask;
                return false;
            }

            if (route == DropRoute.Reject)
            {
                __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
                return false;
            }

            if (route == DropRoute.Native)
            {
                return true;
            }

            if (__instance.Grid == null || __instance._nonInteractable)
            {
                __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
                return false;
            }

            LocationInGrid hoveredLocation = __instance.CalculateItemLocation(itemContext);
            GridItemAddress hoveredAddress = new Grid.ProtectedGridItemAddress(__instance.Grid, hoveredLocation);
            bool inRaid = Plugin.InRaid();
            if (IsGridDrop(__instance, itemContext, targetItemContext) && (inRaid || __instance.GetTargetItem(targetItemContext) == null))
            {
                __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
                HidePreviews();
                if (!__instance.isActiveAndEnabled || itemContext.Item.CheckAction(hoveredAddress).Failed)
                {
                    return false;
                }

                MultiGrid.Cache(__instance);
                var moves = ProbeGridDrop(__instance, itemContext, hoveredAddress, false, out var operation);
                if (inRaid && moves != null)
                {
                    __result = StartGridDrop(__instance, moves);
                    return false;
                }

                if (!RequiresOriginalDrop(operation))
                {
                    if (operation?.Error is InventoryError error)
                    {
                        NotificationManager.DisplayWarningNotification(error.GetLocalizedDescription());
                    }

                    return false;
                }
            }

            var serializer = MultiSelect.CreateTaskSerializer(__instance.gameObject);
            if (serializer == null)
            {
                __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
                return false;
            }

            bool disableMerge = targetItemContext == null;

            if (targetItemContext == null && __instance.Grid.ParentItem is SortingTable)
            {
                // Sorting table will need a targetItemContext. Dunno if this is the right type but all it needs is the .Item property
                targetItemContext = new DefaultItemContext(__instance.Grid.ParentItem, EItemViewType.Empty);
            }

            bool firstDrop = true;
            var task = serializer.Initialize(
                MultiSelect.SortedItemContexts(itemContext),
                async selectedItemContext =>
                {
                    ItemContext dropTarget = targetItemContext;
                    if (!firstDrop && (dropTarget?.Searched != true || dropTarget.Item == null) && !SwapPatches.IsForceSwapPressed())
                    {
                        ItemContext container = __instance.SourceContext;
                        if (container?.Searched == true && container.Item != null && container.Item == __instance.Grid.ParentItem)
                        {
                            dropTarget = container;
                        }
                    }

                    firstDrop = false;

                    var origin = GetTargetGridAddress(itemContext, selectedItemContext, hoveredAddress);
                    var search = SearchParameters(origin, selectedItemContext.ItemRotation == ItemRotation.Vertical, disableMerge);

                    Il2CppSystem.Threading.Tasks.Task Accept()
                    {
                        if (dropTarget?.Item is SortingTable)
                        {
                            MoveToSortingTable(__instance, selectedItemContext, __instance._itemUiContext, __instance._itemController);
                            return Il2CppSystem.Threading.Tasks.Task.CompletedTask;
                        }

                        return __instance.AcceptItem(selectedItemContext, dropTarget);
                    }

                    await AcceptQueuedItem(serializer, __instance.Pointer, selectedItemContext, dropTarget, Accept, search);
                });

            __result = task.ToIl2Cpp();
            return false;
        }

        private static Il2CppSystem.Threading.Tasks.Task StartGridDrop(GridView view, GridMove[] moves)
        {
            var owner = MultiSelect.CreateTaskSerializer(view.gameObject);
            if (owner == null)
            {
                return Il2CppSystem.Threading.Tasks.Task.CompletedTask;
            }

            var task = RunGridDrop(view, moves, owner).ToIl2Cpp();
            view._itemUiContext.Tooltip?.Close();
            return task;
        }

        private static async Task RunGridDrop(GridView view, GridMove[] moves, MultiSelectItemContextTaskSerializer owner)
        {
            int index = 0;
            string failure = null;
            try
            {
                var result = await owner.InitializeUntilFailure(moves, move =>
                {
                    index++;
                    return SubmitGridMove(view, move, owner);
                });

                if (!result.Succeed)
                {
                    failure = $"{result.Error} ({result.ErrorCode})";
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
            }
            finally
            {
                if (MultiSelect.ReleaseTaskSerializer(owner))
                {
                    HidePreviews();
                    if (failure != null)
                    {
                        var move = moves[Math.Max(index - 1, 0)];
                        Plugin.Instance.Logger.LogWarning($"Grid drop {index}/{moves.Length} {move.ItemId} -> {move.To} failed: {failure}");
                    }
                }
            }
        }

        private static bool CurrentBatch(MultiSelectItemContextTaskSerializer owner)
        {
            return ReferenceEquals(MultiSelect.TaskSerializer, owner) && owner != null && owner.isActiveAndEnabled;
        }

        private static Grid TargetGrid(GridView view, GridCell cell)
        {
            if (view == null || !view.isActiveAndEnabled || view.Grid?.ParentItem is not { } parent ||
                parent.Id != cell.ParentId || !IsLocalGrid(view))
            {
                return null;
            }

            return parent.Grids.FirstOrDefault(grid => grid.ID == cell.GridId);
        }

        private static async Task<IResult> SubmitGridMove(GridView view, GridMove move, MultiSelectItemContextTaskSerializer owner)
        {
            if (!CurrentBatch(owner))
            {
                throw new OperationCanceledException();
            }

            var grid = TargetGrid(view, move.To);
            if (grid == null || view._nonInteractable || view._itemController.Locked ||
                grid.ParentItem is SearchableItem container && !view._itemController.SearchController.IsSearched(container))
            {
                return new FailedResult("Recheck: destination unavailable");
            }

            var controller = view._itemController;
            var context = MultiSelect.ItemContexts.FirstOrDefault(c => c.Item.Id == move.ItemId);
            if (!CanMoveItem(controller, context) || context.Item.CurrentAddress is not GridItemAddress source ||
                Cell(source) != move.From)
            {
                return new FailedResult("Recheck: source changed");
            }

            var rotation = move.To.Vertical ? ItemRotation.Vertical : ItemRotation.Horizontal;
            if (context.IgnoreLocation || context.Item is CollectiveItem || !CanDropAt(ViewForGrid(view, grid), context, rotation))
            {
                return new FailedResult("Recheck: drop not allowed");
            }

            if (move.From == move.To)
            {
                return SuccessfulResult.New;
            }

            var location = new LocationInGrid(move.To.X, move.To.Y, rotation);
            if (!grid.LiesWithinGrid(context.Item, location) || !GridDrop.CanUseOrigin(move, grid.GetItemAt(location)?.Id) ||
                source.Grid.Pointer != grid.Pointer && !grid.HasFreeSpace(context.Item, location))
            {
                return new FailedResult("Recheck: destination occupied or outside grid");
            }

            var address = new Grid.ProtectedGridItemAddress(grid, location);
            var check = context.Item.CheckAction(address);
            if (check.Failed)
            {
                return new FailedResult($"Recheck: {check.Error}");
            }

            if (!ItemManipulator.CanTransferTo(address, controller, out var error))
            {
                return new FailedResult($"Recheck: {error}");
            }

            var operation = controller.ExecutePossibleAction(context, address, false, true);
            if (operation.Failed)
            {
                return new FailedResult($"Recheck: {operation.Error}");
            }

            if (operation.Value is not MoveResult actual || RequiresOriginalDrop(operation) ||
                actual.From is not GridItemAddress from || actual.To is not GridItemAddress to ||
                new GridMove(actual.Item.Id, Cell(from), Cell(to)) != move || !controller.CanExecute(operation.Value))
            {
                return new FailedResult("Recheck: planned move is no longer available");
            }

            var result = await controller.TryRunNetworkTransaction(operation).AsManaged();
            if (!CurrentBatch(owner))
            {
                throw new OperationCanceledException();
            }

            if (!result.Succeed)
            {
                return new FailedResult($"Transaction: {result.Error}", result.ErrorCode);
            }

            var destination = TargetGrid(view, move.To);
            if (destination == null || !destination.TryFindItem(move.ItemId, out var item) ||
                item.CurrentAddress is not GridItemAddress position ||
                !GridDrop.IsConfirmed(move, CurrentBatch(owner), result.Succeed, Cell(position)))
            {
                return new FailedResult("Confirmation: item missing or position changed");
            }

            ItemUiContext.PlayOperationSound(item, operation.Value);
            return result;
        }

        private static void MoveToSortingTable(GridView gridView, DragItemContext itemContext, ItemUiContext itemUiContext, ItemController itemController)
        {
            OperationResult operation = itemUiContext.QuickMoveToSortingTable(itemContext, itemController, true);
            if (operation.Failed || !itemController.CanExecute(operation.Value))
            {
                return;
            }

            itemController.RunNetworkTransaction(operation.Value, null);

            itemUiContext.Tooltip?.Close();

            Singleton<GUISounds>.Instance.PlayItemSound(itemContext.Item.ItemSound, EInventorySoundType.pickup, false);
        }
    }

    public class AdjustQuickFindFlagsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemManipulator), nameof(ItemManipulator.QuickFindAppropriatePlace));
        }

        [PatchPrefix]
        [HarmonyPriority(Priority.Last)] // Run after QuickMoveToContainer, which makes assumptions based on the order field
        public static void Prefix(ref ItemManipulator.EMoveItemOrder order)
        {
            bool selectionActive = MultiSelect.Active;
            if (!CurrentDrop.UsesSearchSettings(selectionActive))
            {
                return;
            }

            if (CurrentDrop.Search?.DisableMerge ?? DisableMerge)
            {
                order &= ~ItemManipulator.EMoveItemOrder.TryMerge;
            }

            if (selectionActive && IgnoreItemParent)
            {
                order |= ItemManipulator.EMoveItemOrder.IgnoreItemParent;
            }
        }
    }

    public class GridViewDisableHighlightPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(GridView), nameof(GridView.DisableHighlight));
        }

        [PatchPostfix]
        public static void Postfix(GridView __instance)
        {
            if (CurrentDrop.LeaveGrid(__instance.Pointer))
            {
                HidePreviews();
            }
        }
    }

    // BSG forgets to clear their own tooltip if there's no error. They only clear it if there IS an error that they don't care about
    public class GridViewClearTooltipPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(GridView), nameof(GridView.HighlightItemViewPosition));
        }

        [PatchPrefix]
        public static void Prefix(GridView __instance)
        {
            if (__instance._itemUiContext.Tooltip.isActiveAndEnabled)
            {
                __instance._itemUiContext.Tooltip.Close();
            }
        }
    }

    public class SlotViewCanAcceptPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(SlotView), nameof(SlotView.CanAccept));
        }

        [PatchPrefix]
        public static bool Prefix(SlotView __instance, DragItemContext itemContext, ItemContext targetItemContext, ref OperationResult operation, ref bool __result)
        {
            var route = RouteDrop(__instance.Pointer, itemContext, validating: true);
            if (route == DropRoute.Reject)
            {
                operation = default;
                __result = false;
                return false;
            }

            if (route == DropRoute.Native)
            {
                return true;
            }

            // Reimplementing this in order to control the simulate param. Need to *not* simulate, then rollback myself in order to test
            // multiple items going in
            if (targetItemContext != null && !targetItemContext.ModificationAvailable ||
                __instance.ParentItemContext != null && !__instance.ParentItemContext.ModificationAvailable)
            {
                operation = new Grid.ModificationUnavailable(__instance.Slot);
                return false;
            }

            Stack<OperationResult> operations = new();
            foreach (DragItemContext selectedItemContext in MultiSelect.SortedItemContexts())
            {
                __result = selectedItemContext.CanAccept(__instance.Slot, __instance.ItemController, out operation, false /* simulate */);
                if (operation.Succeeded)
                {
                    operations.Push(operation);
                }
                else if (operation.Error is ItemManipulator.ItemAlreadyThereError)
                {
                    // Moving item to the same place, cool, not a problem
                    __result = true;
                }
                else
                {
                    break;
                }
            }

            // Didn't simulate so now undo
            while (operations.Any())
            {
                operations.Pop().Value?.RollBack();
            }

            // result and operation are set to the last one that completed - so success if they all passed, or the first failure
            return false;
        }
    }

    public class SlotViewAcceptItemPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(SlotView), nameof(SlotView.AcceptItem));
        }

        [PatchPrefix]
        public static bool Prefix(SlotView __instance, DragItemContext itemContext, ItemContext targetItemContext, ref Il2CppSystem.Threading.Tasks.Task __result)
        {
            var route = RouteDrop(__instance.Pointer, itemContext);
            if (route == DropRoute.Reject)
            {
                __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
                return false;
            }

            if (route == DropRoute.Native)
            {
                return true;
            }

            var slotView = __instance;
            var slotViewName = __instance.transform.name;
            var parentTransform = __instance.transform.parent;
            var serializer = MultiSelect.CreateTaskSerializer(__instance is ModSlotView ? parentTransform.gameObject : __instance.gameObject);
            if (serializer == null)
            {
                __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
                return false;
            }

            var task = serializer.Initialize(
                MultiSelect.SortedItemContexts(),
                async selectedItemContext =>
                {
                    // There is a case with SlotViews where the slot view is recreated after each item, so I need to check and refind the instance)
                    if (slotView == null)
                    {
                        if (parentTransform == null)
                        {
                            return;
                        }

                        var child = parentTransform.Find(slotViewName);
                        if (child != null)
                        {
                            slotView = child.GetComponent<SlotView>();
                        }

                        if (slotView == null)
                        {
                            return;
                        }
                    }

                    await AcceptQueuedItem(serializer, slotView.Pointer, selectedItemContext, targetItemContext,
                        () => slotView.AcceptItem(selectedItemContext, targetItemContext));
                });

            __result = task.ToIl2Cpp();
            return false;
        }
    }

    public class LoadMagazinePatch : ModulePatch
    {
        public static Task<IResult> CurrentTask;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(Player.PlayerInventoryController), nameof(Player.PlayerInventoryController.LoadMagazine));
        }

        [PatchPostfix]
        public static void Postfix(Il2CppSystem.Threading.Tasks.Task<IResult> __result)
        {
            CurrentTask = __result.AsManaged();
        }
    }
    public class LoadWeaponWithAmmoPatch : ModulePatch
    {
        public static Task<IResult> CurrentTask;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(Player.PlayerInventoryController), nameof(Player.PlayerInventoryController.LoadWeaponWithAmmo));
        }

        [PatchPostfix]
        public static void Postfix(Il2CppSystem.Threading.Tasks.Task<IResult> __result)
        {
            CurrentTask = __result.AsManaged();
        }
    }

    public class ReloadCylinderPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(Player.FirearmController), nameof(Player.FirearmController.ReloadCylinderMagazine));
        }

        [PatchPrefix]
        public static void Prefix(ref AmmoPack ammoPack)
        {
            if (!MultiSelect.Active)
            {
                return;
            }

            var ammo = new Il2CppSystem.Collections.Generic.List<Ammo>();
            foreach (var itemContext in MultiSelect.ItemContexts)
            {
                if (itemContext.Item is Ammo ammoItem)
                {
                    ammo.Add(ammoItem);
                }
            }

            ammoPack = new AmmoPack(ammo);
        }
    }

    public class LoadMultiBarrelWeaponPatch : ModulePatch
    {
        public static Task<IResult> CurrentTask;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(Player.PlayerInventoryController), nameof(Player.PlayerInventoryController.LoadMultiBarrelWeapon));
        }

        [PatchPostfix]
        public static void Postfix(Il2CppSystem.Threading.Tasks.Task<IResult> __result)
        {
            CurrentTask = __result.AsManaged();
        }
    }

    public class TradingTableCanAcceptPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(TradingTableGridView), nameof(TradingTableGridView.CanAccept));
        }

        [PatchPrefix]
        public static bool Prefix(TradingTableGridView __instance, DragItemContext itemContext, ref OperationResult operation, ref bool __result)
        {
            if (!MultiSelect.Active)
            {
                return true;
            }

            operation = default;
            __result = false;

            HidePreviews();

            bool firstItem = true;

            LocationInGrid hoveredLocation = __instance.CalculateItemLocation(itemContext);
            GridItemAddress hoveredAddress = new Grid.ProtectedGridItemAddress(__instance.Grid, hoveredLocation);

            DisableMerge = true;

            Stack<OperationResult> operations = new();
            foreach (DragItemContext selectedItemContext in MultiSelect.SortedItemContexts(itemContext))
            {
                if (__instance._traderAssortment.CanPrepareItemToSell(selectedItemContext.Item))
                {
                    FindOrigin = GetTargetGridAddress(itemContext, selectedItemContext, hoveredAddress);
                    FindVerticalFirst = selectedItemContext.ItemRotation == ItemRotation.Vertical;

                    operation = firstItem ?
                        ItemManipulator.Move(
                            selectedItemContext.Item,
                            new Grid.ProtectedGridItemAddress(__instance.Grid, __instance.CalculateItemLocation(selectedItemContext)),
                            __instance._traderAssortment.TraderController,
                            false) :
                        ItemManipulator.QuickFindAppropriatePlace(
                            selectedItemContext.Item,
                            __instance._traderAssortment.TraderController,
                            new Il2CppSystem.Collections.Generic.List<CompoundItem> { __instance.Grid.ParentItem as CompoundItem },
                            ItemManipulator.EMoveItemOrder.Apply,
                            false);

                    FindVerticalFirst = false;

                    if (__result = operation.Succeeded)
                    {
                        operations.Push(operation);
                        if (!firstItem) // targetItem was originally null so this is the rest of the items
                        {
                            ShowPreview(__instance, selectedItemContext, operation);
                        }
                    }
                    else
                    {
                        break;
                    }
                }
                else
                {
                    operation = default;
                    __result = false;
                    break;
                }

                firstItem = false;
            }

            DisableMerge = false;
            FindOrigin = null;

            if (!__result)
            {
                HidePreviews();
            }

            // Didn't simulate so now undo
            while (operations.Any())
            {
                operations.Pop().Value?.RollBack();
            }

            return false;
        }
    }

    public class TradingTableAcceptItemPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(TradingTableGridView), nameof(TradingTableGridView.AcceptItem));
        }

        [PatchPrefix]
        public static bool Prefix(TradingTableGridView __instance, DragItemContext itemContext, ref Il2CppSystem.Threading.Tasks.Task __result)
        {
            if (!MultiSelect.Active)
            {
                return true;
            }

            LocationInGrid hoveredLocation = __instance.CalculateItemLocation(itemContext);
            GridItemAddress hoveredAddress = new Grid.ProtectedGridItemAddress(__instance.Grid, hoveredLocation);

            itemContext.DragCancelled();
            __instance._traderAssortment.PrepareToSell(itemContext.Item, hoveredLocation);
            itemContext.CloseDependentWindows();

            DisableMerge = true;

            // For the rest of the items, still need to use quickfind
            foreach (DragItemContext selectedItemContext in MultiSelect.SortedItemContexts(itemContext, false))
            {
                FindOrigin = GetTargetGridAddress(itemContext, selectedItemContext, hoveredAddress);
                FindVerticalFirst = selectedItemContext.ItemRotation == ItemRotation.Vertical;

                OperationResult operation = ItemManipulator.QuickFindAppropriatePlace(
                    selectedItemContext.Item,
                    __instance._traderAssortment.TraderController,
                    new Il2CppSystem.Collections.Generic.List<CompoundItem> { __instance.Grid.ParentItem },
                    ItemManipulator.EMoveItemOrder.Apply,
                    true);

                FindVerticalFirst = false;

                if (operation.Failed || operation.Value is not MoveResult moveOperation || moveOperation.To is not GridItemAddress gridAddress)
                {
                    break;
                }

                __instance._traderAssortment.PrepareToSell(selectedItemContext.Item, gridAddress.LocationInGrid);
            }

            DisableMerge = false;
            FindOrigin = null;

            MultiSelect.Clear(); // explicitly clear since the items are no longer selectable
            __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
            return false;
        }
    }

    // Reimplement this method because BSG ignores the operation that is passed in and re-does the entire logic, 
    // like the dumb assholes they are
    public class TradingTableGetHighlightColorPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(TradingTableGridView), nameof(TradingTableGridView.GetHighlightColor));
        }

        [PatchPrefix]
        public static bool Prefix(TradingTableGridView __instance, ItemContext targetItemContext, ref Color __result)
        {
            if (!MultiSelect.Active || targetItemContext != null)
            {
                return true;
            }

            __result = MultiSelect.ItemContexts.All(ic => __instance._traderAssortment.CanPrepareItemToSell(ic.Item))
                ? R.GridView.ValidMoveColor
                : R.GridView.InvalidOperationColor;

            return false;
        }
    }

    public class DisableSplitPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemController), nameof(ItemController.ExecutePossibleAction), [typeof(ItemContext), typeof(Item), typeof(bool), typeof(bool)]);
        }

        [PatchPrefix]
        public static void Prefix(ref bool partialTransferOnly)
        {
            if (MultiSelect.Active)
            {
                partialTransferOnly = false;
            }
        }
    }

    public class DisableSplitTargetPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(
                typeof(ItemController),
                nameof(ItemController.ExecutePossibleAction), [typeof(ItemContext), typeof(ItemAddress), typeof(bool), typeof(bool)]);
        }

        [PatchPrefix]
        public static void Prefix(ref bool partialTransferOnly)
        {
            if (MultiSelect.Active)
            {
                partialTransferOnly = false;
            }
        }
    }

    // Reorder the grids to start with the same grid as FindOrigin, then loop around
    public class ReorderContainersPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return SwapPatches.ResolveContainerPlacement();
        }

        [PatchPrefix]
        public static void Prefix(ref Il2CppSystem.Collections.Generic.IEnumerable<IContainer> containersToPut)
        {
            var origin = CurrentDrop.UsesSearchSettings(MultiSelect.Active) ? ActiveSearch.Grid : 0;
            if (origin == 0)
            {
                return;
            }

            var list = containersToPut.ToList();
            int originIndex = list.FindIndex(container => container.Pointer == origin);
            if (originIndex < 0)
            {
                return;
            }

            var reordered = new Il2CppSystem.Collections.Generic.List<IContainer>();
            foreach (var container in list.Skip(originIndex).Concat(list.Take(originIndex)))
            {
                reordered.Add(container);
            }

            AllowFindSameSpotPatch.DisableItemAddressEquals = true;
            containersToPut = reordered;
        }

        [PatchPostfix]
        public static void Postfix()
        {
            AllowFindSameSpotPatch.DisableItemAddressEquals = false;
        }
    }

    // This is an insane way of doing this, but inside of the above method, I want ItemAddress.Equals to always return false, to allow
    // same place moves. 
    public class AllowFindSameSpotPatch : ModulePatch
    {
        public static bool DisableItemAddressEquals = false;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(ItemAddress), nameof(ItemAddress.Equals));
        }

        [PatchPrefix]
        public static bool Prefix(ref bool __result)
        {
            if (!DisableItemAddressEquals)
            {
                return true;
            }

            DisableItemAddressEquals = false; // Only do it one time (this is so hacky)
            __result = false;
            return false;
        }
    }

    // Finds a spot for an item in a grid. Starts at FindOrigin and goes right/down, then loops around
    public class FindPlaceToPutPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(Grid), nameof(Grid.GetFreeLocation));
        }

        [PatchPrefix]
        public static bool Prefix(
            Grid __instance,
            int itemMainSize,
            int itemSecondSize,
            ItemRotation rotation,
            int firstDimensionSize,
            int secondDimensionSize,
            Il2CppSystem.Collections.Generic.List<int> firstDimensionSpaces, // For each cell (left to right, top to bottom), how many spaces are open in that dimension (including that cell)
            Il2CppSystem.Collections.Generic.List<int> secondDimensionSpaces, // For each cell (left to right, top to bottom), how many spaces are open in that dimension
            bool invertDimensions,
            ref LocationInGrid __result)
        {
            if (!CurrentDrop.UsesSearchSettings(MultiSelect.Active))
            {
                return true;
            }

            var search = ActiveSearch;
            if (search.Grid != __instance.Pointer)
            {
                return true;
            }

            int firstStart = invertDimensions ? search.X : search.Y;
            int secondStart = invertDimensions ? search.Y : search.X;

            // Walks the first dimension until it finds a row/column with enough space, 
            // then walks down that row/column until it finds a column/row with enough space
            // Starts at origin, wraps around
            for (int i = 0; i < firstDimensionSize; i++)
            {
                int firstDim = (firstStart + i) % firstDimensionSize; // loop around from start
                for (int j = 0; j < secondDimensionSize; j++)
                {
                    // second dimension starts at FindOrigin, but after first dimension increases, starts back at 0
                    // e.g. there wasn't room on the first row, then on the second row we start with first column
                    int secondDim = firstDim == firstStart ? (secondStart + j) % secondDimensionSize : j;
                    if (secondDim + itemSecondSize > secondDimensionSize)
                    {
                        continue;
                    }

                    // Open spaces is a look-ahead number of open spaces in that dimension
                    // -1 means "infinite", the grid can stretch in that direction (and there's no item further in that direction)
                    int secondDimOpenSpaces = invertDimensions ?
                        secondDimensionSpaces[secondDim * firstDimensionSize + firstDim] :
                        secondDimensionSpaces[firstDim * secondDimensionSize + secondDim];
                    if (secondDimOpenSpaces >= itemSecondSize || secondDimOpenSpaces == -1)
                    {
                        bool enoughSpace = true;
                        for (int k = secondDim; enoughSpace && k < secondDim + itemSecondSize; k++)
                        {
                            int firstDimOpenSpaces = invertDimensions ?
                                firstDimensionSpaces[k * firstDimensionSize + firstDim] :
                                firstDimensionSpaces[firstDim * secondDimensionSize + k];
                            enoughSpace &= firstDimOpenSpaces >= itemMainSize || firstDimOpenSpaces == -1;
                        }

                        if (enoughSpace)
                        {
                            if (!invertDimensions)
                            {
                                __result = new LocationInGrid(secondDim, firstDim, rotation);
                                return false;
                            }
                            __result = new LocationInGrid(firstDim, secondDim, rotation);
                            return false;
                        }
                    }
                }
            }

            __result = null;
            return false;
        }
    }

    // FindFreeSpaceInGrid is called to find a spot, first with horizontal rotation then with vertical
    // Based on the FindRotation, changing the value can effectively switch the order it searches in
    public class FindSpotKeepRotationPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(Grid), nameof(Grid.FindFreeSpaceInGrid));
        }

        [PatchPrefix]
        public static void Prefix(ref int itemWidth, ref int itemHeight, ref ItemRotation rotation)
        {
            if (!CurrentDrop.UsesSearchSettings(MultiSelect.Active) || !(CurrentDrop.Search?.VerticalFirst ?? FindVerticalFirst))
            {
                return;
            }

            (itemWidth, itemHeight) = (itemHeight, itemWidth);
            rotation = rotation == ItemRotation.Horizontal ? ItemRotation.Vertical : ItemRotation.Horizontal;
        }
    }

    private static void ShowPreview(GridView gridView, DragItemContext itemContext, OperationResult operation)
    {
        GridItemAddress gridAddress = null;
        if (operation.Value is MoveResult moveOperation)
        {
            gridAddress = moveOperation.To as GridItemAddress;
        }
        else if (operation.Value is IgnoreDiscardLimitsResult noopMove)
        {
            gridAddress = itemContext.ItemAddress as GridItemAddress;
        }
        else
        {
            return;
        }

        if (gridAddress == null)
        {
            return;
        }

        gridView = ViewForGrid(gridView, gridAddress.Grid);
        if (gridView == null)
        {
            return;
        }

        Color backgroundColor = operation.Value is IgnoreDiscardLimitsResult ? ValidMoveColor : gridView.GetHighlightColor(itemContext, operation, null);

        ShowPreview(gridView, itemContext, gridAddress, backgroundColor);
    }

    private static void ShowPreview(GridView gridView, DragItemContext itemContext, GridItemAddress gridAddress, Color backgroundColor)
    {
        Image preview = UnityEngine.Object.Instantiate(gridView._highlightPanel, gridView.transform, false);
        preview.gameObject.SetActive(true);
        Previews.Add(preview);

        var itemIcon = ItemViewFactory.LoadItemIcon(itemContext.Item);
        preview.sprite = itemIcon.Sprite;
        preview.SetNativeSize();
        preview.color = gridView.R().ItemController.Examined(itemContext.Item) ? Color.white : new Color(0f, 0f, 0f, 0.85f);

        Quaternion quaternion = (gridAddress.LocationInGrid.r == ItemRotation.Horizontal) ? ItemViewFactory.HorizontalRotation : ItemViewFactory.VerticalRotation;
        preview.transform.rotation = quaternion;

        var itemSize = itemContext.Item.CalculateRotatedSize(gridAddress.LocationInGrid.r);
        LocationInGrid locationInGrid = gridAddress.LocationInGrid;

        RectTransform rectTransform = preview.rectTransform;
        rectTransform.localScale = Vector3.one;
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.anchorMin = new Vector2(0f, 1f);
        rectTransform.anchorMax = new Vector2(0f, 1f);
        rectTransform.anchoredPosition = new Vector2(locationInGrid.x * 63f, -locationInGrid.y * 63f) + new Vector2(itemSize.X * 63f / 2, -itemSize.Y * 63f / 2);

        Image background = UnityEngine.Object.Instantiate(preview, gridView.transform, false);
        background.sprite = null;
        background.color = backgroundColor;
        background.gameObject.SetActive(true);
        Previews.Add(background);

        preview.transform.SetAsLastSibling();
    }

    private static void HidePreviews()
    {
        foreach (Image preview in Previews)
        {
            if (preview != null)
            {
                UnityEngine.Object.Destroy(preview.gameObject);
            }
        }

        Previews.Clear();
    }

    private static GridItemAddress GetTargetGridAddress(
        DragItemContext itemContext, DragItemContext selectedItemContext, GridItemAddress hoveredGridAddress)
    {
        if (Settings.MultiSelectStrat.Value == MultiSelectStrategy.FirstOpenSpace)
        {
            return null;
        }

        if (Settings.MultiSelectStrat.Value == MultiSelectStrategy.OriginalSpacing &&
            itemContext.Item != selectedItemContext.Item &&
            itemContext.ItemAddress is GridItemAddress itemGridAddress &&
            selectedItemContext.ItemAddress is GridItemAddress selectedGridAddress &&
            itemGridAddress.Container.ParentItem == selectedGridAddress.Container.ParentItem)
        {
            // Shared a parent with the dragged item - try to keep position
            LocationInGrid itemLocation = MultiGrid.GetGridLocation(itemGridAddress);
            LocationInGrid selectedLocation = MultiGrid.GetGridLocation(selectedGridAddress);
            LocationInGrid hoveredLocation = MultiGrid.GetGridLocation(hoveredGridAddress);

            int xDelta = selectedLocation.x - itemLocation.x;
            int yDelta = selectedLocation.y - itemLocation.y;

            LocationInGrid newLocation = new(hoveredLocation.x + xDelta, hoveredLocation.y + yDelta, selectedLocation.r);

            return MultiGrid.GetRealAddress(hoveredGridAddress.Grid, newLocation);
        }

        return hoveredGridAddress;
    }
}