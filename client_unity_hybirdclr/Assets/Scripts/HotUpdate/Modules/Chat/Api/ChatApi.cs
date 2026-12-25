using SimpleRustActor.HotUpdate.Net;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Chat
{
    /*
     功能：MMO 多频道聊天与好友系统上行协议封装。
     */
    public static class ChatApi
    {
        public static bool SendChat(ChatChannel channel, string content, long targetRoleId = 0L)
        {
            return NetClient.Send(new ChatSendReq
            {
                Channel = (int)channel,
                TargetRoleId = targetRoleId,
                Content = content ?? string.Empty,
            });
        }

        public static bool GetHistory(ChatChannel channel, long targetRoleId = 0L)
        {
            return NetClient.Send(new ChatHistoryReq
            {
                Channel = (int)channel,
                TargetRoleId = targetRoleId,
            });
        }

        public static bool GetFriendList()
        {
            return NetClient.Send(new FriendListReq());
        }

        public static bool FriendAction(int actionType, long targetRoleId)
        {
            return NetClient.Send(new FriendActionReq
            {
                ActionType = actionType,
                TargetRoleId = targetRoleId,
            });
        }
    }
}
