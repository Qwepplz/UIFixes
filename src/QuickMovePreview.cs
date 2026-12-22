using System.Linq;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UIFixes;

public class QuickMovePreview(System.IntPtr pointer) : MonoBehaviour(pointer), IPointerEnterHandler, IPointerExitHandler
{
    private GameObject _targetBorder;

    private ItemContext _itemContext;
    private ItemController _itemController;
    private ItemUiContext _itemUiContext;

    private bool _hovered = false;

    public void Init(ItemContext itemContext, ItemController itemController, ItemUiContext itemUiContext)
    {
        _itemContext = itemContext;
        _itemController = itemController;
        _itemUiContext = itemUiContext;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _hovered = true;

        bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
        if (ctrlHeld != altHeld)
        {
            ShowHighlight(ctrlHeld);
        }
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _hovered = false;

        HideHighlight();
    }

    // ItemViews are pooled so this needs to be reusable
    public void Kill()
    {
        _hovered = false;

        HideHighlight();

        _itemContext = null;
        _itemController = null;
        _itemUiContext = null;
    }

    public void Update()
    {
        if (!_hovered)
        {
            return;
        }

        bool ctrlDown = Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.RightControl);
        bool ctrlUp = Input.GetKeyUp(KeyCode.LeftControl) || Input.GetKeyUp(KeyCode.RightControl);
        bool altDown = Input.GetKeyDown(KeyCode.LeftAlt) || Input.GetKeyDown(KeyCode.RightAlt);
        bool altUp = Input.GetKeyUp(KeyCode.LeftAlt) || Input.GetKeyUp(KeyCode.RightAlt);

