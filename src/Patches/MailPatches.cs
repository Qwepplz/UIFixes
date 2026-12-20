using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ChatShared;
using Comfort.Common;
using EFT;
using EFT.UI;
using EFT.UI.Chat;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;

namespace UIFixes;

public static class MailPatches
{
    private static readonly Dictionary<IntPtr, bool> PendingAttachmentRequests = [];
    private static readonly Dictionary<IntPtr, AttachmentExpiry> ExpiringAttachments = [];
    private static IntPtr AttachmentSession;
    private static long NextAttachmentExpiry = long.MaxValue;

    private sealed record AttachmentExpiry(UpdatableChatDialogue Dialogue, Queue<long> Deadlines, int NonExpiringCount);
    public static void Enable()
    {
        // Send read requests to the server
        new ActuallyReadMessagesPatch().Enable();
        new ReadMessagesTimerPatch().Enable();

        // Show the new message icons for messages with attachments
        new AttachmentsAreNewPatch().Enable();
        new MenuAttachmentsAreNewPatch().Enable();
        new DialogueViewAttachmentsAreNewPatch().Enable();

        // Handle transfer items screen
        new UpdateCountsAfterTransferPatch().Enable();

        // Block the places that clear AttachmentsNew
        new DialogueViewSelectedPatch().Enable(); // Upon selecting a dialog
        new SocialNetworkDisplayPatch().Enable(); // Upon receiving a message via socket

        new InitializeAttachmentExpiryPatch().Enable();
        new InvokeAttachmentsChangedPatch().Enable();
        new HandleExpiredMessagesPatch().Enable();
    }

