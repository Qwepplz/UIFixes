using System;
using System.Reflection;
using EFT.UI;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace UIFixes;

internal sealed class ErrorScreenKeysPatch : ModulePatch
{
    public static void EnableInput()
    {
        ClassInjector.RegisterTypeInIl2Cpp<ErrorScreenKeyInput>();
        new ErrorScreenKeysPatch().Enable();
    }

    protected override MethodBase GetTargetMethod()
    {
        var method = AccessTools.DeclaredMethod(typeof(ErrorScreen), nameof(ErrorScreen.Awake), Type.EmptyTypes);
        if (method is null || method.IsStatic || method.ReturnType != typeof(void))
        {
            throw new MissingMethodException("EFT.UI.ErrorScreen", "void Awake()");
        }

        return method;
    }

    [PatchPostfix]
    private static void Postfix(ErrorScreen __instance)
    {
        __instance.gameObject.AddComponent<ErrorScreenKeyInput>().SetScreen(__instance);
    }
}

internal sealed class ErrorScreenKeyInput(IntPtr pointer) : MonoBehaviour(pointer)
{
    private ErrorScreen _screen;

    public void SetScreen(ErrorScreen screen)
    {
        _screen = screen;
    }

    private void Update()
    {
        if (_screen != null && _screen.isActiveAndEnabled &&
            (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space)))
        {
            _screen.CloseSilent();
        }
    }
}
