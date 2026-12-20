using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Comfort.Common;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using Il2CppTask = Il2CppSystem.Threading.Tasks.Task;
using ManagedTaskCompletionSource = System.Threading.Tasks.TaskCompletionSource;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

// A watcher simply watches for the next ItemController.RunNetworkTransaction and resolves its task when 
// that method completes by calling its callback.
// This class also manages the watchers, ensuring they are called in reverse order (LIFO).
// To use simply call NetworkTransactionWatch.WatchNext()
public class NetworkTransactionWatcher : IDisposable
{
    private static readonly Stack<NetworkTransactionWatcher> Watchers = [];

    public static void Enable()
    {
        new NetworkTransactionPatch().Enable();
        new GridNetworkTransactionPatch().Enable();
    }

    public static NetworkTransactionWatcher WatchNext()
    {
        var watcher = new NetworkTransactionWatcher();
        Watchers.Push(watcher);
        return watcher;
    }

    private Callback _innerCallback;
    private bool _started;
    private bool _disposed;
    private int _completed;
    private readonly ManagedTaskCompletionSource _source = new();

    public Task Task => _source.Task;

    protected void Watch(ref Callback callback)
    {
        _innerCallback = callback;
        callback = (Action<IResult>)Callback;
    }

    public bool Started()
    {
        return _started;
    }

    public void Dispose()
    {
        if (_disposed || _started || Watchers.Count == 0)
        {
            return;
        }

        if (Watchers.Peek() != this)
        {
            throw new InvalidOperationException("NetworkTransactionWatcher disposed out of order");
        }

        Watchers.Pop();
        _disposed = true;
        _source.TrySetCanceled();
    }

    private void Callback(IResult result)
    {
        if (Interlocked.Exchange(ref _completed, 1) != 0)
        {
            return;
        }

        var inner = _innerCallback;
        _innerCallback = null;
        try
        {
            inner?.Invoke(result);
        }
        catch
        {
            _source.TrySetCanceled();
            throw;
        }

        _source.TrySetResult();
    }

    private static NetworkTransactionWatcher[] BeginTransaction()
    {
        var watchers = Watchers.ToArray();
        Watchers.Clear();
        foreach (var watcher in watchers)
        {
            watcher._started = true;
        }

        return watchers;
    }

    private static void FailTransaction(Exception exception, NetworkTransactionWatcher[] watchers)
    {
        if (exception == null || watchers == null)
        {
            return;
        }

        foreach (var watcher in watchers)
        {
            if (exception is OperationCanceledException)
            {
                watcher._source.TrySetCanceled();
            }
            else
            {
                watcher._source.TrySetException(exception);
            }
        }
    }

    public class NetworkTransactionPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            var target = AccessTools.DeclaredMethod(
                typeof(ItemController), nameof(ItemController.RunNetworkTransaction), [typeof(IOperationResult), typeof(Callback)]);
            if (target is null || target.IsStatic || target.ReturnType != typeof(void))
            {
                throw new MissingMethodException("EFT.InventoryLogic.ItemController", "void RunNetworkTransaction(IOperationResult, Callback)");
            }

            return target;
        }

        [PatchPrefix]
        [HarmonyPriority(Priority.First)]
        public static void Prefix(ref Callback callback, out NetworkTransactionWatcher[] __state)
        {
            __state = BeginTransaction();
            foreach (var watcher in __state)
            {
                watcher.Watch(ref callback);
            }
        }

        [PatchFinalizer]
        public static void Finalizer(Exception __exception, NetworkTransactionWatcher[] __state)
        {
            FailTransaction(__exception, __state);
        }
    }

    public class GridNetworkTransactionPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            const string name = "Method_Private_Task_IOperationResult_0";
            var target = AccessTools.DeclaredMethod(typeof(GridView), name, [typeof(IOperationResult)]);
            if (target is null || target.IsStatic || target.ReturnType != typeof(Il2CppTask))
            {
                throw new MissingMethodException(typeof(GridView).FullName, $"{name}(IOperationResult)");
            }

            return target;
        }

        [PatchPrefix]
        [HarmonyPriority(Priority.First)]
        public static void Prefix(out NetworkTransactionWatcher[] __state)
        {
            __state = BeginTransaction();
        }

        [PatchPostfix]
        public static void Postfix(Il2CppTask __result, NetworkTransactionWatcher[] __state)
        {
            if (__state.Length > 0)
            {
                _ = WaitForGridTransaction(__result, __state);
            }
        }

        [PatchFinalizer]
        public static void Finalizer(Exception __exception, NetworkTransactionWatcher[] __state)
        {
            FailTransaction(__exception, __state);
        }

        private static async Task WaitForGridTransaction(Il2CppTask transaction, NetworkTransactionWatcher[] watchers)
        {
            try
            {
                await transaction.AsManaged();
                foreach (var watcher in watchers)
                {
                    watcher._source.TrySetResult();
                }
            }
            catch (Exception exception)
            {
                FailTransaction(exception, watchers);
            }
        }
    }
}
