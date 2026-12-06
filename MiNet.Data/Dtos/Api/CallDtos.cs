using System;
using System.Collections.Generic;
using MiNet.Data.Models;

namespace MiNet.Data.Dtos.Api
{
    public sealed class CallParticipantApiDto
    {
        public int UserId { get; set; }
        public string Name { get; set; } = string.Empty;
        public CallParticipantStatus Status { get; set; }
        public DateTime? JoinedAt { get; set; }
        public DateTime? LeftAt { get; set; }
    }

    public sealed class CallSessionApiDto
    {
        public int Id { get; set; }
        public int ConversationId { get; set; }
        public int InitiatedByUserId { get; set; }
        public CallKind Kind { get; set; }
        public CallSessionStatus Status { get; set; }
        public DateTime DateCreated { get; set; }
        public DateTime ExpiresAt { get; set; }
        public DateTime? ConnectedAt { get; set; }
        public DateTime? EndedAt { get; set; }
        public string? EndReason { get; set; }
        public List<CallParticipantApiDto> Participants { get; set; } = new();
    }

    public sealed class CallHistoryPageApiDto
    {
        public List<CallSessionApiDto> Items { get; set; } = new();
        public int Skip { get; set; }
        public int Take { get; set; }
        public int TotalCount { get; set; }
        public bool HasMore { get; set; }
    }

    public sealed class IceServerApiDto
    {
        public List<string> Urls { get; set; } = new();
        public string? Username { get; set; }
        public string? Credential { get; set; }
        public int? CredentialTtlSeconds { get; set; }
    }
}
