using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Comfort.Common;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;

namespace UIFixes;

public static class OpenInteractions
{
    public static ContextInteractions<EItemInfoButton> Create(ItemContext itemContext, ItemUiContext itemUiContext)
    {
        var menu = new ContextInteractions<EItemInfoButton>(itemUiContext);
        menu.AddDynamicInteraction("UIFixesOpenAll", "All", (Il2CppSystem.Action)new Action(() =>
            OpenAll(itemContext, itemUiContext)), null, null, null);
        return menu;
    }

    private static void OpenAll(ItemContext itemContext, ItemUiContext itemUiContext)
    {
        if (itemContext?.Item is not CompoundItem)
        {
            return;
        }

        var taskSerializer = TaskSerializerBase.Attach<NestedContainerTaskSerializer>(itemUiContext.gameObject);
        taskSerializer.Initialize(GetNestedContainers(itemContext), containerContext =>
        {
            if (containerContext != null)
            {
                itemUiContext.OpenItem(containerContext.Item as CompoundItem, containerContext);
            }

            return Task.CompletedTask;
        });
    }

    private static IEnumerable<ItemContext> GetNestedContainers(ItemContext first)
    {
        var windowRoot = Singleton<PreloaderUI>.Instance;
        CompoundItem parent = first.Item as CompoundItem;

        yield return first;

        while (true)
        {
            var innerContainers = parent.GetFirstLevelItems()
                .Where(i => i != parent)
                .Where(i => i is CompoundItem innerContainer && innerContainer.Grids.Any());
            if (innerContainers.Count() != 1)
            {
                yield break;
            }

            var targetId = innerContainers.First().Id;
            var targetItemView = windowRoot.GetComponentsInChildren<GridItemView>().FirstOrDefault(itemView => itemView.Item.Id == targetId);
            if (targetItemView == null)
            {
                yield return null;
                continue;
            }

            parent = targetItemView.Item as CompoundItem;
            yield return targetItemView.ItemContext;
        }
    }
}

public class NestedContainerTaskSerializer(System.IntPtr pointer) : TaskSerializerBase(pointer) { }