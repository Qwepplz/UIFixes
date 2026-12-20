using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.UI.Ragfair;
using EFT.UI.WeaponModding;
using UnityEngine;

namespace UIFixes;

public static class R
{
    public abstract class Wrapper(object value)
    {
        public object Value { get; protected set; } = value;
    }

    public class UIElement(EFT.UI.UIElement value) : Wrapper(value)
    {
        public UIParent UI => value.UI;
    }

    public class UIInputNode(EFT.UI.UIInputNode value) : Wrapper(value)
    {
        public UIParent UI => value.UI;
    }

    public class CompactCharacteristicPanel(EFT.UI.CompactCharacteristicPanel value) : UIElement(value)
    {
        public ItemAttribute ItemAttribute => value.ItemAttribute;
        public ItemAttribute CompareItemAttribute => value.CompareItemAttribute;
    }

    public class GridView(object value) : Wrapper(value)
    {
        private EFT.UI.DragAndDrop.GridView View => (EFT.UI.DragAndDrop.GridView)Value;

        public ItemController ItemController => View._itemController;
        public bool NonInteractable => View._nonInteractable;
        public static Color ValidMoveColor => EFT.UI.DragAndDrop.GridView.ValidMoveColor;
        public static Color InvalidOperationColor => EFT.UI.DragAndDrop.GridView.InvalidOperationColor;
        public static Color SwapColor => EFT.UI.DragAndDrop.GridView._swapColor;
        public Il2CppSystem.Collections.Generic.Dictionary<string, ItemView> ItemViews => View.ItemViews;
    }

    public class InteractionButtonsContainer(EFT.UI.InteractionButtonsContainer value) : UIElement(value)
    {
        public SimpleContextMenu ContextMenu => value._subMenu;
        public SimpleContextMenuButton ContextMenuButton => value._subMenuButton;
    }

    public class RagfairScreen(EFT.UI.Ragfair.RagfairScreen value) : UIInputNode(value)
    {
        public OfferViewList OfferViewList => value._allOffersList;
    }

    public class CategoryView(EFT.UI.Ragfair.CategoryView value) : Wrapper(value)
    {
        public bool IsOpen => value._categoryOpen;
    }

    public class ItemUiContext(EFT.UI.ItemUiContext context) : Wrapper(context)
    {
        public ItemController ItemController => context._itemController;
        public InventoryController InventoryController => context._inventoryController;
        public Inventory Inventory => context._inventory;
        public InventoryEquipment InventoryEquipment => context._equipment;
        public DragItemContext DragItemContext => context._dragItemContext;
        public ContextInteractions<EItemInfoButton> ItemInfoInteractions
        {
            get => context._currentContextInteractions;
            set => context._currentContextInteractions = value;
        }
    }

    public class TradingItemView(EFT.UI.DragAndDrop.TradingItemView value) : Wrapper(value)
    {
        public bool IsBeingSold => value._isBeingSold.Value;
    }

    public class ModSlotView(EFT.UI.DragAndDrop.ModSlotView value) : UIElement(value)
    {
        public EFT.UI.DragAndDrop.ModSlotView.TooltipData TooltipData => value._tooltipData;
    }

    public class WeaponPreview(EFT.UI.WeaponModding.WeaponPreview value) : Wrapper(value)
    {
        public Transform PreviewPivot => value._previewPivot;
    }
}

public static class RExtentensions
{
    public static R.UIElement R(this UIElement value) => new(value);
    public static R.UIInputNode R(this UIInputNode value) => new(value);
    public static R.CompactCharacteristicPanel R(this CompactCharacteristicPanel value) => new(value);
    public static R.GridView R(this GridView value) => new(value);
    public static R.InteractionButtonsContainer R(this InteractionButtonsContainer value) => new(value);
    public static R.RagfairScreen R(this RagfairScreen value) => new(value);
    public static R.CategoryView R(this CategoryView value) => new(value);
    public static R.ItemUiContext R(this ItemUiContext value) => new(value);
    public static R.TradingItemView R(this TradingItemView value) => new(value);
    public static R.ModSlotView R(this ModSlotView value) => new(value);
    public static R.WeaponPreview R(this WeaponPreview value) => new(value);
}
