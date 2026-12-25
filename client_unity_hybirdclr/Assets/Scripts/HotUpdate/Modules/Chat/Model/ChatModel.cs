using System.Collections.Generic;
using SimpleRustActor.HotUpdate.Proto;

namespace SimpleRustActor.HotUpdate.Modules.Chat
{
    public static class ChatModel
    {
        public static readonly List<ChatMessageEntry> Messages = new List<ChatMessageEntry>();
        public static string LastMarquee { get; set; } = string.Empty;

        public static void Append(ChatMessageEntry entry)
        {
            if (entry == null)
            {
                return;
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
            LastMarquee = string.Empty;
        }
    }
}
