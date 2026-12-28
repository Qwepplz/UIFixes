namespace UIFixes.Test;

[TestClass]
public class GridDropTests
{
    private static readonly GridMove A = new("A", new("rig", "p1", 0, 0, false), new("bag", "g1", 3, 2, false));
    private static readonly GridMove B = new("B", new("rig", "p1", 1, 0, true), new("bag", "g1", 4, 2, true));
    private static readonly GridMove C = new("C", new("rig", "p1", 2, 0, false), new("bag", "g2", 0, 0, false));

    [TestMethod]
    public void ReleaseKeepsVisibleMovesAndConsumesOnce()
    {
        Assert.IsTrue(drop.BeginDrag(true, 10));
        GridMove[] shown = [A, B, C];
        drop.RememberPreview(10, 20, A.To, shown);
        Assert.IsFalse(drop.IsReleasing(10));
        drop.BeginRelease(10);
        Assert.IsTrue(drop.IsReleasing(10));
        Assert.IsTrue(drop.LeaveGrid(20));
        drop.ClearPreview(10);
        drop.RememberPreview(10, 20, A.To, [A, C, B]);

        CollectionAssert.AreEqual(shown, drop.MatchPreview(10, 20, A.To, [A, B, C], consume: false));
        CollectionAssert.AreEqual(shown, drop.MatchPreview(10, 20, A.To, [A, B, C], consume: true));
        Assert.IsTrue(drop.IsReleasingGrid(10));
        Assert.IsNull(drop.MatchPreview(10, 20, A.To, shown, consume: true));
    }

    [TestMethod]
    public void LatestHoverWins()
    {
        drop.BeginDrag(true, 10);
        drop.RememberPreview(10, 21, A.To, [A, B]);
        drop.RememberPreview(10, 20, A.To, [A, C]);
        Assert.IsFalse(drop.LeaveGrid(21));
        drop.ClearPreview(11);
        drop.BeginRelease(10);

        CollectionAssert.AreEqual(new[] { A, C }, drop.MatchPreview(10, 20, A.To, [A, C], consume: true));
    }

    [TestMethod]
    public void RejectsChangedPreview()
    {
        VerifyRejected(11, 20, A.To, [A, B, C]);
        VerifyRejected(10, 21, A.To, [A, B, C]);
        VerifyRejected(10, 20, B.To, [A, B, C]);
        VerifyRejected(10, 20, A.To, [A, B]);
        VerifyRejected(10, 20, A.To, [A, C, B]);
        VerifyRejected(10, 20, A.To, [A, B with { ItemId = "D" }, C]);
        VerifyRejected(10, 20, A.To, [A, B with { From = C.From }, C]);
        VerifyRejected(10, 20, A.To, [A, B with { To = B.To with { ParentId = "bag2" } }, C]);
        VerifyRejected(10, 20, A.To, [A, B with { To = B.To with { GridId = "g2" } }, C]);
        VerifyRejected(10, 20, A.To, [A, B with { To = B.To with { X = B.To.X + 1 } }, C]);
        VerifyRejected(10, 20, A.To, [A, B with { To = B.To with { Vertical = false } }, C]);
        VerifyRejected(10, 20, A.To, null);
        VerifyRejected(10, 20, A.To, []);

        void VerifyRejected(nint context, nint view, GridCell hover, GridMove[]? moves)
        {
            Assert.IsTrue(drop.BeginDrag(true, 10));
            drop.RememberPreview(10, 20, A.To, [A, B, C]);
            drop.BeginRelease(10);
            Assert.IsNull(drop.MatchPreview(context, view, hover, moves, consume: false));
            if (context != 10)
            {
                Assert.IsNotNull(drop.MatchPreview(10, 20, A.To, [A, B, C], consume: false));
            }
            Assert.IsTrue(drop.EndDrag(true, 10));
        }
    }

