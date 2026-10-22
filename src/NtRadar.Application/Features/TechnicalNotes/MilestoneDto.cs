using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.TechnicalNotes;

public sealed record MilestoneDto(
    Guid Id,
    Guid NoteVersionId,
    DateOnly Date,
    MilestoneType Type,
    string Description,
    string? SourceExcerpt,
    bool IsManuallyCorrected)
{
    public static MilestoneDto From(Milestone milestone)
    {
        return new MilestoneDto(
            milestone.Id,
            milestone.NoteVersionId,
            milestone.Date,
            milestone.Type,
            milestone.Description,
            milestone.SourceExcerpt,
            milestone.IsManuallyCorrected);
    }
}
