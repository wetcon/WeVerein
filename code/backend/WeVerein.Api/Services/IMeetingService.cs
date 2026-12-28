using WeVerein.Api.Contracts;

namespace WeVerein.Api.Services;

/// <summary>Stellt Sitzungen, Tagesordnungen, Protokolle, Beschlüsse und Anlagen bereit.</summary>
public interface IMeetingService
{
    Task<MeetingListResponse> GetMeetingsAsync(Guid organizationId, int page, int pageSize, CancellationToken cancellationToken);
    Task<MeetingResponse?> GetMeetingAsync(Guid organizationId, Guid meetingId, CancellationToken cancellationToken);
    Task<MeetingResponse> CreateMeetingAsync(Guid organizationId, Guid actorId, CreateMeetingRequest request, CancellationToken cancellationToken);
    Task<MeetingResponse?> UpdateAgendaAsync(Guid organizationId, Guid actorId, Guid meetingId, IReadOnlyList<MeetingAgendaEntryRequest> entries, CancellationToken cancellationToken);
    Task<MeetingResponse?> UpdateMinutesAsync(Guid organizationId, Guid actorId, Guid meetingId, UpdateMeetingMinutesRequest request, CancellationToken cancellationToken);
    Task<MeetingResponse?> UpdateMeetingAsync(Guid organizationId, Guid actorId, Guid meetingId, UpdateMeetingRequest request, CancellationToken cancellationToken);
    Task<bool> DeleteMeetingAsync(Guid organizationId, Guid actorId, Guid meetingId, bool confirmed, CancellationToken cancellationToken);
    Task<IReadOnlyList<ResolutionResponse>?> GetResolutionsAsync(Guid organizationId, Guid meetingId, CancellationToken cancellationToken);
    Task<ResolutionResponse?> CreateResolutionAsync(Guid organizationId, Guid actorId, Guid meetingId, ResolutionRequest request, CancellationToken cancellationToken);
    Task<ResolutionResponse?> UpdateResolutionAsync(Guid organizationId, Guid actorId, Guid meetingId, Guid resolutionId, ResolutionRequest request, CancellationToken cancellationToken);
    Task<bool> DeleteResolutionAsync(Guid organizationId, Guid actorId, Guid meetingId, Guid resolutionId, CancellationToken cancellationToken);
    Task<MeetingAttachmentResponse?> AddAttachmentAsync(Guid organizationId, Guid actorId, Guid meetingId, string fileName, string contentType, byte[] data, CancellationToken cancellationToken);
    Task<MeetingAttachmentContent?> GetAttachmentAsync(Guid organizationId, Guid meetingId, Guid attachmentId, CancellationToken cancellationToken);
    Task<MeetingPdfContent?> GetMeetingPdfAsync(Guid organizationId, Guid meetingId, CancellationToken cancellationToken);
    Task<bool> DeleteAttachmentAsync(Guid organizationId, Guid actorId, Guid meetingId, Guid attachmentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<MeetingResponse>> GetPublishedMeetingsForMemberAsync(Guid memberAccountId, CancellationToken cancellationToken);
    Task<MeetingAttachmentContent?> GetMemberAttachmentAsync(Guid memberAccountId, Guid meetingId, Guid attachmentId, CancellationToken cancellationToken);
}
