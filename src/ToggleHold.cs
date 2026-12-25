using EFT.InputSystem;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace UIFixes;

public enum ToggleHoldState
{
    Idle = 13,
    ClickOrHold = 14,
    Holding = 15
}

public sealed class ToggleHoldIdleState : InputKeyCombination.KeyCombinationState
{
    public ToggleHoldIdleState(System.IntPtr pointer) : base(pointer) { }

    public ToggleHoldIdleState(InputKeyCombination keyCombination) : base(ClassInjector.DerivedConstructorPointer<ToggleHoldIdleState>())
    {
        ClassInjector.DerivedConstructorBody(this);
        ClassInjector.InvokeBaseConstructor(this, keyCombination);
    }

    public override ECommand GetCommand(float deltaTime)
    {
        if (!CanProcess())
        {
            return ECommand.None;
        }

        HandleKeys(false);
        KeyCombination.ChangeState((InputKeyCombination.EKeyState)ToggleHoldState.ClickOrHold);
        return GetCommandInternal();
    }

    private bool CanProcess()
    {
        return GetKeysStatus(out EKeyPress ekeyPress) && (ekeyPress == EKeyPress.Down);
    }
}

public sealed class ToggleHoldClickOrHoldState : InputKeyCombination.KeyCombinationState
{
    public ToggleHoldClickOrHoldState(System.IntPtr pointer) : base(pointer) { }

    public ToggleHoldClickOrHoldState(InputKeyCombination keyCombination) : base(ClassInjector.DerivedConstructorPointer<ToggleHoldClickOrHoldState>())
    {
        ClassInjector.DerivedConstructorBody(this);
        ClassInjector.InvokeBaseConstructor(this, keyCombination);
    }

    public override void Enter()
    {
        _timer = KeyCombination.DoubleClickTimeout;
    }

    public override ECommand GetCommand(float deltaTime)
    {
        if (GetKeysStatus(out EKeyPress ekeyPress))
        {
            if (ekeyPress == EKeyPress.Hold)
            {
                HandleKeys(false);
                if (LongEnough(deltaTime))
                {
                    KeyCombination.ChangeState((InputKeyCombination.EKeyState)ToggleHoldState.Holding);
                }

                return ECommand.None;
            }
        }

        UnhandleKeys(null);
        KeyCombination.ChangeState((InputKeyCombination.EKeyState)ToggleHoldState.Idle);
        return ECommand.None;
    }

    private bool LongEnough(float deltaTime)
    {
        _timer -= deltaTime;
        return _timer <= 0f;
    }

    private float _timer;
}

public sealed class ToggleHoldHoldState : InputKeyCombination.KeyCombinationState
{
    public ToggleHoldHoldState(System.IntPtr pointer) : base(pointer) { }

    public ToggleHoldHoldState(InputKeyCombination keyCombination) : base(ClassInjector.DerivedConstructorPointer<ToggleHoldHoldState>())
    {
        ClassInjector.DerivedConstructorBody(this);
        ClassInjector.InvokeBaseConstructor(this, keyCombination);
    }

    public override ECommand GetCommand(float deltaTime)
    {
        if (GetKeysStatus(out EKeyPress ekeyPress) && ekeyPress == EKeyPress.Hold)
        {
            HandleKeys(false);
            return ECommand.None;
        }

        UnhandleKeys(null);
        KeyCombination.ChangeState((InputKeyCombination.EKeyState)ToggleHoldState.Idle);

        return KeyCombination is ToggleInputKeyCombination toggleKeyCombination ? toggleKeyCombination._disableCommand : KeyCombination._defaultCommand;
    }
}

public static class ToggleHold
{
    internal static void RegisterStates()
    {
        RegisterState<ToggleHoldIdleState>();
        RegisterState<ToggleHoldClickOrHoldState>();
        RegisterState<ToggleHoldHoldState>();
    }

    private static void RegisterState<T>() where T : InputKeyCombination.KeyCombinationState
    {
        if (!ClassInjector.IsTypeRegisteredInIl2Cpp<T>())
        {
            ClassInjector.RegisterTypeInIl2Cpp<T>();
        }
    }

    internal static void EnsureStates(InputKeyCombination combination)
    {
        var states = combination.States;
        int length = (int)ToggleHoldState.Holding + 1;
        if (states.Length >= length && states[(int)ToggleHoldState.Idle] is ToggleHoldIdleState)
        {
            return;
        }

        var expanded = new Il2CppReferenceArray<InputKeyCombination.KeyCombinationState>(System.Math.Max(states.Length, length));
        for (int i = 0; i < states.Length; i++)
        {
            expanded[i] = states[i];
        }

        expanded[(int)ToggleHoldState.Idle] = new ToggleHoldIdleState(combination);
        expanded[(int)ToggleHoldState.ClickOrHold] = new ToggleHoldClickOrHoldState(combination);
        expanded[(int)ToggleHoldState.Holding] = new ToggleHoldHoldState(combination);
        combination.States = expanded;
    }

    public static bool IsEnabled(EGameKey gameKey)
    {
        return gameKey switch
        {
            EGameKey.Aim => Settings.ToggleOrHoldAim.Value,
            EGameKey.Interact => Settings.ToggleOrHoldInteract.Value,
            EGameKey.Tactical => Settings.ToggleOrHoldTactical.Value,
            EGameKey.ToggleGoggles => Settings.ToggleOrHoldGoggles.Value,
            EGameKey.ToggleHeadLight => Settings.ToggleOrHoldHeadlight.Value,
            EGameKey.Sprint => Settings.ToggleOrHoldSprint.Value,
            EGameKey.Slot4 => IsQuickbindEnabled(EGameKey.Slot4),
            EGameKey.Slot5 => IsQuickbindEnabled(EGameKey.Slot5),
            EGameKey.Slot6 => IsQuickbindEnabled(EGameKey.Slot6),
            EGameKey.Slot7 => IsQuickbindEnabled(EGameKey.Slot7),
            EGameKey.Slot8 => IsQuickbindEnabled(EGameKey.Slot8),
            EGameKey.Slot9 => IsQuickbindEnabled(EGameKey.Slot9),
            EGameKey.Slot0 => IsQuickbindEnabled(EGameKey.Slot0),
            _ => false
        };
    }

    private static bool IsQuickbindEnabled(EGameKey gameKey)
    {
        return Quickbind.GetType(gameKey) switch
        {
            Quickbind.ItemType.Tactical => Settings.ToggleOrHoldTactical.Value,
            Quickbind.ItemType.Headlight => Settings.ToggleOrHoldHeadlight.Value,
            Quickbind.ItemType.NightVision => Settings.ToggleOrHoldGoggles.Value,
            _ => false,
        };
    }
}