#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace UIFixes;

internal readonly record struct GridCell(string ParentId, string GridId, int X, int Y, bool Vertical);
internal readonly record struct GridMove(string ItemId, GridCell From, GridCell To);

internal sealed class SelectionOwner<T>(Func<T?, bool> isAlive) where T : class
{
    internal T? Current { get; private set; }

    internal T? TryCreate(Func<T> create)
    {
        if (isAlive(Current))
        {
            return null;
        }

        return Current = create();
    }

    internal bool Release(T owner)
    {
        if (!ReferenceEquals(Current, owner))
        {
            return false;
        }

        Current = null;
        return true;
    }
}

internal readonly record struct GridSearch(nint Grid, int X, int Y, bool VerticalFirst, bool DisableMerge);

internal enum DropRoute
{
    Native,
    Selection,
    Reject
}

internal sealed class GridDrop
{
    private sealed class NativeCall(object owner, nint view, nint context, IEnumerable<string>? memberIds, GridSearch? search)
    {
        private readonly HashSet<string>? members = memberIds?.ToHashSet(StringComparer.Ordinal);

        internal readonly object Owner = owner;
        internal readonly GridSearch? Search = search;
        internal bool Entering = true;

        internal bool Matches(nint target, nint drag, string? childItemId)
        {
            return target == view && (drag == context || childItemId != null && members?.Contains(childItemId) == true);
        }
    }

    private enum DragPhase
    {
        Hover,
        Release,
        GridRelease
    }

    private readonly List<NativeCall> nativeCalls = [];
    private nint dragContext;
    private DragPhase phase;
    private (nint View, GridCell Hover, GridMove[] Moves)? preview;

    internal bool RollbackFailed { get; private set; }
    internal GridSearch? Search { get; private set; }

    internal bool UsesSearchSettings(bool selectionActive) => selectionActive || Search.HasValue;

    internal bool BeginDrag(bool leftButton, nint context)
    {
        if (!leftButton || context == 0 || context == dragContext)
        {
            return false;
        }

        dragContext = context;
        phase = DragPhase.Hover;
        preview = null;
        RollbackFailed = false;
        return true;
    }

    internal bool EndDrag(bool leftButton, nint context)
    {
        if (!leftButton || context == 0 || context != dragContext)
        {
            return false;
        }

        dragContext = 0;
        phase = DragPhase.Hover;
        preview = null;
        RollbackFailed = false;
        return true;
    }

    internal void RememberPreview(nint context, nint view, GridCell hover, GridMove[] moves)
    {
        if (context != 0 && context == dragContext && phase == DragPhase.Hover && !RollbackFailed && moves.Length > 0)
        {
            preview = (view, hover, moves);
        }
    }

    internal bool LeaveGrid(nint view)
    {
        if (phase == DragPhase.Hover && preview is { } shown)
        {
            if (shown.View != view)
            {
                return false;
            }

            preview = null;
        }

        return true;
    }

    internal void ClearPreview(nint context)
    {
        if (context == dragContext && phase == DragPhase.Hover)
        {
            preview = null;
        }
    }

    internal void BeginRelease(nint context)
    {
        if (context != 0 && context == dragContext && phase == DragPhase.Hover)
        {
            phase = preview.HasValue ? DragPhase.GridRelease : DragPhase.Release;
        }
    }

    internal bool IsReleasing(nint context) => context == dragContext && phase != DragPhase.Hover;

    internal bool IsReleasingGrid(nint context) => context == dragContext && phase == DragPhase.GridRelease;

    internal static bool IsInventoryGrid(bool inventoryScreen, nint controller, nint inventoryController) =>
        inventoryScreen && controller != 0 && controller == inventoryController;

    internal static bool IsSourceSearched(bool? contextSearched, bool? knownAtOrigin) =>
        contextSearched.HasValue && (knownAtOrigin ?? contextSearched.Value);

    internal GridMove[]? MatchPreview(nint context, nint view, GridCell hover, GridMove[]? moves, bool consume)
    {
        if (!IsReleasing(context) || preview is not { } shown)
        {
            return null;
        }

        if (RollbackFailed || view != shown.View || hover != shown.Hover || moves == null ||
            !shown.Moves.SequenceEqual(moves))
        {
            preview = null;
            return null;
        }

        if (consume)
        {
            preview = null;
        }

        return shown.Moves;
    }

    internal DropRoute Route(nint view, nint context, bool active, object? owner, bool validating = false, string? childItemId = null)
    {
        return Resolve(view, context, active, owner, validating, childItemId, out _);
    }

    internal DropRoute BeginGridValidation(nint view, nint context, bool active, object? owner, string? childItemId, out GridSearch? previous)
    {
        previous = Search;
        var route = Resolve(view, context, active, owner, true, childItemId, out var search);
        if (route == DropRoute.Native)
        {
            Search = search;
        }

        return route;
    }

    internal void RestoreSearch(GridSearch? previous) => Search = previous;

    private DropRoute Resolve(nint view, nint context, bool active, object? owner, bool validating, string? childItemId, out GridSearch? search)
    {
        search = null;
        if (RollbackFailed)
        {
            return DropRoute.Reject;
        }

        NativeCall? matched = null;
        foreach (var call in nativeCalls)
        {
            if (!call.Matches(view, context, validating ? childItemId : null))
            {
                continue;
            }

            if (!ReferenceEquals(owner, call.Owner) || !validating && !call.Entering)
            {
                return DropRoute.Reject;
            }

            matched = call;
        }

        if (matched != null || !active)
        {
            search = matched?.Search;
            return DropRoute.Native;
        }

        return owner == null ? DropRoute.Selection : DropRoute.Reject;
    }

    internal async Task InvokeNative(object owner, nint view, nint context, IEnumerable<string>? memberIds, Func<Task> accept, GridSearch? search = null)
    {
        var call = new NativeCall(owner, view, context, memberIds, search);
        nativeCalls.Add(call);
        try
        {
            var previous = Search;
            Task task;
            try
            {
                Search = search;
                task = accept();
            }
            finally
            {
                call.Entering = false;
                RestoreSearch(previous);
            }

            await task;
        }
        finally
        {
            nativeCalls.Remove(call);
        }
    }

    internal static bool CanUseOrigin(GridMove move, string? occupantId)
    {
        return move.From != move.To && (occupantId == null ||
            occupantId == move.ItemId && move.From.ParentId == move.To.ParentId && move.From.GridId == move.To.GridId);
    }

    internal static bool IsConfirmed(GridMove move, bool currentBatch, bool succeeded, GridCell? actual)
    {
        return currentBatch && succeeded && actual == move.To;
    }

    internal static void Rollback<T>(Stack<T> operations, Action<T> undo)
    {
        Exception? failure = null;
        while (operations.TryPop(out var applied))
        {
            try
            {
                undo(applied);
            }
            catch (Exception exception)
            {
                failure ??= exception;
            }
        }

        if (failure != null)
        {
            throw new InvalidOperationException("Grid drop rollback failed", failure);
        }
    }

    internal GridMove[]? Probe<T>(IEnumerable<T> ordered, Func<T, GridMove?> tryPlace, Action rollback)
    {
        if (RollbackFailed)
        {
            return null;
        }

        try
        {
            var items = ordered.ToArray();
            if (items.Length == 0)
            {
                return null;
            }

            var moves = new GridMove[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                if (tryPlace(items[i]) is not GridMove move)
                {
                    return null;
                }

                moves[i] = move;
            }

            return moves;
        }
        finally
        {
            try
            {
                rollback();
            }
            catch
            {
                RollbackFailed = true;
                throw;
            }
        }
    }
}