    [TestMethod]
    public void InvalidHoverCannotBeReused()
    {
        VerifyInvalidation(() => Assert.IsTrue(drop.LeaveGrid(20)));
        VerifyInvalidation(() => drop.ClearPreview(10));
        VerifyInvalidation(() => drop.EndDrag(true, 10));

        drop.BeginDrag(true, 10);
        drop.RememberPreview(10, 20, A.To, [A, B]);
        drop.ClearPreview(10);
        drop.RememberPreview(10, 20, A.To, [A, C]);
        drop.BeginRelease(10);
        Assert.IsNotNull(drop.MatchPreview(10, 20, A.To, [A, C], consume: true));

        void VerifyInvalidation(Action invalidate)
        {
            Assert.IsTrue(drop.BeginDrag(true, 10));
            drop.RememberPreview(10, 20, A.To, [A, B]);
            invalidate();
            drop.BeginRelease(10);
            Assert.IsNull(drop.MatchPreview(10, 20, A.To, [A, B], consume: true));
            drop.EndDrag(true, 10);
        }
    }

    [TestMethod]
    public void ReleaseIsIsolatedByDrag()
    {
        drop.BeginDrag(true, 10);
        drop.RememberPreview(10, 20, A.To, [A, B]);
        drop.BeginRelease(11);
        Assert.IsFalse(drop.IsReleasing(10));

        drop.BeginDrag(true, 11);
        drop.RememberPreview(11, 20, A.To, [A, C]);
        Assert.IsFalse(drop.EndDrag(true, 10));
        drop.BeginRelease(11);
        Assert.IsNotNull(drop.MatchPreview(11, 20, A.To, [A, C], consume: true));
    }

    [TestMethod]
    public void RestrictsInventoryGridToLocalController()
    {
        Assert.IsTrue(GridDrop.IsInventoryGrid(true, 10, 10));
        Assert.IsFalse(GridDrop.IsInventoryGrid(false, 10, 10));
        Assert.IsFalse(GridDrop.IsInventoryGrid(true, 10, 11));
        Assert.IsFalse(GridDrop.IsInventoryGrid(true, 0, 0));
    }

    [TestMethod]
    public void UsesKnownItemStateForRecreatedSource()
    {
        Assert.IsTrue(GridDrop.IsSourceSearched(contextSearched: false, knownAtOrigin: true));
        Assert.IsFalse(GridDrop.IsSourceSearched(contextSearched: true, knownAtOrigin: false));
    }

    [TestMethod]
    public void KeepsOriginalSearchStateWithoutRecreatingSource()
    {
        Assert.IsTrue(GridDrop.IsSourceSearched(contextSearched: true, knownAtOrigin: null));
        Assert.IsFalse(GridDrop.IsSourceSearched(contextSearched: false, knownAtOrigin: null));
    }

    [TestMethod]
    public void MissingSourceCannotAuthorizeMove()
    {
        Assert.IsFalse(GridDrop.IsSourceSearched(contextSearched: null, knownAtOrigin: null));
        Assert.IsFalse(GridDrop.IsSourceSearched(contextSearched: null, knownAtOrigin: true));
    }

    [TestMethod]
    public void ChangedDestinationCannotFallBackOnRelease()
    {
        drop.BeginDrag(true, 10);
        drop.RememberPreview(10, 20, A.To, [A, B, C]);
        Assert.IsFalse(drop.IsReleasingGrid(10));
        drop.BeginRelease(10);
        Assert.IsFalse(drop.IsReleasingGrid(11));
        var moved = B with { To = B.To with { X = 0, Y = 6 } };
        Assert.IsNull(drop.MatchPreview(10, 20, A.To, [A, moved, C], consume: false));
        Assert.IsTrue(drop.IsReleasingGrid(10));
        Assert.IsNull(drop.MatchPreview(10, 20, A.To, [A, B, C], consume: true));
        Assert.IsTrue(drop.EndDrag(true, 10));
        Assert.IsFalse(drop.IsReleasingGrid(10));
    }

    [TestMethod]
    public void FreezesSelectionBeforeFirstTrial()
    {
        var source = new List<GridMove> { A, B, C };
        int rollbacks = 0;
        var moves = drop.Probe(source, move =>
        {
            source.Clear();
            return move;
        }, () => rollbacks++);

        CollectionAssert.AreEqual(new[] { A, B, C }, moves);
        Assert.AreEqual(1, rollbacks);
    }

    [TestMethod]
    public void DistinguishesGridAndRotation()
    {
        Assert.AreNotEqual(B.To, B.To with { ParentId = "otherBag" });
        Assert.AreNotEqual(B.To, B.To with { GridId = "g2" });
        Assert.AreNotEqual(B.To, B.To with { Vertical = false });
    }

