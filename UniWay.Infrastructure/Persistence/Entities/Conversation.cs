using System;
using System.Collections.Generic;

namespace UniWay.Infrastructure.Persistence.Entities;

public partial class Conversation
{
    public string ConversationId { get; set; } = null!;

    public string ConversationType { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public virtual ICollection<Discussion> Discussions { get; set; } = new List<Discussion>();

    public virtual ICollection<Message> Messages { get; set; } = new List<Message>();
}