        if (ctrlDown || altDown)
        {
            ShowHighlight(ctrlDown);
        }
        else if (ctrlUp || altUp)
        {
            HideHighlight();
        }
    }

    private void ShowHighlight(bool quickMove)
    {
        bool shown = quickMove ? TryShowMoveHighlight() : TryShowEquipHighlight();
        if (!shown)
        {
            HideHighlight();
        }
    }

    private bool TryShowMoveHighlight()
    {
        if (!Settings.HighlightQuickMove.Value)
        {
            return false;
        }

        if (_itemUiContext == null || !_itemContext.Searched)
        {
            return false;
        }

        if (MultiSelect.Active)
        {
            // Special handling for multiselect, which behaves a little different
            MultiSelectPatches.DisableMerge = !Settings.MultiQuickMoveMerge.Value;
            MultiSelectPatches.IgnoreItemParent = true;
        }

        var quickMoveOperation = _itemUiContext.QuickFindAppropriatePlace(_itemContext, _itemController, false, false, true);

        MultiSelectPatches.DisableMerge = false;
        MultiSelectPatches.IgnoreItemParent = false;

        if (quickMoveOperation.Failed || !_itemController.CanExecute(quickMoveOperation.Value))
        {
            return false;
        }

        ItemAddress toAddress = null;
        if (quickMoveOperation.Value is IPossibleDestroyResult possibleDestroyResult)
        {
            toAddress = possibleDestroyResult.To;
        }
        else if (quickMoveOperation.Value is ITransferOrMergeResult transferOrMergeResult)
        {
            toAddress = transferOrMergeResult.TargetItem.CurrentAddress;
        }
        else
        {
            return false;
        }

        if (toAddress is GridItemAddress gridAddress)
        {
            var targetGridView = _itemController.Views.FirstOrDefault(view => view is GridView gridView && gridView.Grid == gridAddress.Grid) as GridView;
            return targetGridView != null && HighlightGridLocation(targetGridView, gridAddress);
        }

        return toAddress is SlotItemAddress slotAddress && HighlightSlot(slotAddress);
    }

    private bool TryShowEquipHighlight()
    {
        if (!Settings.HighlightQuickEquip.Value)
        {
            return false;
        }

        if (_itemUiContext == null || !_itemContext.Searched)
        {
            return false;
        }

        var equipment = _itemUiContext.R().InventoryEquipment;
        if (equipment.IsItemEquipped(_itemContext.Item))
        {
            return false;
        }

        var itemAddress = equipment.FindSlotToPickUp(_itemContext.Item);
        return itemAddress is SlotItemAddress slotAddress && HighlightSlot(slotAddress);
    }

    private bool HighlightGridLocation(GridView gridView, GridItemAddress gridAddress)
    {
        SetHighlightTarget(gridView.transform);
        if (_targetBorder == null)
        {
            return false;
        }

        IntVec2 xycellSizeStruct = _itemContext.Item.CalculateRotatedSize(gridAddress.LocationInGrid.r);

        int minX = gridAddress.LocationInGrid.x;
        int minY = gridAddress.LocationInGrid.y;
        int maxX = minX + xycellSizeStruct.X;
        int maxY = minY + xycellSizeStruct.Y;

        var borderRect = _targetBorder.RectTransform();
        borderRect.localScale = Vector3.one;
        borderRect.pivot = new Vector2(0f, 1f);
        borderRect.anchorMin = new Vector2(0f, 1f);
        borderRect.anchorMax = new Vector2(0f, 1f);
        borderRect.localPosition = Vector3.zero;

        borderRect.anchoredPosition = new Vector2(minX * 63, -minY * 63);
        borderRect.sizeDelta = new Vector2((maxX - minX) * 63, (maxY - minY) * 63);

        _targetBorder.transform.SetAsLastSibling();
        _targetBorder.SetActive(true);
        return true;
    }

    private bool HighlightSlot(SlotItemAddress slotAddress)
    {
        var targetSlotView = _itemController.Views.FirstOrDefault(view => view is SlotView slotView && slotView.Slot == slotAddress.Slot) as SlotView;
        if (targetSlotView == null)
        {
            return false;
        }

        // Bags are weird, test for Slot Panel
        var slotTransform = targetSlotView.transform;
        var slotPanel = slotTransform.Find("Slot Panel");
        SetHighlightTarget(slotPanel != null ? slotPanel : slotTransform);

        if (_targetBorder == null)
        {
            return false;
        }

        var borderRect = _targetBorder.RectTransform();
        borderRect.localScale = Vector3.one;
        borderRect.pivot = new Vector2(0f, 0f);
        borderRect.anchorMin = new Vector2(0f, 0f);
        borderRect.anchorMax = new Vector2(1f, 1f);

        _targetBorder.transform.SetAsLastSibling();
        _targetBorder.SetActive(true);
        return true;
    }

    private void SetHighlightTarget(Transform target)
    {
        var border = GetTargetBorder(target);
        if (_targetBorder != border)
        {
            HideHighlight();
        }

        _targetBorder = border;
    }

    private void HideHighlight()
    {
        if (_targetBorder == null)
        {
            return;
        }

        _targetBorder.SetActive(false);
        _targetBorder = null;
    }

    private GameObject GetTargetBorder(Transform target)
    {
        var existingBorder = target.Find("TargetBorder");
        if (existingBorder)
        {
            return existingBorder.gameObject;
        }

        var borderTemplate = transform.Find("Border");
        if (!borderTemplate)
        {
            return null;
        }

        var templateImage = borderTemplate.GetComponent<Image>();
        if (!templateImage)
        {
            return null;
        }

        var border = new GameObject("TargetBorder", [Il2CppType.Of<RectTransform>(), Il2CppType.Of<Image>()]);
        border.transform.SetParent(target, false);

        var image = border.GetComponent<Image>();
        image.sprite = templateImage.sprite;
        image.type = templateImage.type;
        image.pixelsPerUnitMultiplier = templateImage.pixelsPerUnitMultiplier;
        image.fillCenter = templateImage.fillCenter;
        image.preserveAspect = templateImage.preserveAspect;
        image.color = Color.yellow;
        image.raycastTarget = false;

        var templateRect = templateImage.rectTransform;
        var borderRect = image.rectTransform;
        borderRect.anchorMin = templateRect.anchorMin;
        borderRect.anchorMax = templateRect.anchorMax;
        borderRect.pivot = templateRect.pivot;
        borderRect.sizeDelta = templateRect.sizeDelta;
        borderRect.anchoredPosition3D = templateRect.anchoredPosition3D;

        return border;
    }
}