using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Comfort.Common;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using ManagedTaskCompletionSource = System.Threading.Tasks.TaskCompletionSource;

namespace UIFixes;

public class TaskSerializerBase(IntPtr pointer) : MonoBehaviour(pointer)
{
    private static readonly List<TaskSerializerBase> Active = [];
    private ManagedTaskCompletionSource _completion;
    private Action _advance;
    private IDisposable _enumerator;

    [HideFromIl2Cpp]
    public static T Attach<T>(GameObject owner) where T : TaskSerializerBase
    {
        if (!ClassInjector.IsTypeRegisteredInIl2Cpp<TaskSerializerBase>())
        {
            ClassInjector.RegisterTypeInIl2Cpp<TaskSerializerBase>();
        }

        if (!ClassInjector.IsTypeRegisteredInIl2Cpp<T>())
        {
            ClassInjector.RegisterTypeInIl2Cpp<T>();
        }

        return owner.AddComponent<T>();
    }

    [HideFromIl2Cpp]
    public Task Initialize<T, TResult>(IEnumerable<T> items, Func<T, Task<TResult>> run, Func<T, TResult, bool> canContinue = null)
    {
        var enumerator = items.GetEnumerator();
        Task<TResult> current = null;
        _completion = new ManagedTaskCompletionSource();
        _enumerator = enumerator;
        Active.Add(this);

        _advance = () =>
        {
            if (current != null)
            {
                if (!current.IsCompleted)
                {
                    return;
                }

                if (current.IsCanceled)
                {
                    _completion.TrySetCanceled();
                    Complete();
                    return;
                }

                if (current.IsFaulted)
                {
                    _completion.TrySetException(current.Exception.InnerExceptions);
                    Complete();
                    return;
                }

                if (canContinue != null && !canContinue(enumerator.Current, current.Result))
                {
                    return;
                }
            }

            if (enumerator.MoveNext())
            {
                current = run(enumerator.Current);
            }
            else
            {
                Complete();
            }
        };

        LateUpdate();
        return _completion.Task;
    }

    [HideFromIl2Cpp]
    internal async Task<IResult> InitializeUntilFailure<T>(IEnumerable<T> items, Func<T, Task<IResult>> run)
    {
        IResult result = SuccessfulResult.New;
        await Initialize<T, IResult>(items.TakeWhile(_ => result.Succeed), async item => result = await run(item));
        return result;
    }

    [HideFromIl2Cpp]
    public Task Initialize<T>(IEnumerable<T> items, Action<T> action, Func<T, bool> canContinue = null)
    {
        return Initialize(items, item =>
        {
            action(item);
            return Task.FromResult(true);
        }, canContinue != null ? (item, _) => canContinue(item) : null);
    }

    [HideFromIl2Cpp]
    public Task Initialize<T>(IEnumerable<T> items, Func<T, Task> run, Func<T, bool> canContinue = null)
    {
        return Initialize(items, async item =>
        {
            try
            {
                await run(item);
                return true;
            }
            catch (Exception exception)
            {
                Plugin.Instance.Logger.LogError($"TaskSerializer item failed: {exception}");
                return false;
            }
        }, canContinue != null ? (item, _) => canContinue(item) : null);
    }

    public void Cancel()
    {
        if (_completion?.TrySetCanceled() == true)
        {
            Complete();
        }
    }

    public void OnDisable()
    {
        Cancel();
    }

    public void LateUpdate()
    {
        if (_advance == null || Active[^1] != this)
        {
            return;
        }

        try
        {
            _advance();
        }
        catch (Exception exception)
        {
            _completion.TrySetException(exception);
            Complete();
        }
    }

    private void Complete()
    {
        _advance = null;
        Active.Remove(this);
        var enumerator = _enumerator;
        _enumerator = null;
        try
        {
            enumerator.Dispose();
            _completion.TrySetResult();
        }
        catch (Exception exception)
        {
            _completion.TrySetException(exception);
        }
        finally
        {
            Destroy(this);
        }
    }
}