    [TestMethod]
    public void RejectsPartialPlanAndRollsBackInReverse()
    {
        VerifyRollback(false);
    }

    [TestMethod]
    public void RollsBackWhenTrialThrows()
    {
        VerifyRollback(true);
    }

    private readonly GridDrop drop = new();

    private void VerifyRollback(bool throws)
    {
        var applied = new Stack<string>();
        var undone = new List<string>();
        int rollbacks = 0;

        GridMove? Trial(GridMove move)
        {
            if (move == C)
            {
                return throws ? throw new InvalidOperationException() : null;
            }

            applied.Push(move.ItemId);
            return move;
        }

        void Undo()
        {
            rollbacks++;
            GridDrop.Rollback(applied, undone.Add);
        }

        GridMove[]? Probe() => drop.Probe(new[] { A, B, C }, Trial, Undo);
        if (throws)
        {
            Assert.ThrowsException<InvalidOperationException>(() => Probe());
        }
        else
        {
            Assert.IsNull(Probe());
        }

        Assert.AreEqual(1, rollbacks);
        CollectionAssert.AreEqual(new[] { "B", "A" }, undone);
    }

    [TestMethod]
    public void RejectsChangedMove()
    {
        Assert.AreNotEqual(B, B with { ItemId = "other" });
        Assert.AreNotEqual(B, B with { From = B.From with { X = 2 } });
        Assert.AreNotEqual(B, B with { From = B.From with { Vertical = false } });
        Assert.AreNotEqual(B, B with { To = B.To with { GridId = "g2" } });
    }

    [TestMethod]
    public void RequiresSuccessfulMatchingPosition()
    {
        Assert.IsTrue(GridDrop.IsConfirmed(B, true, true, B.To));
        Assert.IsFalse(GridDrop.IsConfirmed(B, true, false, B.To));
        Assert.IsFalse(GridDrop.IsConfirmed(B, true, true, null));
        Assert.IsFalse(GridDrop.IsConfirmed(B, true, true, B.From));
        Assert.IsFalse(GridDrop.IsConfirmed(B, true, true, B.To with { Vertical = false }));
        Assert.IsFalse(GridDrop.IsConfirmed(B, true, true, B.To with { ParentId = "otherBag" }));
        Assert.IsFalse(GridDrop.IsConfirmed(B, true, true, B.To with { GridId = "g2" }));
        Assert.IsFalse(GridDrop.IsConfirmed(B, true, true, B.To with { Y = 3 }));
    }

    [TestMethod]
    public void IgnoresLateCompletionAfterCancel()
    {
        Assert.IsFalse(GridDrop.IsConfirmed(B, false, true, B.To));
    }

    [TestMethod]
    public void RejectsEmptyPlan()
    {
        int rollbacks = 0;
        Assert.IsNull(drop.Probe(Array.Empty<GridMove>(), move => move, () => rollbacks++));
        Assert.AreEqual(1, rollbacks);
    }

    [TestMethod]
    public void ContinuesRollbackAfterUndoFails()
    {
        var applied = new Stack<GridMove>(new[] { A, B, C });
        var undone = new List<string>();
        var failure = new InvalidOperationException();
        var error = Assert.ThrowsException<InvalidOperationException>(() => GridDrop.Rollback(applied, move =>
        {
            undone.Add(move.ItemId);
            if (move == B)
            {
                throw failure;
            }
        }));

        Assert.AreSame(failure, error.InnerException);
        CollectionAssert.AreEqual(new[] { "C", "B", "A" }, undone);
    }

    [TestMethod]
    public void RejectsConcurrentSelectionAndIgnoresStaleRelease()
    {
        var owners = new SelectionOwner<object>(owner => owner != null);
        var first = owners.TryCreate(() => new object());
        Assert.IsNotNull(first);
        Assert.IsNull(owners.TryCreate(() => throw new InvalidOperationException()));
        Assert.AreSame(first, owners.Current);
        Assert.IsTrue(owners.Release(first));

        var second = owners.TryCreate(() => new object());
        Assert.IsNotNull(second);
        Assert.IsFalse(owners.Release(first));
        Assert.AreSame(second, owners.Current);
    }

