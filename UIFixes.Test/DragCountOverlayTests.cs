namespace UIFixes.Test;

[TestClass]
public class DragCountOverlayTests
{
    [TestMethod]
    public void ShouldShowDragCount_RequiresActiveSelectionWithMultipleItems()
    {
        Assert.IsTrue(MultiSelect.ShouldShowDragCount(multiSelectActive: true, selectedCount: 2));
        Assert.IsTrue(MultiSelect.ShouldShowDragCount(multiSelectActive: true, selectedCount: 12));
        Assert.IsFalse(MultiSelect.ShouldShowDragCount(multiSelectActive: true, selectedCount: 1));
        Assert.IsFalse(MultiSelect.ShouldShowDragCount(multiSelectActive: true, selectedCount: 0));
        Assert.IsFalse(MultiSelect.ShouldShowDragCount(multiSelectActive: false, selectedCount: 2));
        Assert.IsFalse(MultiSelect.ShouldShowDragCount(multiSelectActive: false, selectedCount: 0));
    }
}