    public class ActuallyReadMessagesPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(ChatScreen), nameof(ChatScreen.DialogueSelected),
                [typeof(UpdatableChatDialogue), typeof(DialogueView)]);
        }

        // Must be prefix because it fires events whose handlers will set Dialog.New to 0
        [PatchPrefix]
        public static void Prefix(ChatScreen __instance)
        {
            var social = __instance._social;
            if (social?.SelectedDialogue != null)
            {
                social.AddDialogueToReadQueue(social.SelectedDialogue);
            }
        }
    }

    public class ReadMessagesTimerPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(ChatScreen), nameof(ChatScreen.Update), Type.EmptyTypes);
        }

        [PatchPrefix]
        public static void Prefix(ChatScreen __instance)
        {
            long now = DateTime.UtcNow.Ticks;
            var threshold = __instance._lastResponse.AddSeconds(Settings.MailReadQueueTime.Value);
            if (now > threshold.Ticks)
            {
                __instance._lastResponse = new Il2CppSystem.DateTime(0L);
            }

            if (now >= NextAttachmentExpiry && __instance._social?._session?.Pointer == AttachmentSession)
            {
                ExpireAttachments(now);
            }
        }
    }

    public class AttachmentsAreNewPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(SocialNetwork), nameof(SocialNetwork.DisplayMessage), [typeof(DialogueChatMessage), typeof(UpdatableChatDialogue)]);
        }

        [PatchPrefix]
        public static void Prefix(DialogueChatMessage message, UpdatableChatDialogue dialogue)
        {
            // Normally it won't increment new if it has rewards
            if (message.HasRewards)
            {
                dialogue.New++;
            }
        }
    }

    public class MenuAttachmentsAreNewPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(MenuTaskBar), nameof(MenuTaskBar.LastMessageUpdatedHandler));
        }

        [PatchPostfix]
        public static void Postfix(MenuTaskBar __instance, Il2CppSystem.Collections.Generic.KeyValuePair<UpdatableChatDialogue, DialogueChatMessage> __0)
        {
            if (!__instance._social.CanReadDialogue(__0.Key))
            {
                return;
            }

            // Normally it won't increment new if it has rewards
            if (__0.Value.HasRewards)
            {
                __instance.NewMessagesCount++;
            }
        }
    }

    public class DialogueViewAttachmentsAreNewPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(DialogueView), nameof(DialogueView.UpdateLastMessage));
        }

        [PatchPrefix]
        public static void Prefix(DialogueView __instance, DialogueChatMessage message)
        {
            if (__instance._selected)
            {
                return;
            }

            // Normally it won't increment new if it has rewards
            if (message.HasRewards)
            {
                __instance.NewMessagesCount = __instance._dialogue.New;
            }
        }
    }

    public class UpdateCountsAfterTransferPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(TransferItemsScreen), nameof(TransferItemsScreen.Close), Type.EmptyTypes);
        }

        [PatchPrefix]
        public static void Prefix(TransferItemsScreen __instance, out TransferState __state)
        {
            __state = null;
            var messages = __instance._messages?.ToList();
            var context = __instance._itemUiContext;
            if (messages is not { Count: > 0 } || context == null)
            {
                return;
            }

            var dialogue = GetDialogFromMessage(messages[0], context.Session.SocialNetwork);
            if (dialogue != null)
            {
                __state = new TransferState(context, dialogue);
            }
        }

        [PatchPostfix]
        public static async void Postfix(TransferState __state)
        {
            if (__state == null)
            {
                return;
            }

            try
            {
                await __state.Context.ClientSession.FlushOperationQueue().AsManaged();
                var dialogue = __state.Dialogue;
                RefreshAttachmentCount(dialogue, __state.Context.Session, refreshAfterPending: true);
            }
            catch (Exception exception)
            {
                Logger.LogError(exception);
            }
        }

        public record TransferState(ItemUiContext Context, UpdatableChatDialogue Dialogue);

        private static UpdatableChatDialogue GetDialogFromMessage(DialogueChatMessage message, SocialNetwork socialNetwork)
        {
            string dialogueId;
            if (message.Member != null)
            {
                dialogueId = message.Member.Id;
            }
            else if (message.Type == EMessageType.SystemMessage)
            {
                dialogueId = socialNetwork.SystemMember.Id;
            }
            else
            {
                Plugin.Instance.Logger.LogError("UIFixes: Can't find dialogue ID from message");
                return null;
            }

            return socialNetwork.Dialogues.FirstOrDefault(d => d._id == dialogueId);
        }
    }

    public class DialogueViewSelectedPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(DialogueView), nameof(DialogueView.SelectView), [typeof(bool)]);

        [PatchPostfix]
        public static void Postfix(DialogueView __instance, bool value)
        {
            var dialogue = __instance._dialogue;
            if (value && dialogue != null)
            {
                __instance.NewAttachmentsMessagesCount = dialogue.AttachmentsNew;
                RefreshKnownAttachments(dialogue, ItemUiContext.Instance?.Session);
            }
        }
    }

    public class SocialNetworkDisplayPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(
            typeof(SocialNetwork), nameof(SocialNetwork.DisplayMessage),
            [typeof(DialogueChatMessage), typeof(UpdatableChatDialogue)]);

        [PatchPostfix]
        public static void Postfix(SocialNetwork __instance, DialogueChatMessage message, UpdatableChatDialogue dialogue)
        {
            if (message.HasRewards)
            {
                RefreshAttachmentCount(dialogue, __instance._session, refreshAfterPending: true);
            }
        }
    }

    public class InitializeAttachmentExpiryPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.DeclaredMethod(typeof(ChatScreen), nameof(ChatScreen.Show));

        [PatchPrefix]
        private static void Prefix(SocialNetwork social)
        {
            var session = social?._session?.Pointer ?? IntPtr.Zero;
            if (AttachmentSession != session)
            {
                AttachmentSession = session;
                ExpiringAttachments.Clear();
                NextAttachmentExpiry = long.MaxValue;
            }
        }

        [PatchPostfix]
        private static void Postfix(SocialNetwork social)
        {
            foreach (var dialogue in social.Dialogues)
            {
                RefreshKnownAttachments(dialogue, social._session);
            }
        }
    }

    private static void ExpireAttachments(long now)
    {
        foreach (var (key, expiry) in ExpiringAttachments.ToArray())
        {
            if (expiry.Deadlines.Peek() > now)
            {
                continue;
            }

            while (expiry.Deadlines.TryPeek(out var deadline) && deadline <= now)
            {
                expiry.Deadlines.Dequeue();
            }

            if (expiry.Deadlines.Count == 0)
            {
                ExpiringAttachments.Remove(key);
            }

            int remaining = expiry.NonExpiringCount + expiry.Deadlines.Count;
            ApplyAttachmentCount(expiry.Dialogue, Math.Min(expiry.Dialogue.AttachmentsNew, remaining));
        }

        UpdateNextAttachmentExpiry();
        RefreshMenuCounts();
    }

    private static void UpdateNextAttachmentExpiry()
    {
        NextAttachmentExpiry = ExpiringAttachments.Count == 0
            ? long.MaxValue
            : ExpiringAttachments.Values.Min(expiry => expiry.Deadlines.Peek());
    }

    private static void RefreshKnownAttachments(UpdatableChatDialogue dialogue, ISocial session)
    {
        if (dialogue.HasMessagesWithRewards || dialogue.AttachmentsNew > 0)
        {
            RefreshAttachmentCount(dialogue, session);
        }
    }

    private static void RefreshAttachmentCount(UpdatableChatDialogue dialogue, ISocial session, bool refreshAfterPending = false)
    {
        if (session == null)
        {
            return;
        }

        var key = dialogue.Pointer;
        if (PendingAttachmentRequests.TryGetValue(key, out bool refreshAgain))
        {
            if (refreshAfterPending && !refreshAgain)
            {
                PendingAttachmentRequests[key] = true;
            }

            return;
        }

        PendingAttachmentRequests.Add(key, false);
        try
        {
            session.AllAttachmentsFromDialog(dialogue._id,
                (Callback<ChatMessagesList>)new Action<Result<ChatMessagesList>>(result =>
                {
                    if (MainThread.IsCurrent)
                    {
                        ApplyAttachmentResponse(result);
                    }
                    else
                    {
                        MainThread.Post(() => ApplyAttachmentResponse(result));
                    }
                }));
        }
        catch (Exception exception)
        {
            PendingAttachmentRequests.Remove(key);
            Plugin.Instance.Logger.LogError(exception);
        }

        void ApplyAttachmentResponse(Result<ChatMessagesList> result)
        {
            if (PendingAttachmentRequests.Remove(key, out bool refreshAgain) && refreshAgain)
            {
                RefreshAttachmentCount(dialogue, session);
                return;
            }

            if (result?.Succeed != true || result.Value?.messages == null)
            {
                return;
            }

            long now = DateTime.UtcNow.Ticks;
            int nonExpiringCount = 0;
            var deadlines = new List<long>();
            foreach (var message in result.Value.messages)
            {
                if (!message.HasRewards || !message.DisplayRewardStatus)
                {
                    continue;
                }

                if (message.MaxStorageTime <= 0)
                {
                    nonExpiringCount++;
                }
                else if (message.ExpirationTime.Ticks > now)
                {
                    deadlines.Add(message.ExpirationTime.Ticks);
                }
            }

            if (session.Pointer == AttachmentSession)
            {
                if (deadlines.Count > 0)
                {
                    deadlines.Sort();
                    ExpiringAttachments[key] = new AttachmentExpiry(dialogue, new Queue<long>(deadlines), nonExpiringCount);
                }
                else
                {
                    ExpiringAttachments.Remove(key);
                }

                UpdateNextAttachmentExpiry();
            }

            ApplyAttachmentCount(dialogue, nonExpiringCount + deadlines.Count);
            RefreshMenuCounts();
        }
    }

    private static void ApplyAttachmentCount(UpdatableChatDialogue dialogue, int count)
    {
        bool countChanged = dialogue.AttachmentsNew != count;
        bool hasRewards = count > 0;
        dialogue.AttachmentsNew = count;
        if (dialogue.HasMessagesWithRewards != hasRewards)
        {
            dialogue.HasMessagesWithRewards = hasRewards;
        }
        else if (countChanged)
        {
            dialogue.OnDialogueAttachmentsChanged.Invoke();
        }
    }

    private static void RefreshMenuCounts()
    {
        MonoBehaviourSingleton<PreloaderUI>.Instance?.MenuTaskBar?.SetNewMessagesCount();
    }

    // Normally this event is invoked when HasMessagesWithRewards changes - but it should be invoked on first load, because 
    // even if the value is the same, it's going from unloaded default value (false) to real value
    public class InvokeAttachmentsChangedPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.DeclaredMethod(
                typeof(UpdatableChatDialogue), nameof(UpdatableChatDialogue._UpdateDialogMessages_b__43_0),
                [typeof(Comfort.Common.Result<ChatMessagesList>)]);
        }

        [PatchPrefix]
        public static void Prefix(UpdatableChatDialogue __instance, ref bool __state)
        {
            __state = __instance.MessagesLoaded;
        }

        [PatchPostfix]
        public static void Postfix(UpdatableChatDialogue __instance, bool __state)
        {
            if (!__state && __instance.MessagesLoaded) // if this is first load and it was successful
            {
                __instance.OnDialogueAttachmentsChanged.Invoke();
                RefreshKnownAttachments(__instance, ItemUiContext.Instance?.Session);
            }
        }
    }

    public class HandleExpiredMessagesPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(DialogueView), nameof(DialogueView.Show));
        }

        [PatchPostfix]
        public static void Postfix(DialogueView __instance)
        {
            var dialogue = __instance._dialogue;
            __instance.UI.BindEvent(dialogue.OnDialogueAttachmentsChanged, new Action(() =>
            {
                __instance.NewAttachmentsMessagesCount = dialogue.AttachmentsNew;
            }));
        }
    }
}