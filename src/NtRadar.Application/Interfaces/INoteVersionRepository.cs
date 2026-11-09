using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.Collection;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Interfaces;

// Versões das Notas Técnicas; Add só marca para gravar (IUnitOfWork.SaveChangesAsync grava)
public interface INoteVersionRepository
{
    Task<NoteVersion?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    // Todas as versões de uma NT (qualquer ordem)
    Task<IReadOnlyList<NoteVersion>> ListByNoteAsync(Guid technicalNoteId, CancellationToken cancellationToken = default);

    void Add(NoteVersion version);

    // Retrato (só leitura) de todas as versões gravadas das categorias informadas, para o coletor (T-205)
    // categoryCodes já normalizados em maiúsculas, como Category grava
    Task<IReadOnlyList<KnownNoteVersion>> ListKnownAsync(IReadOnlyCollection<string> categoryCodes, CancellationToken cancellationToken = default);

    // Versão já gravada, de qualquer NT da categoria, cujo PDF tem este SHA-256 (T-702); nula se não houver
    // categoryCode em maiúsculas, como Category grava; havendo mais de uma, devolve a publicada primeiro (Id como desempate)
    Task<KnownNoteVersion?> FindByHashAsync(string categoryCode, string sha256, CancellationToken cancellationToken = default);

    // Retrato (só leitura) das versões com análise Pending (novas, revisadas ou marcadas para reanálise), menos tentativas
    // (AnalysisAttempts) primeiro e depois as publicadas mais recentemente, no máximo limit; a análise (T-303) recarrega
    // cada versão por GetByIdAsync
    Task<IReadOnlyList<PendingAnalysis>> ListPendingAnalysisAsync(int limit, CancellationToken cancellationToken = default);

    // Versões em InProgress iniciadas antes de startedBefore (ou sem início gravado): análise presa porque o processo
    // caiu no meio. Rastreadas: a análise as devolve a Pending e grava pelo IUnitOfWork
    Task<IReadOnlyList<NoteVersion>> ListStuckAnalysisAsync(DateTimeOffset startedBefore, CancellationToken cancellationToken = default);
}
