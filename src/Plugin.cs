using System;
using System.Linq;
using System.Runtime.Loader;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using EFT.Communications;
using SPTushonka.Reflection.Patching;
using TMPro;
using UnityEngine.EventSystems;

namespace UIFixes;

[BepInPlugin("com.tyfon.uifixes", PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
[BepInDependency("com.lacyway.mc", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.fika.core", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.fika.headless", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.sptushonka.core", BepInDependency.DependencyFlags.HardDependency)]
[BepInDependency("com.bepis.bepinex.configurationmanager", BepInDependency.DependencyFlags.SoftDependency)]
public class Plugin : BasePlugin
{
    public static Plugin Instance;

    public ManualLogSource Logger => Log;

    public override void Load()
    {
        Instance = this;

        var fikaSync = LoadFikaSync();
        if (fikaSync?.GetProperty("IsHeadless").GetValue(null) is true)
        {
            Settings.BindRaidRules(Config);
            InitFikaSync(fikaSync);
            EnablePatchGroup(nameof(WeaponModdingPatches), WeaponModdingPatches.EnableRaidRules);
            EnablePatchGroup(nameof(ModifyUnsearchedContainerPatch), () => new ModifyUnsearchedContainerPatch().Enable());
            ModulePatch.Summarise("UIFixes");
            return;
        }

        LoadPlayer(fikaSync);
    }

    private void LoadPlayer(Type fikaSync)
    {
        Settings.Init(Config);
        if (fikaSync is not null)
        {
            InitFikaSync(fikaSync);
        }

        bool transactionsReady = EnablePatchGroup(nameof(NetworkTransactionWatcher), NetworkTransactionWatcher.Enable);
        EnablePatchGroup(nameof(ConfirmDialogKeysPatches), ConfirmDialogKeysPatches.Enable);
        EnablePatchGroup(nameof(MailPatches), MailPatches.Enable);
        EnablePatchGroup(nameof(FixTooltipPatches), FixTooltipPatches.Enable);
        EnablePatchGroup(nameof(QuickAccessPanelPatches), QuickAccessPanelPatches.Enable);
        EnablePatchGroup(nameof(FocusFleaOfferNumberPatches), FocusFleaOfferNumberPatches.Enable);
        EnablePatchGroup(nameof(HideoutSearchPatches), HideoutSearchPatches.Enable);
        EnablePatchGroup(nameof(HideoutLevelPatches), HideoutLevelPatches.Enable);
        EnablePatchGroup(nameof(InspectWindowResizePatches), InspectWindowResizePatches.Enable);
        EnablePatchGroup(nameof(InspectWindowStatsPatches), InspectWindowStatsPatches.Enable);
        EnablePatchGroup(nameof(RemoveDoorActionsPatch), () => new RemoveDoorActionsPatch().Enable());
        EnablePatchGroup(nameof(ScrollPatches), ScrollPatches.Enable);
        EnablePatchGroup(nameof(StackFirItemsPatches), StackFirItemsPatches.Enable);
        EnablePatchGroup(nameof(SwapPatches), SwapPatches.Enable);
        EnablePatchGroup(nameof(SyncScrollPositionPatches), SyncScrollPositionPatches.Enable);
        EnablePatchGroup(nameof(TransferConfirmPatch), () => new TransferConfirmPatch().Enable());
        EnablePatchGroup(nameof(PlayerModelViewPatches), PlayerModelViewPatches.Enable);
        EnablePatchGroup(nameof(WeaponPresetConfirmPatches), WeaponPresetConfirmPatches.Enable);
        EnablePatchGroup(nameof(WeaponZoomPatches), WeaponZoomPatches.Enable);
        EnablePatchGroup(nameof(WeaponPanPatches), WeaponPanPatches.Enable);
        EnablePatchGroup(nameof(WeaponPreviewPatches), WeaponPreviewPatches.Enable);
        EnablePatchGroup(nameof(MoveTaskbarPatch), () => new MoveTaskbarPatch().Enable());
        EnablePatchGroup(nameof(FixFleaPatches), FixFleaPatches.Enable);
        EnablePatchGroup(nameof(FleaPrevSearchPatches), FleaPrevSearchPatches.Enable);
        EnablePatchGroup(nameof(KeepOfferWindowOpenPatches), KeepOfferWindowOpenPatches.Enable);
        EnablePatchGroup(nameof(AddOfferClickablePricesPatches), AddOfferClickablePricesPatches.Enable);
        EnablePatchGroup(nameof(AssortUnlocksPatch), () => new AssortUnlocksPatch().Enable());
        EnablePatchGroup(nameof(AutofillQuestItemsPatch), () => new AutofillQuestItemsPatch().Enable());
        EnablePatchGroup(nameof(ContextMenuPatches), ContextMenuPatches.Enable);
        EnablePatchGroup(nameof(TradingAutoSwitchPatches), TradingAutoSwitchPatches.Enable);
        EnablePatchGroup(nameof(AddOfferRememberAutoselectPatches), AddOfferRememberAutoselectPatches.Enable);
        EnablePatchGroup(nameof(KeepMessagesOpenPatches), KeepMessagesOpenPatches.Enable);
        EnablePatchGroup(nameof(TradeQuantityPatches), TradeQuantityPatches.Enable);
        EnablePatchGroup(nameof(RememberRepairerPatches), RememberRepairerPatches.Enable);
        EnablePatchGroup(nameof(GridWindowButtonsPatch), () => new GridWindowButtonsPatch().Enable());
        EnablePatchGroup(nameof(MagPresetsPatches), MagPresetsPatches.Enable);
        EnablePatchGroup(nameof(WindowPatches), WindowPatches.Enable);
        EnablePatchGroup(nameof(ContextMenuShortcutPatches), ContextMenuShortcutPatches.Enable);
        EnablePatchGroup(nameof(OpenSortingTablePatches), OpenSortingTablePatches.Enable);
        EnablePatchGroup(nameof(LoadAmmoInRaidPatches), LoadAmmoInRaidPatches.Enable);
        if (transactionsReady)
        {
            EnablePatchGroup(nameof(MultiSelectPatches), MultiSelectPatches.Enable);
        }
        EnablePatchGroup(nameof(LoadMultipleMagazinesPatches), LoadMultipleMagazinesPatches.Enable);
        EnablePatchGroup(nameof(UnloadAmmoPatches), UnloadAmmoPatches.Enable);
        EnablePatchGroup(nameof(FixTraderControllerPatches), FixTraderControllerPatches.Enable);
        EnablePatchGroup(nameof(PutToolsBackPatch), () => new PutToolsBackPatch().Enable());
        EnablePatchGroup(nameof(RebindConsumablesPatches), RebindConsumablesPatches.Enable);
        EnablePatchGroup(nameof(AimToggleHoldPatches), AimToggleHoldPatches.Enable);
        EnablePatchGroup(nameof(ReorderGridsPatches), ReorderGridsPatches.Enable);
        EnablePatchGroup(nameof(GPCoinPatches), GPCoinPatches.Enable);
        EnablePatchGroup(nameof(FleaSlotSearchPatches), FleaSlotSearchPatches.Enable);
        EnablePatchGroup(nameof(FilterOutOfStockPatches), FilterOutOfStockPatches.Enable);
        EnablePatchGroup(nameof(SortPatches), SortPatches.Enable);
        EnablePatchGroup(nameof(ReloadInPlacePatches), ReloadInPlacePatches.Enable);
        EnablePatchGroup(nameof(BarterOfferPatches), BarterOfferPatches.Enable);
        EnablePatchGroup(nameof(CursorPatches), CursorPatches.Enable);
        EnablePatchGroup(nameof(LimitDragPatches), LimitDragPatches.Enable);
        EnablePatchGroup(nameof(HideoutCameraPatches), HideoutCameraPatches.Enable);
        EnablePatchGroup(nameof(WeaponModdingPatches), WeaponModdingPatches.Enable);
        EnablePatchGroup(nameof(TagPatches), TagPatches.Enable);
        EnablePatchGroup(nameof(TacticalBindsPatches), TacticalBindsPatches.Enable);
        EnablePatchGroup(nameof(OperationQueuePatch), () => new OperationQueuePatch().Enable());
        EnablePatchGroup(nameof(SliderPatches), SliderPatches.Enable);
        EnablePatchGroup(nameof(DropdownPatches), DropdownPatches.Enable);
        EnablePatchGroup(nameof(FixPlayerInspectPatch), () => new FixPlayerInspectPatch().Enable());
        EnablePatchGroup(nameof(QuestKeysPatches), QuestKeysPatches.Enable);
        EnablePatchGroup(nameof(ModifyUnsearchedContainerPatch), () => new ModifyUnsearchedContainerPatch().Enable());
        EnablePatchGroup(nameof(RemoveAdsPatches), RemoveAdsPatches.Enable);
        EnablePatchGroup(nameof(BTRPaymentPatches), BTRPaymentPatches.Enable);
        EnablePatchGroup(nameof(TradingHighlightPatches), TradingHighlightPatches.Enable);
        EnablePatchGroup(nameof(TraderAvatarPatches), TraderAvatarPatches.Enable);
        EnablePatchGroup(nameof(FilterStockPresetsPatches), FilterStockPresetsPatches.Enable);
        EnablePatchGroup(nameof(WishlistPatches), WishlistPatches.Enable);
        EnablePatchGroup(nameof(StashSearchPatches), StashSearchPatches.Enable);
        EnablePatchGroup(nameof(InternalMagPatches), InternalMagPatches.Enable);
        EnablePatchGroup(nameof(BarrelOnlyPatches), BarrelOnlyPatches.Enable);
        EnablePatchGroup(nameof(RevolverPatches), RevolverPatches.Enable);
        EnablePatchGroup(nameof(TextboxPatches), TextboxPatches.Enable);
        EnablePatchGroup(nameof(VariableScopeFixPatches), VariableScopeFixPatches.Enable);
        EnablePatchGroup(nameof(TransferMergePatch), () => new TransferMergePatch().Enable());
        EnablePatchGroup(nameof(GridHighlightPatches), GridHighlightPatches.Enable);
        EnablePatchGroup(nameof(QueueInputPatches), QueueInputPatches.Enable);
        EnablePatchGroup(nameof(CompassGogglesPatch), () => new CompassGogglesPatch().Enable());
        EnablePatchGroup(nameof(FixGridPrepareItemsPatch), () => new FixGridPrepareItemsPatch().Enable());
        EnablePatchGroup(nameof(FixTraderFiltersPatch), () => new FixTraderFiltersPatch().Enable());
        EnablePatchGroup(nameof(QuickMovePreviewPatches), QuickMovePreviewPatches.Enable);
        EnablePatchGroup(nameof(RotateKeybindPatch), () => new RotateKeybindPatch().Enable());
        EnablePatchGroup(nameof(HideInviteUIPatch), () => new HideInviteUIPatch().Enable());
        EnablePatchGroup(nameof(ServicesPatches), ServicesPatches.Enable);
        ModulePatch.Summarise("UIFixes");
        IL2CPPChainloader.Instance.Finished += CheckForOldInterop;
    }

    private Type LoadFikaSync()
    {
        if (!IL2CPPChainloader.Instance.Plugins.TryGetValue("com.fika.core", out var fika) || fika.Instance is null)
        {
            return null;
        }

        if (fika.Metadata.Version.ToString() != "3.0.0")
        {
            Log.LogWarning($"UIFixes Fika sync requires Fika 3.0.0. Loaded version: {fika.Metadata.Version}.");
            return null;
        }

        var assembly = typeof(Plugin).Assembly;
        using var resource = assembly.GetManifestResourceStream("Tyfon.UIFixes.Net.dll");
        var module = AssemblyLoadContext.GetLoadContext(assembly).LoadFromStream(resource);
        var sync = module.GetType("UIFixes.Fika.Sync", throwOnError: true);
        Log.LogInfo("UIFixes Fika module loaded.");
        return sync;
    }

    private void InitFikaSync(Type sync)
    {
        var initialize = sync.GetMethod("Init").CreateDelegate<
            Func<string, Func<(byte, byte)>, Action<bool>, Action<byte, string, byte, byte>, Action, Action>>();
        Action broadcastRules = initialize(PluginInfo.PLUGIN_VERSION, Settings.ReadLocalRaidRules,
            Settings.SetFikaGuest, ReceiveRaidRules, WarnIfRaidRulesMissing);

        Config.SettingChanged += (_, args) =>
        {
            if (args.ChangedSetting.IsSynced())
            {
                broadcastRules();
            }
        };
    }

    private void ReceiveRaidRules(byte protocol, string version, byte weapon, byte unsearched)
    {
        if (version != PluginInfo.PLUGIN_VERSION)
        {
            WarnRaidRules($"UIFixes rules version mismatch. Client: {PluginInfo.PLUGIN_VERSION}, host: {version}.");
            return;
        }

        Settings.ReceiveRaidRules(protocol, version, weapon, unsearched);
    }

    private void WarnIfRaidRulesMissing()
    {
        if (!Settings.HasHostRaidRules)
        {
            WarnRaidRules("UIFixes did not receive valid raid rules from the Fika host.");
        }
    }

    private void WarnRaidRules(string message)
    {
        Log.LogWarning(message);
        NotificationManager.DisplayWarningNotification(message, ENotificationDurationType.Long);
    }

    private bool EnablePatchGroup(string name, Action enable)
    {
        try
        {
            enable();
            return true;
        }
        catch (Exception exception)
        {
            Log.LogError($"UIFixes couldn't enable {name}. {exception}");
            return false;
        }
    }

    public static bool InRaid()
    {
        var instance = Singleton<AbstractGame>.Instance;
        return instance != null && instance.InRaid;
    }

    public static bool TextboxActive()
    {
        return EventSystem.current?.currentSelectedGameObject != null &&
            EventSystem.current.currentSelectedGameObject.activeInHierarchy &&
            EventSystem.current.currentSelectedGameObject.GetComponent<TMP_InputField>() != null;
    }

    private void CheckForOldInterop()
    {
        var chainloader = IL2CPPChainloader.Instance;
        chainloader.Finished -= CheckForOldInterop;
        var pluginsWithOldDependency = chainloader.Plugins.Values.Where(p => p.Dependencies.Any(d => d.DependencyGUID == "Tyfon.UIFixes"));
        if (pluginsWithOldDependency.Any())
        {
            var names = string.Join(",", [.. pluginsWithOldDependency.Select(p => p.Metadata.Name)]);
            Logger.LogWarning($"The following client mods depend on an old version of UI Fixes, and need to update their dependency GUID to 'com.tyfon.uifixes': {names}");
        }
    }

    private static bool? IsMergeConsumablesPresent;

    public static bool MergeConsumablesPresent()
    {
        if (!IsMergeConsumablesPresent.HasValue)
        {
            IsMergeConsumablesPresent = IL2CPPChainloader.Instance.Plugins.ContainsKey("com.lacyway.mc");
        }

        return IsMergeConsumablesPresent.Value;
    }

}