using System.Reflection;
using ChatShared;
using EFT;
using EFT.UI;
using EFT.UI.Chat;
using EFT.UI.Screens;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

public static class KeepMessagesOpenPatches
{
    private static bool ReopenMessages = false;

    public static void Enable()
    {
        new SniffChatPanelClosePatch().Enable();
        new ReopenMessagesPatch().Enable();
    }

    public class SniffChatPanelClosePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(
                typeof(ChatScreen), nameof(ChatScreen.ProcessRewards), [typeof(Il2CppReferenceArray<DialogueChatMessage>)]);
        }

        [PatchPostfix]
        public static void Postfix()
        {
            if (Settings.KeepMessagesOpen.Value)
            {
                ReopenMessages = true;
            }
        }
    }

    public class ReopenMessagesPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(
                typeof(MainMenuShowOperation), nameof(MainMenuShowOperation.ScreenChangeHandler), [typeof(EEftScreenType)]);
        }

        [PatchPostfix]
        public static void Postfix(MainMenuShowOperation __instance, EEftScreenType eftScreenType)
        {
            if (Settings.KeepMessagesOpen.Value && eftScreenType != EEftScreenType.TransferItems && ReopenMessages)
            {
                ReopenMessages = false;
                __instance.ShowScreen(EMenuType.Chat, true);
            }
        }
    }
}
