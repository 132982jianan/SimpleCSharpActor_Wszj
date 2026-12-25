using Common.Db;
using Common.Db.Model;
using Proto;

namespace Common.Modules.Mail;

/*
 功能：跨节点共享的邮件领域文档到 Protobuf 下行协议组装管理器。
 */
public sealed class MailProtoManager
{
    /*
     功能：（Game/Center 邮件模块 -> MailProtoManager）将单个邮件附件文档组装为 Protobuf IntPair 道具数量对。
     */
    public IntPair BuildAttachmentProto(MailAttachmentDoc attachmentDoc)
    {
        return new IntPair
        {
            Key = attachmentDoc.ItemId,
            Value = attachmentDoc.Count
        };
    }

    /*
     功能：（Game/Center 邮件模块 -> MailProtoManager）将邮件持久化文档及附件列表组装为下行 MailEntry 协议结构。
     */
    public MailEntry BuildMailEntry(DbMail dbMail)
    {
        // 1. 填充邮件基础信息及已读/已领状态字段
        var mailEntry = new MailEntry
        {
            MailId = dbMail.MailId,
            Title = dbMail.Title,
            Content = dbMail.Content,
            SenderName = dbMail.SenderName,
            SendTime = dbMail.SendTime,
            ExpireAt = dbMail.ExpireAt,
            Read = dbMail.Read,
            Claimed = dbMail.Claimed
        };

        // 2. 遍历转换并追加全部邮件附件列表
        foreach (var attachmentDoc in dbMail.Attachments)
        {
            mailEntry.Attachments.Add(BuildAttachmentProto(attachmentDoc));
        }
        return mailEntry;
    }
}
