using System;
using EFT.UI;
using Il2CppInterop.Runtime.Injection;

namespace UIFixes;

internal sealed class DynamicContextInteractions : EmptyContextInteractions
{
    public DynamicContextInteractions(IntPtr pointer) : base(pointer) { }

    private DynamicContextInteractions() : base(ClassInjector.DerivedConstructorPointer<DynamicContextInteractions>())
    {
        ClassInjector.DerivedConstructorBody(this);
        ClassInjector.InvokeBaseConstructor(this);
    }

    public static DynamicContextInteractions Create(ItemUiContext uiContext)
    {
        if (!ClassInjector.IsTypeRegisteredInIl2Cpp<DynamicContextInteractions>())
        {
            ClassInjector.RegisterTypeInIl2Cpp<DynamicContextInteractions>();
        }

        return new DynamicContextInteractions { UIContext = uiContext };
    }

    public override bool HasInteractions => _dynamicInteractions != null && _dynamicInteractions.Count > 0;
}