    [TestMethod]
    public void BlocksFurtherTrialsUntilNextDragAfterRollbackFails()
    {
        Assert.IsTrue(drop.BeginDrag(true, 10));
        var applied = new Stack<GridMove>();
        GridMove? Place(GridMove move)
        {
            applied.Push(move);
            return move;
        }

        void Undo() => GridDrop.Rollback(applied, move =>
        {
            if (move == B)
            {
                throw new InvalidOperationException();
            }
        });

        Assert.ThrowsException<InvalidOperationException>(() => drop.Probe(new[] { A, B }, Place, Undo));
        Assert.IsTrue(drop.RollbackFailed);
        Assert.IsNull(drop.Probe(new[] { A, B }, Place, Undo));
        Assert.IsNull(drop.Probe(new[] { A, B }, Place, Undo));
        Assert.AreEqual(0, applied.Count);
        Assert.IsTrue(drop.BeginDrag(true, 11));
        Assert.IsNotNull(drop.Probe(new[] { A, B }, move => move, () => { }));
    }

    [TestMethod]
    public void CanRetryOrdinaryRejectionInSameDrag()
    {
        Assert.IsNull(drop.Probe(new[] { A }, _ => null, () => { }));
        Assert.IsFalse(drop.RollbackFailed);
        Assert.IsNotNull(drop.Probe(new[] { A }, move => move, () => { }));
    }

    [TestMethod]
    public void AllowsOnlyOwnOverlapInTheSameGrid()
    {
        var overlap = A with { To = A.From with { X = A.From.X + 1 } };
        Assert.IsTrue(GridDrop.CanUseOrigin(overlap, null));
        Assert.IsTrue(GridDrop.CanUseOrigin(overlap, A.ItemId));
        Assert.IsFalse(GridDrop.CanUseOrigin(overlap, B.ItemId));
        Assert.IsFalse(GridDrop.CanUseOrigin(overlap with { To = overlap.To with { GridId = "p2" } }, A.ItemId));
        Assert.IsFalse(GridDrop.CanUseOrigin(overlap with { To = overlap.To with { ParentId = "bag" } }, A.ItemId));
        Assert.IsFalse(GridDrop.CanUseOrigin(A with { To = A.From }, A.ItemId));
        Assert.IsTrue(GridDrop.CanUseOrigin(A with { To = A.From with { Vertical = true } }, A.ItemId));
    }

