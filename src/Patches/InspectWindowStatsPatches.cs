using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.Utilities;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UIFixes;

public static partial class InspectWindowStatsPatches
{
    public static void Enable()
    {
        new CalculateModStatsPatch().Enable();
        new CompareModStatsPatch().Enable();
        new AddShowHideModStatsButtonPatch().Enable();
        EnableFormatting();
        new FixDurabilityBarPatch().Enable();

        new HighlightSlotsPatch().Enable();
        new HighlightFilledSlotsPatch().Enable();

        new FixTraderCompatWithPatch().Enable();
    }

    public class CalculateModStatsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemSpecificationPanel), nameof(ItemSpecificationPanel.RecreateAttributeBars));
        }

        [PatchPostfix]
        public static void Postfix(ItemSpecificationPanel __instance)
        {
            if (!Settings.ShowModStats.Value || __instance._item is not Mod)
            {
                return;
            }

            var deepAttributes = GetDeepAttributes(__instance._item, out bool changed);
            if (!changed)
            {
                return;
            }

            // Clean up existing one
            if (__instance._compactBarAttributeViewers is IDisposable compactPanels)
            {
                compactPanels.Dispose();
            }

            __instance._compactBarAttributeViewers = new ViewList<ItemAttribute, CompactCharacteristicPanel>(
                deepAttributes,
                __instance._compactCharTemplate,
                __instance._compactPanel,
                (Il2CppSystem.Action<ItemAttribute, CompactCharacteristicPanel>)new Action<ItemAttribute, CompactCharacteristicPanel>(
                    (attribute, viewer) => viewer.Show(attribute, __instance._secondaryTooltip, __instance.Examined, 100)));

            if (__instance._compactBarAttributeViewers.Any())
            {
                __instance._compactBarAttributeViewers.Last().Value.OnTextWidthCalculated += __instance.CompactItemTextCalculated;
                int siblingIndex = __instance._compactBarAttributeViewers.Last().Value.Transform.GetSiblingIndex();

                foreach (var item in __instance._createdCompatibleAttrivieViewers)
                {
                    item.Value.Transform.SetSiblingIndex(++siblingIndex);
                }
            }

            __instance.ProcessCompactCells(0f);
            __instance.Compare(null);
        }
    }

    // The fundamental thing about mods is that unlike weapons, armor, etc, they do not change their own attributes when they "accept" inner mods.
    // I guess weapons figure out their stats by deeply iterating all mods, rather than just their direct mods
    // As a result, the compare method that works with weapons/armor doesn't work with mods. Normally, it "adds" the mod, clones the result, then reverts the "add". Hence
    // the compareItem is the item with the mods. But again, as mods don't change their values, we see no change.
    // I wish I could prefix Compare() and update the compare item with the deep attributes, but that only works when adding a mod
    // When removing, current item and compare item end up the same since current item never considers the mod anyway
    // So I have to forcably call the refresh values method
    public class CompareModStatsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemSpecificationPanel), nameof(ItemSpecificationPanel.Compare));
        }

        [PatchPrefix]
        public static void Prefix(Item compareItem)
        {
            if (compareItem == null)
            {
                return;
            }

            // Armor points is added in RecreateAttributeBars, but not in other places so it's missed by compare
            var armorComponents = compareItem.GetItemComponentsInChildren<ArmorComponent>(true).Where(c => c.ArmorClass > 0).ToArray<ArmorComponent>();
            if (armorComponents.Any())
            {
                float maxDurability = armorComponents.Sum(c => c.Repairable.Durability);

                var itemAttributeClass = new ItemAttribute(Il2CppSystem.Enum.ToObject(Il2CppInterop.Runtime.Il2CppType.Of<EItemAttributeId>(), (int)EItemAttributeId.ArmorPoints).Cast<Il2CppSystem.Enum>())
                {
                    Name = EItemAttributeId.ArmorPoints.GetName(),
                    Base = (Il2CppSystem.Func<float>)new Func<float>(() => maxDurability),
                    StringValue = (Il2CppSystem.Func<string>)new Func<string>(() => Math.Round(maxDurability, 1).ToString(CultureInfo.InvariantCulture)),
                    DisplayType = (Il2CppSystem.Func<EItemAttributeDisplayType>)new Func<EItemAttributeDisplayType>(() => EItemAttributeDisplayType.Compact)
                };

                compareItem.Attributes.Insert(0, itemAttributeClass);
            }
        }

        [PatchPostfix]
        public static void Postfix(ItemSpecificationPanel __instance, Item compareItem)
        {
            if (!Settings.ShowModStats.Value || compareItem is not Mod)
            {
                return;
            }

            var deepAttributes = GetDeepAttributes(compareItem, out bool changed);
            if (!changed)
            {
                return;
            }

            ItemSpecificationPanel.Method_Internal_Static_Void_ViewList_2_ItemAttribute_TPanelType_IReadOnlyCollection_1_ItemAttribute_0(
                __instance._compactBarAttributeViewers, deepAttributes);
        }
    }

    public class AddShowHideModStatsButtonPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemSpecificationPanel), nameof(ItemSpecificationPanel.InitInteractionButtonsPanel));
        }

        private static string GetLabel()
        {
            return Settings.ShowModStats.Value ? "HIDE MOD STATS" : "SHOW MOD STATS";
        }

        [PatchPostfix]
        public static void Postfix(ItemSpecificationPanel __instance, ContextInteractions<EItemInfoButton> contextInteractions)
        {
            if (__instance._item is not Mod)
            {
                return;
            }

            var buttonsContainer = __instance._interactionButtonsContainer;

            ContextMenuButton toggleButton = null;

            // Listen to the setting and the work there to handle multiple windows open at once
            void OnSettingChanged(object sender, EventArgs args)
            {
                var text = toggleButton._text;
                text.text = GetLabel();

                __instance.RecreateAttributeBars(); // rebuild stat panels
            }
            Settings.ShowModStats.SettingChanged += OnSettingChanged;

            static void OnClick()
            {
                Settings.ShowModStats.Value = !Settings.ShowModStats.Value;
            }

            void CreateButton()
            {
                Sprite sprite = ResourcesCache.Pop<Sprite>("Characteristics/Icons/Modding");
                toggleButton = (ContextMenuButton)UnityEngine.Object.Instantiate(buttonsContainer._buttonTemplate, buttonsContainer._buttonsContainer, false);
                toggleButton.Show(GetLabel(), null, sprite, OnClick, null);
                toggleButton.transform.SetSiblingIndex(toggleButton.transform.GetSiblingIndex() - 1);
                buttonsContainer.BindButton(toggleButton); // add to disposable list
            }

            // Subscribe to redraws to recreate when mods get dropped in
            contextInteractions.OnRedrawRequired += CreateButton;

            // And unsubscribe when the window goes away
            buttonsContainer.R().UI.AddDisposable((Il2CppSystem.Action)new Action(() =>
            {
                contextInteractions.OnRedrawRequired -= CreateButton;
                Settings.ShowModStats.SettingChanged -= OnSettingChanged;
            }));

            CreateButton();
        }
    }

    // Bar width is currently set to durability/100, and that 100 is pretty much hardcoded by the client
    // Just clamp the bar to keep it from overflowing
    public class FixDurabilityBarPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(DurabilityPanel), nameof(DurabilityPanel.SetValues));
        }
        [PatchPostfix]
        public static void Postfix(DurabilityPanel __instance)
        {
            __instance.Current.rectTransform.anchorMax = new Vector2(
                Mathf.Min(__instance.Current.rectTransform.anchorMax.x, 1f),
                __instance.Current.rectTransform.anchorMax.y);
        }
    }

    // Highlight compatible slots when dragging mods. Built into the game already, just need to register the inspect window SlotViews
    public class HighlightSlotsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemSpecificationPanel), nameof(ItemSpecificationPanel.Show));
        }

        [PatchPostfix]
        public static void Postfix(ItemSpecificationPanel __instance, ItemContext itemContext, ItemUiContext itemUiContext)
        {
            if (!Settings.HighlightEmptySlots.Value)
            {
                return;
            }

            itemUiContext.RegisterView(itemContext);
            __instance.R().UI.AddDisposable((Il2CppSystem.Action)new Action(() => itemUiContext.UnregisterView(itemContext)));
        }
    }

    public class HighlightFilledSlotsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(SlotView), nameof(SlotView.CheckAcceptHandler));
        }

        [PatchPostfix]
        public static void Postfix(SlotView __instance, DragItemContext dragItemContext)
        {
            if (!Settings.HighlightFilledSlots.Value)
            {
                return;
            }

            if (__instance.Slot == null || dragItemContext == null || __instance.Slot.ContainedItem == null)
            {
                return;
            }

            Slot originalSlot = __instance.Slot;
            __instance.Slot = new Slot(originalSlot, originalSlot.ParentItem as CompoundItem);
            __instance.HighlightItemViewPosition(dragItemContext, null, true);
            __instance.Slot = originalSlot;
        }
    }

    public class FixTraderCompatWithPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.FirstMethod(typeof(ItemUiContext), m => m.Name == "Configure" && m.GetParameters().Any(p => p.Name == "equipment"));
        }

        [PatchPrefix]
        public static void Prefix(ItemController itemController, ref InventoryEquipment equipment)
        {
            if (equipment == null && itemController is InventoryController inventoryController)
            {
                equipment = inventoryController.Inventory.Equipment;
            }
        }
    }

    private static Il2CppSystem.Collections.Generic.List<ItemAttribute> GetDeepAttributes(Item item, out bool changed)
    {
        changed = false;
        var itemAttributes = item.Attributes.Where(a => a.DisplayType.Invoke() == EItemAttributeDisplayType.Compact).ToList();
        foreach (var subItem in item.GetAllItems()) // This get all items, recursively
        {
            if (subItem == item)
            {
                continue;
            }

            var subAttributes = subItem.Attributes.Where(a => a.DisplayType.Invoke() == EItemAttributeDisplayType.Compact).ToList();
            itemAttributes = CombineAttributes(itemAttributes, subAttributes).ToList();
            changed = true;
        }

        var nativeAttributes = new Il2CppSystem.Collections.Generic.List<ItemAttribute>();
        foreach (var attribute in itemAttributes)
        {
            nativeAttributes.Add(attribute);
        }

        return nativeAttributes;
    }

    private static EItemAttributeId GetAttributeId(ItemAttribute attribute) => (EItemAttributeId)Il2CppSystem.Convert.ToInt32(attribute.Id);

    private static IEnumerable<ItemAttribute> CombineAttributes(IList<ItemAttribute> first, IList<ItemAttribute> second)
    {
        foreach (EItemAttributeId id in first.Select(GetAttributeId).Union(second.Select(GetAttributeId)))
        {
            var attribute = first.FirstOrDefault(a => GetAttributeId(a) == id);
            var other = second.FirstOrDefault(a => GetAttributeId(a) == id);
            if (attribute == null)
            {
                yield return other;
            }
            else if (other == null)
            {
                yield return attribute;
            }
            else
            {
                var combined = attribute.Clone();
                switch (id)
                {
                    case EItemAttributeId.EffectiveDist:
                    case EItemAttributeId.SightingRange:
                        combined.Base = (Il2CppSystem.Func<float>)new Func<float>(() => Math.Max(attribute.Base.Invoke(), other.Base.Invoke()));
                        combined.StringValue = (Il2CppSystem.Func<string>)new Func<string>(() => combined.Base.Invoke().ToString());
                        break;
                    case EItemAttributeId.Accuracy:
                    case EItemAttributeId.Recoil:
                        combined.Base = (Il2CppSystem.Func<float>)new Func<float>(() => attribute.Base.Invoke() + other.Base.Invoke());
                        combined.StringValue = (Il2CppSystem.Func<string>)new Func<string>(() => combined.Base.Invoke() + "%");
                        break;
                    case EItemAttributeId.Loudness:
                    case EItemAttributeId.Ergonomics:
                    case EItemAttributeId.Velocity:
                        combined.Base = (Il2CppSystem.Func<float>)new Func<float>(() => attribute.Base.Invoke() + other.Base.Invoke());
                        combined.StringValue = (Il2CppSystem.Func<string>)new Func<string>(() => combined.Base.Invoke().ToString());
                        break;
                    case EItemAttributeId.DurabilityBurn:
                    case EItemAttributeId.HeatFactor:
                    case EItemAttributeId.CoolFactor:
                        combined.Base = (Il2CppSystem.Func<float>)new Func<float>(() => attribute.Base.Invoke() + other.Base.Invoke());
                        combined.StringValue = (Il2CppSystem.Func<string>)new Func<string>(() => combined.Base.Invoke().ToString("P1"));
                        break;
                    case EItemAttributeId.RaidModdable:
                        break;
                    default:
                        break;
                }

                yield return combined;
            }
        }
    }

}