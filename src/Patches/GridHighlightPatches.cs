using System;
using System.Reflection;
using Comfort.Common;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.UI;

namespace UIFixes;

public static class GridHighlightPatches
{
    public static void Enable()
    {
        ClassInjector.RegisterTypeInIl2Cpp<NoFitBorderLifetime>();
        new NoFitOutlinePatch().Enable();
    }

    public class NoFitOutlinePatch : ModulePatch
    {
        private static Image Template;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(GridView), nameof(GridView.HighlightItemViewPosition),
                [typeof(DragItemContext), typeof(ItemContext), typeof(bool)]);
        }

        [PatchPostfix]
        public static void PatchPostfix(GridView __instance, DragItemContext itemContext, bool preview)
        {
            if (!Settings.NoFitBorder.Value || preview)
            {
                return;
            }

            var border = __instance.transform.Find("NoFitBorder")?.gameObject;
            if (!__instance._highlightPanel.IsActive() || __instance._highlightPanel.color != GridView.InvalidOperationColor)
            {
                if (border != null)
                {
                    border.SetActive(false);
                }

                return;
            }

            if (border == null)
            {
                if (Template == null)
                {
                    Template = FindTemplate();
                    if (Template == null)
                    {
                        return;
                    }
                }

                border = new GameObject("NoFitBorder", [Il2CppType.Of<RectTransform>(), Il2CppType.Of<Image>()]);
                border.transform.SetParent(__instance.transform, false);
                var image = border.GetComponent<Image>();
                image.sprite = Template.sprite;
                image.type = Template.type;
                image.pixelsPerUnitMultiplier = Template.pixelsPerUnitMultiplier;
                image.raycastTarget = false;
                image.color = Color.red;
                border.AddComponent<NoFitBorderLifetime>().SetHighlight(__instance._highlightPanel);
            }

            IntVec2 xycellSizeStruct = itemContext.Item.CalculateRotatedSize(itemContext.ItemRotation);
            LocationInGrid locationInGrid = __instance.CalculateItemLocation(itemContext);

            int minX = locationInGrid.x;
            int minY = locationInGrid.y;
            int maxX = minX + xycellSizeStruct.X;
            int maxY = minY + xycellSizeStruct.Y;

            if (minX >= 0 && minX <= __instance.Grid.GridWidth &&
                minY >= 0 && minY <= __instance.Grid.GridHeight &&
                maxX >= 0 && maxX <= __instance.Grid.GridWidth &&
                maxY >= 0 && maxY <= __instance.Grid.GridHeight)
            {
                border.SetActive(false);
                return;
            }

            var borderRect = border.GetComponent<RectTransform>();
            borderRect.localScale = Vector3.one;
            borderRect.pivot = new Vector2(0f, 1f);
            borderRect.anchorMin = new Vector2(0f, 1f);
            borderRect.anchorMax = new Vector2(0f, 1f);
            borderRect.localPosition = Vector3.zero;

            borderRect.anchoredPosition = new Vector2(minX * 63, -minY * 63);
            borderRect.sizeDelta = new Vector2((maxX - minX) * 63, (maxY - minY) * 63);

            border.SetActive(true);
        }

        private static Image FindTemplate()
        {
            // Do this once to find a border to copy
            var someItemView = Singleton<CommonUI>.Instance.GetComponentInChildren<ItemView>();
            if (someItemView == null)
            {
                return null;
            }

            var border = someItemView.transform.Find("Border");
            if (border == null)
            {
                return null;
            }

            return border.GetComponent<Image>();
        }
    }

    private sealed class NoFitBorderLifetime(IntPtr pointer) : MonoBehaviour(pointer)
    {
        private Image _highlight;

        public void SetHighlight(Image highlight)
        {
            _highlight = highlight;
        }

        private void Update()
        {
            if (!Settings.NoFitBorder.Value || _highlight == null || !_highlight.IsActive() ||
                _highlight.color != GridView.InvalidOperationColor)
            {
                gameObject.SetActive(false);
            }
        }
    }
}