    [TestMethod]
    public async Task OnlyTheQueuedCallCanReenterDuringNativeDispatch()
    {
        var owner = new object();
        var pending = new TaskCompletionSource();
        var task = drop.InvokeNative(owner, 1, 2, null, () =>
        {
            Assert.AreEqual(DropRoute.Native, drop.Route(1, 2, true, owner));
            Assert.AreEqual(DropRoute.Reject, drop.Route(1, 3, true, owner));
            Assert.AreEqual(DropRoute.Reject, drop.Route(4, 2, true, owner));
            return pending.Task;
        });

        Assert.IsFalse(task.IsCompleted);
        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 2, true, owner));
        Assert.AreEqual(DropRoute.Reject, drop.Route(4, 3, true, owner, validating: true));
        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 3, true, owner, validating: true));
        Assert.AreEqual(DropRoute.Native, drop.Route(1, 2, true, owner, validating: true));
        Assert.AreEqual(DropRoute.Native, drop.Route(4, 3, false, owner));
        pending.SetResult();
        await task;

        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 2, true, owner, validating: true));
        Assert.AreEqual(DropRoute.Selection, drop.Route(1, 2, true, null));
    }

    [TestMethod]
    public async Task RestoresDispatchAfterSynchronousFailure()
    {
        var owner = new object();
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() =>
            drop.InvokeNative(owner, 1, 2, null, () => throw new InvalidOperationException()));
        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 2, true, owner, validating: true));
    }

    [TestMethod]
    public async Task CollectiveValidationIsBoundToOwnerViewAndMember()
    {
        var oldOwner = new object();
        var owner = new object();
        var oldPending = new TaskCompletionSource();
        var pending = new TaskCompletionSource();
        var old = drop.InvokeNative(oldOwner, 1, 2, ["A"], () => oldPending.Task);
        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 4, true, owner, true, "A"));
        var current = drop.InvokeNative(owner, 1, 2, ["A", "B"], () => pending.Task);
        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 4, true, owner, true, "A"));
        Assert.AreEqual(DropRoute.Native, drop.Route(1, 5, true, owner, true, "B"));
        oldPending.SetResult();
        await old;

        Assert.AreEqual(DropRoute.Native, drop.Route(1, 4, true, owner, true, "A"));
        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 4, true, owner, false, "A"));
        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 4, true, owner, true, "other"));
        Assert.AreEqual(DropRoute.Reject, drop.Route(6, 4, true, owner, true, "A"));
        pending.SetResult();
        await current;
        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 4, true, owner, true, "A"));
    }

    [TestMethod]
    public void UnrelatedEventsCannotUnlockFailedDrag()
    {
        Assert.IsTrue(drop.BeginDrag(true, 10));
        Assert.ThrowsException<InvalidOperationException>(() =>
            drop.Probe(new[] { A }, move => move, () => throw new InvalidOperationException()));

        Assert.IsFalse(drop.BeginDrag(false, 20));
        Assert.IsFalse(drop.EndDrag(false, 20));
        Assert.IsFalse(drop.EndDrag(false, 10));
        Assert.IsFalse(drop.BeginDrag(true, 0));
        Assert.IsFalse(drop.BeginDrag(true, 10));
        Assert.IsFalse(drop.EndDrag(true, 20));
        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 10, false, null));
        Assert.IsNull(drop.Probe(new[] { A }, _ => throw new InvalidOperationException(), () => { }));

        Assert.IsTrue(drop.EndDrag(true, 10));
        Assert.IsFalse(drop.RollbackFailed);
        Assert.IsFalse(drop.EndDrag(true, 10));
        Assert.AreEqual(DropRoute.Selection, drop.Route(1, 11, true, null));
    }

    [TestMethod]
    public async Task ReleasedOwnerCannotValidateAgainstFreshSelection()
    {
        var owners = new SelectionOwner<object>(owner => owner != null);
        var original = owners.TryCreate(() => new object());
        Assert.IsNotNull(original);
        var pending = new TaskCompletionSource();
        var task = drop.InvokeNative(original, 1, 2, ["A"], () => pending.Task);

        Assert.IsTrue(owners.Release(original));
        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 2, true, owners.Current, validating: true));
        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 4, true, owners.Current, true, "A"));
        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 2, false, owners.Current, validating: true));
        Assert.AreEqual(DropRoute.Selection, drop.Route(1, 5, true, owners.Current, validating: true));
        Assert.AreEqual(DropRoute.Selection, drop.Route(6, 4, true, owners.Current, true, "A"));

        pending.SetResult();
        await task;
        Assert.AreEqual(DropRoute.Selection, drop.Route(1, 2, true, null, validating: true));
    }

    [TestMethod]
    public async Task OlderNativeCallStaysIsolatedWhenNewerTaskFinishesFirst()
    {
        var oldPending = new TaskCompletionSource();
        var old = drop.InvokeNative(new object(), 1, 2, ["A"], () => oldPending.Task);
        var owner = new object();
        await drop.InvokeNative(owner, 1, 4, ["A"], () =>
        {
            Assert.AreEqual(DropRoute.Reject, drop.Route(1, 5, true, owner, true, "A"));
            Assert.AreEqual(DropRoute.Native, drop.Route(1, 4, true, owner));
            return Task.CompletedTask;
        });

        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 2, true, null, validating: true));
        Assert.AreEqual(DropRoute.Reject, drop.Route(1, 5, true, null, true, "A"));
        Assert.AreEqual(DropRoute.Selection, drop.Route(1, 4, true, null, validating: true));
        oldPending.SetResult();
        await old;
        Assert.AreEqual(DropRoute.Selection, drop.Route(1, 5, true, null, true, "A"));
    }

    [TestMethod]
    public async Task RestoresGridSearchOnlyDuringMatchingValidation()
    {
        var owner = new object();
        var search = new GridSearch(7, 4, 2, true, true);
        var pending = new TaskCompletionSource();
        var task = drop.InvokeNative(owner, 1, 2, ["A"], () =>
        {
            Assert.AreEqual(search, drop.Search);
            return pending.Task;
        }, search);

        Assert.IsNull(drop.Search);
        Assert.AreEqual(DropRoute.Reject, drop.BeginGridValidation(1, 4, true, owner, "other", out _));
        Assert.AreEqual(DropRoute.Reject, drop.BeginGridValidation(1, 4, true, null, "A", out _));
        Assert.IsNull(drop.Search);
        Assert.AreEqual(DropRoute.Native, drop.BeginGridValidation(1, 4, true, owner, "A", out var previous));
        Assert.AreEqual(search, drop.Search);
        Assert.AreEqual(DropRoute.Native, drop.BeginGridValidation(1, 2, true, owner, null, out var nested));
        drop.RestoreSearch(nested);
        Assert.AreEqual(search, drop.Search);
        drop.RestoreSearch(previous);
        Assert.IsNull(drop.Search);

        pending.SetResult();
        await task;
        Assert.AreEqual(DropRoute.Selection, drop.BeginGridValidation(1, 4, true, null, "A", out _));
        Assert.IsNull(drop.Search);
    }

    [TestMethod]
    public async Task FailedNativeCallDoesNotLeakSearchSettings()
    {
        var search = new GridSearch(0, 0, 0, true, false);
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() =>
            drop.InvokeNative(new object(), 1, 2, null, () =>
            {
                Assert.AreEqual(search, drop.Search);
                throw new InvalidOperationException();
            }, search));
        Assert.IsNull(drop.Search);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CollectiveChildValidationSurvivesViewRecycling(bool releaseOwner)
    {
        var owners = new SelectionOwner<object>(owner => owner != null);
        var owner = owners.TryCreate(() => new object());
        Assert.IsNotNull(owner);
        var pending = new TaskCompletionSource();
        var search = new GridSearch(7, 4, 2, true, true);
        var members = new List<string> { "A", "B" };
        var task = drop.InvokeNative(owner, 1, 2, members, () => pending.Task, search);

        if (releaseOwner)
        {
            Assert.IsTrue(owners.Release(owner));
        }

        var expected = releaseOwner ? DropRoute.Reject : DropRoute.Native;
        Assert.AreEqual(expected, drop.BeginGridValidation(1, 4, true, owners.Current, "A", out var previous));
        Assert.AreEqual(releaseOwner ? null : search, drop.Search);
        drop.RestoreSearch(previous);

        members[1] = "C";
        Assert.AreEqual(expected, drop.BeginGridValidation(1, 5, true, owners.Current, "B", out previous));
        Assert.AreEqual(releaseOwner ? null : search, drop.Search);
        drop.RestoreSearch(previous);
        Assert.AreEqual(releaseOwner ? DropRoute.Selection : DropRoute.Reject,
            drop.BeginGridValidation(1, 6, true, owners.Current, "C", out _));
        Assert.IsNull(drop.Search);

        pending.SetResult();
        await task;
        Assert.AreEqual(DropRoute.Selection, drop.BeginGridValidation(1, 5, true, null, "B", out _));
    }

    [TestMethod]
    public async Task UsesSearchSettingsAfterLastItemIsDeselected()
    {
        var owners = new SelectionOwner<object>(owner => owner != null);
        var owner = owners.TryCreate(() => new object());
        Assert.IsNotNull(owner);
        var pending = new TaskCompletionSource();
        var search = new GridSearch(7, 4, 2, true, true);
        var task = drop.InvokeNative(owner, 1, 2, ["A", "B"], () => pending.Task, search);

        Assert.IsTrue(drop.UsesSearchSettings(selectionActive: true));
        Assert.IsFalse(drop.UsesSearchSettings(selectionActive: false));
        Assert.AreEqual(DropRoute.Native, drop.BeginGridValidation(1, 4, false, owners.Current, "other", out var previous));
        Assert.IsFalse(drop.UsesSearchSettings(selectionActive: false));
        drop.RestoreSearch(previous);

        Assert.AreEqual(DropRoute.Native, drop.BeginGridValidation(1, 5, false, owners.Current, "B", out previous));
        Assert.IsTrue(drop.UsesSearchSettings(selectionActive: false));
        Assert.AreEqual(search, drop.Search);
        drop.RestoreSearch(previous);
        Assert.IsFalse(drop.UsesSearchSettings(selectionActive: false));

        pending.SetResult();
        await task;
    }
}
