using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Message
{
    public string MessageId { get; set; } = null!;

    public string ConversationId { get; set; } = null!;

    public bool IsDoctor { get; set; }

    public string MessageText { get; set; } = null!;

    public DateTime SentAt { get; set; }

    public virtual Conversation Conversation { get; set; } = null!;
}
