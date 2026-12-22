using System.Reflection;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

public static class RememberRepairerPatches
{
    public static void Enable()
    {
        new RememberRepairerPatch().Enable();
        new DefaultMaxRepairPatch().Enable();
    }

    public class RememberRepairerPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(RepairerParametersPanel), nameof(RepairerParametersPanel.Show));
        }

        [PatchPostfix]
        public static void Postfix(RepairerParametersPanel __instance)
        {
            var tradersDropDown = __instance._tradersDropDown;
            __instance.R().UI.AddDisposable(tradersDropDown.OnValueChanged.Subscribe(index =>
            {
                if (IsValidIndex(tradersDropDown, index))
                {
                    Settings.RepairerIndex = index;
                }
            }));

            if (Settings.RepairerIndex is int savedIndex && IsValidIndex(tradersDropDown, savedIndex))
            {
                tradersDropDown.UpdateValue(savedIndex);
            }
        }

        private static bool IsValidIndex(BaseDropDownBox dropDown, int index)
        {
            var values = dropDown._values;
            return values != null && index >= 0 && index < values.Count;
        }
    }

    public class DefaultMaxRepairPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(RepairerParametersPanel), nameof(RepairerParametersPanel.TraderSelected));
        }

        [PatchPostfix]
        public static void Postfix(RepairerParametersPanel __instance)
        {
            __instance._conditionSlider._maximumSliderValueButton.onClick.Invoke();
        }
    }
}