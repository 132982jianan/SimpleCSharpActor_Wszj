using SimpleRustActor.HotUpdate.Constant;
using SimpleRustActor.HotUpdate.Core;
using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Chat
{
    public static class ChatCtrl
    {
        public static void Init()
        {
            EventBus.On(EventConst.SessionResetEvent, () => ChatModel.Clear());
            NetClient.AddMsgListener<ChatMessagePush>(OnMsgChatMessagePush);
            NetClient.AddMsgListener<ChatHistoryResp>(OnMsgChatHistoryResp);
            NetClient.AddMsgListener<SystemMarqueePush>(OnMsgSystemMarqueePush);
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
