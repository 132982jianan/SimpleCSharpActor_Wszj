using System.Collections.Generic;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Chat
{
    public static class ChatModel
    {
        public static readonly List<ChatMessageEntry> Messages = new List<ChatMessageEntry>();
        public static ChatChannel ActiveChannel { get; set; } = ChatChannel.ChatChannelWorld;
        public static string LastMarquee { get; set; } = string.Empty;

        public static string GetChannelTag(int channel)
        {
            switch ((ChatChannel)channel)
            {
                case ChatChannel.ChatChannelWorld: return "世界";
                case ChatChannel.ChatChannelSector: return "本服";
                case ChatChannel.ChatChannelNearby: return "附近";
                case ChatChannel.ChatChannelTeam: return "队伍";
                case ChatChannel.ChatChannelGuild: return "公会";
                case ChatChannel.ChatChannelPrivate: return "私聊";
                default: return "综合";
            }
        }

        public static void Append(ChatMessageEntry entry)
        {
            if (entry == null)
            {
                return;
            }
            if (entry.MsgUid > 0L)
            {
                for (int index = 0; index < Messages.Count; index++)
                {
                    if (Messages[index].MsgUid == entry.MsgUid)
                    {
                        return;
                    }
                }
            }
            Messages.Add(entry);
            if (Messages.Count > 100)
            {
                Messages.RemoveAt(0);
            }
        }

        public static void Clear()
        {
            Messages.Clear();
            ActiveChannel = ChatChannel.ChatChannelWorld;
            LastMarquee = string.Empty;
        }
    }
}
