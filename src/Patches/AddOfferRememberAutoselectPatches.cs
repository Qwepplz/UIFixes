using System.Reflection;
using EFT.UI;
using EFT.UI.Ragfair;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace UIFixes;

public static class AddOfferRememberAutoselectPatches
{
    private static readonly string PlayerPrefKey = "UIFixes.AddOffer.AutoselectSimilar";

    public static void Enable()
    {
        new RestoreAutoselectPatch().Enable();

        Settings.RememberAutoselectSimilar.Subscribe(enabled =>
        {
            if (!enabled)
            {
                PlayerPrefs.DeleteKey(PlayerPrefKey);
                PlayerPrefs.Save();
            }
        });
    }

    private static void RememberAutoselect(bool value)
    {
        if (Settings.RememberAutoselectSimilar.Value)
        {
            PlayerPrefs.SetInt(PlayerPrefKey, value ? 1 : 0);
            PlayerPrefs.Save();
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
            if (Settings.RememberAutoselectSimilar.Value && PlayerPrefs.HasKey(PlayerPrefKey))
            {
                __instance._autoSelectSimilar.UpdateValue(PlayerPrefs.GetInt(PlayerPrefKey) == 1);
            }
        }

        [PatchPostfix]
        public static void Postfix(AddOfferWindow __instance)
        {
            __instance._autoSelectSimilar.onValueChanged.AddListener(RememberAutoselect);
        }
    }
}