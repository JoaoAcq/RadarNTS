using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.TechnicalNotes;

// Marco cadastrado à mão em uma versão (sem trecho de origem do PDF)
public sealed record AddMilestoneCommand(
    Guid NoteVersionId,
    DateOnly Date,
    MilestoneType Type,
    string Description);
