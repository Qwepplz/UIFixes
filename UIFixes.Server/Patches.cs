using System.Threading;
using System.Threading.Tasks;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;

namespace UIFixes.Server;

[Injectable(TypePriority = OnLoadOrder.Preload + 1)]
public class Patches(
    LinkedSlotSearchPatch linkedSlotSearch,
    PutToolsBackRegistrationPatch registerTools,
    PutToolsBackAddItemsPatch returnTools,
    KeepQuickBindsPatch keepQuickBinds) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        linkedSlotSearch.Enable();
        registerTools.Enable();
        returnTools.Enable();
        keepQuickBinds.Enable();
        return Task.CompletedTask;
    }
}
