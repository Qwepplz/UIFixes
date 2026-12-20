using System;
using System.Reflection;
using EFT.UI;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using UnityEngine.UI;

namespace UIFixes;

public static class SliderPatches
{
    public static void Enable()
    {
        ClassInjector.RegisterTypeInIl2Cpp<SliderMouseListener>();
        new IntSliderPatch().Enable();
        new StepSliderPatch().Enable();
    }

    // Change slider values with mouse-wheel
    public class IntSliderPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(IntSlider), nameof(IntSlider.Awake), Type.EmptyTypes);
        }

        [PatchPostfix]
        public static void Postfix(IntSlider __instance)
        {
            AttachListener(__instance._slider);
        }
    }

    // Change slider values with mouse-wheel
    public class StepSliderPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(StepSlider), nameof(StepSlider.Awake), Type.EmptyTypes);
        }

        [PatchPostfix]
        public static void Postfix(StepSlider __instance)
        {
            AttachListener(__instance._slider);
        }
    }

    private static void AttachListener(Slider slider)
    {
        var listener = slider.GetComponent<SliderMouseListener>();
        if (listener == null)
        {
            listener = slider.gameObject.AddComponent<SliderMouseListener>();
        }

        listener.Init(slider);
    }

    public class SliderMouseListener(IntPtr pointer) : MonoBehaviour(pointer)
    {
        private Slider _slider;

        public void Init(Slider slider)
        {
            _slider = slider;
        }

        public void Update()
        {
            if (_slider == null)
            {
                return;
            }

            if (Input.mouseScrollDelta.y > float.Epsilon)
            {
                _slider.value = Mathf.Min(_slider.value + 1, _slider.maxValue);

            }
            else if (Input.mouseScrollDelta.y < -float.Epsilon)
            {
                _slider.value = Mathf.Max(_slider.value - 1, _slider.minValue);
            }
        }
    }
}
