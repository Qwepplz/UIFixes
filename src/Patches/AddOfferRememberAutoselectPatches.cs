using System.Reflection;
using EFT.UI.Ragfair;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

public static class AddOfferRememberAutoselectPatches
{
    public static void Enable()
    {
        new RestoreAutoselectPatch().Enable();

        Settings.RememberAutoselectSimilar.Bind(enabled =>
        {
            if (!enabled)
            {
                Settings.AutoselectSimilar = null;
            }
        });
    }

    private static void RememberAutoselect(bool value)
    {
        if (Settings.RememberAutoselectSimilar.Value)
        {
            Settings.AutoselectSimilar = value;
        }
    }

    public class RestoreAutoselectPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(AddOfferWindow), nameof(AddOfferWindow.Awake));
        }

        [PatchPrefix]
        public static void Prefix(AddOfferWindow __instance)
        {
            if (Settings.RememberAutoselectSimilar.Value && Settings.AutoselectSimilar is bool savedValue)
            {
                __instance._autoSelectSimilar.UpdateValue(savedValue);
            }
        }

        [PatchPostfix]
        public static void Postfix(AddOfferWindow __instance)
        {
            __instance._autoSelectSimilar.onValueChanged.AddListener(RememberAutoselect);
        }
    }
}