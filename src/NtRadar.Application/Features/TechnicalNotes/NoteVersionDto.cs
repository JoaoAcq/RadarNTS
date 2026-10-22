using NtRadar.Domain.Entities;

namespace NtRadar.Application.Features.TechnicalNotes;

public sealed record NoteVersionDto(
    Guid Id,
    Guid TechnicalNoteId,
    string? Version,
    DateOnly PublishedOn,
    Uri PdfUrl)
{
    public static NoteVersionDto From(NoteVersion version)
    {
        return new NoteVersionDto(version.Id, version.TechnicalNoteId, version.Version, version.PublishedOn, version.PdfUrl);
    }
}
