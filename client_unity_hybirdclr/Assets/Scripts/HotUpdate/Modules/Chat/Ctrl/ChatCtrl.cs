using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Chat
{
    public static class ChatCtrl
    {
        private static readonly ChatChannel[] SelectableChannels =
        {
            ChatChannel.ChatChannelWorld,
            ChatChannel.ChatChannelSector,
            ChatChannel.ChatChannelNearby,
            ChatChannel.ChatChannelTeam,
            ChatChannel.ChatChannelGuild,
        };

        public static void Init()
        {
            EventBus.On(EventConst.SessionResetEvent, () => ChatModel.Clear());
            NetClient.AddMsgListener<ChatSendResp>(OnMsgChatSendResp);
            NetClient.AddMsgListener<ChatMessagePush>(OnMsgChatMessagePush);
            NetClient.AddMsgListener<ChatHistoryResp>(OnMsgChatHistoryResp);
            NetClient.AddMsgListener<SystemMarqueePush>(OnMsgSystemMarqueePush);
        }

        public static void CycleChannel()
        {
            int currentIdx = 0;
            for (int index = 0; index < SelectableChannels.Length; index++)
            {
                if (SelectableChannels[index] == ChatModel.ActiveChannel)
                {
                    currentIdx = index;
                    break;
                }
            }
            ChatChannel nextChannel = SelectableChannels[(currentIdx + 1) % SelectableChannels.Length];
            ChatModel.ActiveChannel = nextChannel;
            ChatApi.GetHistory(nextChannel);
            EventBus.Emit(EventConst.ChatUpdatedEvent);
        }

        private static void OnMsgChatSendResp(ChatSendResp resp)
        {
            if (resp.Code != ErrorCode.ErrOk)
            {
                ToastManager.Show(ErrorText.Get(resp.Code), ToastKindConst.Error);
            }
        }

        private static void OnMsgChatMessagePush(ChatMessagePush push)
        {
            ChatModel.Append(push.Message);
            EventBus.Emit(EventConst.ChatUpdatedEvent);
        }

        private static void OnMsgChatHistoryResp(ChatHistoryResp resp)
        {
            if (resp.Code == ErrorCode.ErrOk && resp.Messages != null)
            {
                for (int index = 0; index < resp.Messages.Count; index++)
                {
                    ChatModel.Append(resp.Messages[index]);
                }
                EventBus.Emit(EventConst.ChatUpdatedEvent);
            }
        }

        private static void OnMsgSystemMarqueePush(SystemMarqueePush push)
        {
            ChatModel.LastMarquee = push.Content;
            ToastManager.Show(push.Content, ToastKindConst.Info);
            EventBus.Emit(EventConst.MarqueeReceivedEvent, push.Content);
        }
    }
}
