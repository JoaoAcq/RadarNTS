using NtRadar.Application.Common;
using NtRadar.Application.Features.TechnicalNotes;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;
using AnalysisEntity = NtRadar.Domain.Entities.Analysis;

namespace NtRadar.Application.Features.Analysis;

// Revisão humana da análise por IA (T-304; a tela entra com a T-404, MilestoneCorrectionDialog no Detalhe):
// - Promover um marco não verificado (unverifiedMilestones da análise vigente) a Milestone, com a data/tipo/descrição
//   confirmados ou corrigidos: nasce corrigido à mão (IsManuallyCorrected), guarda o trecho que a IA citou e não tem
//   página (o trecho não foi achado no PDF). O item continua no conteúdo da análise, marcado com PromotedMilestoneId
//   (escolha: marcar em vez de remover, para o histórico mostrar o que a IA disse e impedir promover duas vezes).
//   Por ser humano, a reanálise da versão nunca apaga o marco promovido (AnalysisService).
// - Concluir a revisão de marcos (NoteVersion.ConcludeMilestoneReview): a versão volta a decidir o Cronograma.
// - Recolocar na fila uma versão cuja análise falhou (NoteVersion.MarkForReanalysis, tentativas zeradas).
// A correção de um marco existente continua em TechnicalNoteService.CorrectMilestoneAsync (vale também em revisão).
// Erros: NotFoundException para versão/análise/marco inexistente; DomainException para regra violada;
// ConflictException para marco já promovido ou análise que deixou de ser a vigente (Reason Outdated) e, na gravação,
// para alteração concorrente (T-305, Reason ConcurrentChange: duas promoções simultâneas leem a mesma análise; o token
// xmin da análise recusa a segunda, sem marco duplicado nem marcação perdida).
public sealed class AnalysisReviewService(
    INoteVersionRepository versions,
    IMilestoneRepository milestones,
    IAnalysisRepository analyses,
    IUnitOfWork unitOfWork)
{
    // Tudo é validado (versão, análise vigente, item, campos do marco) antes de qualquer alteração; uma gravação só
    public async Task<MilestoneDto> PromoteUnverifiedMilestoneAsync(PromoteUnverifiedMilestoneCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        NoteVersion version = await GetVersionAsync(command.NoteVersionId, cancellationToken);

        AnalysisEntity analysis = await analyses.GetLatestByVersionAsync(version.Id, cancellationToken)
            ?? throw new NotFoundException($"A versão {version.Id} não tem análise.");

        if (analysis.Id != command.AnalysisId)
        {
            throw new ConflictException(ConflictMessages.AnalysisOutdated, ConflictReason.Outdated);
        }

        NoteAnalysisContent content = NoteAnalysisContentJson.Deserialize(analysis.Content);
        if (command.UnverifiedIndex < 0 || command.UnverifiedIndex >= content.UnverifiedMilestones.Count)
        {
            throw new NotFoundException($"Marco não verificado {command.UnverifiedIndex} não encontrado na análise.");
        }

        UnverifiedMilestone unverified = content.UnverifiedMilestones[command.UnverifiedIndex];
        if (unverified.PromotedMilestoneId is not null)
        {
            throw new ConflictException(ConflictMessages.UnverifiedMilestonePromoted, ConflictReason.Outdated);
        }

        // Create valida os campos; Correct marca como corrigido à mão (mantém o trecho e a página nula)
        Milestone milestone = Milestone.Create(version.Id, command.Date, command.Type, command.Description, unverified.SourceExcerpt);
        milestone.Correct(command.Date, command.Type, command.Description);

        List<UnverifiedMilestone> updated = [.. content.UnverifiedMilestones];
        updated[command.UnverifiedIndex] = unverified with { PromotedMilestoneId = milestone.Id };
        analysis.ReviseContent(NoteAnalysisContentJson.Serialize(content with { UnverifiedMilestones = updated }));

        milestones.Add(milestone);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return MilestoneDto.From(milestone);
    }

    // Sem revisão pendente: DomainException (NoteVersion)
    public async Task ConcludeMilestoneReviewAsync(Guid noteVersionId, CancellationToken cancellationToken = default)
    {
        NoteVersion version = await GetVersionAsync(noteVersionId, cancellationToken);

        version.ConcludeMilestoneReview();
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    // Só versão Failed: a análise não repete Failed sozinha. Pedir reanálise de uma versão concluída não é desta task
    public async Task RequeueFailedAnalysisAsync(Guid noteVersionId, CancellationToken cancellationToken = default)
    {
        NoteVersion version = await GetVersionAsync(noteVersionId, cancellationToken);

        if (version.AnalysisStatus != AnalysisStatus.Failed)
        {
            throw new DomainException($"Só uma versão com análise que falhou volta para a fila (estado atual: {version.AnalysisStatus}).");
        }

        version.MarkForReanalysis();
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<NoteVersion> GetVersionAsync(Guid noteVersionId, CancellationToken cancellationToken)
    {
        return await versions.GetByIdAsync(noteVersionId, cancellationToken)
            ?? throw new NotFoundException($"Versão {noteVersionId} não encontrada.");
    }
}
