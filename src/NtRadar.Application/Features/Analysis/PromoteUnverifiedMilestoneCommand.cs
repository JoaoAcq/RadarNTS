using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.Analysis;

// Promoção de um marco não verificado (T-304) com a data, o tipo e a descrição confirmados ou corrigidos pela pessoa.
// AnalysisId é a análise que a tela mostrou (precisa ser a vigente da versão) e UnverifiedIndex a posição do marco
// em unverifiedMilestones dessa análise (a partir de 0)
public sealed record PromoteUnverifiedMilestoneCommand(
    Guid NoteVersionId,
    Guid AnalysisId,
    int UnverifiedIndex,
    DateOnly Date,
    MilestoneType Type,
    string Description);
