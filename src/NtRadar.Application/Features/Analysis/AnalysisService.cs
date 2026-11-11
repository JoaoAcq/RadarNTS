using System.Net;
using Microsoft.Extensions.Logging;
using NtRadar.Application.Common;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;
using AnalysisEntity = NtRadar.Domain.Entities.Analysis;

namespace NtRadar.Application.Features.Analysis;

// Análise por IA das versões pendentes (T-303)
//
// Execução: trata as análises presas em InProgress há mais de StuckAfter (processo caiu no meio; sem isso a coleta
// adiaria a revisão dessas versões para sempre): voltam a Pending, ou Failed se já gastaram MaxAttempts tentativas ->
// seleciona até MaxVersions versões Pending (menos tentativas primeiro, depois as publicadas mais recentemente) ->
// para cada uma: StartAnalysis (gravado, para a coleta ver a análise em andamento; conta uma tentativa) -> baixa o
// PDF -> extrai o texto -> INoteAnalyzer -> remove \u0000 -> separa os marcos cujo trecho de origem é achado no PDF
// (PdfText.FindPageNumber) -> grava, num único SaveChanges, a Analysis, os marcos e o CompleteAnalysis.
//
// Conteúdo gravado (JSONB): o NoteAnalysisContent validado, com os marcos verificados em "milestones" e os não
// verificados em "unverifiedMilestones" (com o motivo). Marco não verificado nunca vira Milestone sozinho (o SPEC exige o
// trecho do PDF de origem), mas também não some: fica na análise para revisão humana (promoção na T-304,
// AnalysisReviewService; o marco promovido é humano e a reanálise não o apaga).
//
// Marcos da própria versão:
// - Se a IA devolveu marcos e nenhum foi verificado, a versão é concluída com RequiresMilestoneReview: nenhum marco é
//   criado nem apagado (os da análise anterior ficam) e o MilestoneTimeline não deixa a versão esconder as anteriores.
// - Senão, os marcos da IA não corrigidos são substituídos pelos novos (a análise anterior continua gravada com os dela).
//   Se a IA não devolveu data nenhuma, a versão decide o Cronograma vazio, como antes.
// - Marcos humanos ficam sempre. O marco da IA equivalente a um deles não é gravado: mesmo trecho de origem
//   (PdfTextNormalizer.SearchKey) de um marco corrigido à mão, ou mesmo tipo e data de um marco cadastrado à mão.
// - Marcos de outras versões nunca são tocados: quais valem no Cronograma é regra do MilestoneTimeline.
//
// Falhas:
// - Transitórias (provedor fora do ar, portal fora do ar/HTTP 5xx/408/429, IOException, timeout do PDF, erro de
//   persistência que não é conflito, alteração concorrente da linha na gravação — T-305, token xmin): a versão volta a
//   Pending; depois de MaxAttempts tentativas vira Failed.
// - RateLimited: volta a Pending sem contar a tentativa e encerra a execução (informa RetryAfter).
// - NotConfigured: encerra a execução sem alterar as versões (a tentativa é desfeita).
// - As demais (PDF inválido/protegido, HTTP 4xx, resposta inválida, bloqueio, recusa, duplicidade na gravação): Failed.
//   Failed não é repetido automaticamente: Revise (PDF republicado) e MarkForReanalysis (AnalysisReviewService, T-304;
//   tela na T-404) devolvem a versão à fila com as tentativas zeradas.
// A falha de uma versão não interrompe as outras. Se a gravação do resultado falhar, a versão é recarregada (estado do
// banco: InProgress) e devolvida a Pending/Failed; se nem isso gravar, a recuperação de análises presas resolve depois.
// Só o cancelamento do chamador é propagado (a versão em andamento volta a Pending sem contar a tentativa, se der).
public sealed class AnalysisService(
    INoteVersionRepository versions,
    IMilestoneRepository milestones,
    IAnalysisRepository analyses,
    IUnitOfWork unitOfWork,
    IPdfDownloader pdfDownloader,
    IPdfTextExtractor textExtractor,
    INoteAnalyzer analyzer,
    TimeProvider timeProvider,
    ILogger<AnalysisService> logger) : IAnalysisService
{
    // Versão enviada no prompt quando o portal não informa versão
    public const string NoVersionLabel = "(sem versão)";

    // Motivo gravado em unverifiedMilestones
    public const string ExcerptNotFoundReason = "Trecho de origem não encontrado no texto do PDF.";

    // Tempo máximo para devolver a Pending a versão em andamento quando o chamador cancela (host parando)
    private static readonly TimeSpan CancellationCleanupTimeout = TimeSpan.FromSeconds(5);

    public async Task<AnalysisRunSummary> AnalyzePendingAsync(AnalysisRunOptions options, CancellationToken cancellationToken = default)
    {
        ValidateOptions(options);
        cancellationToken.ThrowIfCancellationRequested();

        RunTally tally = new();
        await RecoverStuckAsync(options, tally, cancellationToken);

        IReadOnlyList<PendingAnalysis> pending = await versions.ListPendingAnalysisAsync(options.MaxVersions, cancellationToken);
        foreach (PendingAnalysis candidate in pending)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await AnalyzeVersionAsync(candidate, options, tally, cancellationToken);
            if (tally.StopReason != AnalysisRunStopReason.None)
            {
                break;
            }
        }

        return tally.ToSummary();
    }

    // Só a recuperação de análises presas, sem chamar o portal nem a IA (T-304): o Worker usa com a análise desligada ou
    // adiada pelo limite do provedor, para uma versão presa em InProgress não forçar toda coleta a ser varredura completa
    public async Task<AnalysisRunSummary> RecoverStuckAsync(AnalysisRunOptions options, CancellationToken cancellationToken = default)
    {
        ValidateOptions(options);
        cancellationToken.ThrowIfCancellationRequested();

        RunTally tally = new();
        await RecoverStuckAsync(options, tally, cancellationToken);
        return tally.ToSummary();
    }

    private static void ValidateOptions(AnalysisRunOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxVersions, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAttempts, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.StuckAfter, TimeSpan.Zero, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.PdfTimeout, TimeSpan.Zero, nameof(options));
    }

    // Análises presas: InProgress há mais de StuckAfter (ou sem início gravado) voltam a Pending, ou viram Failed se já
    // gastaram as tentativas; uma gravação só. Falha aqui não impede a execução (as presas ficam para a próxima)
    private async Task RecoverStuckAsync(AnalysisRunOptions options, RunTally tally, CancellationToken cancellationToken)
    {
        int recovered = 0;
        int failed = 0;
        try
        {
            IReadOnlyList<NoteVersion> stuck = await versions.ListStuckAnalysisAsync(timeProvider.GetUtcNow() - options.StuckAfter, cancellationToken);
            if (stuck.Count == 0)
            {
                return;
            }

            foreach (NoteVersion version in stuck)
            {
                if (version.AnalysisAttempts >= options.MaxAttempts)
                {
                    version.FailAnalysis();
                    failed++;
                }
                else
                {
                    version.ResetAnalysis();
                    recovered++;
                }
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (!OperationTimeout.IsCallerCancellation(exception, cancellationToken))
        {
            logger.LogError(exception, "Não foi possível tratar as análises presas em andamento; nova tentativa na próxima execução.");
            return;
        }

        tally.Recovered += recovered;
        tally.Failed += failed;
        logger.LogWarning(
            "Análises presas em andamento (há mais de {StuckAfter}): {Recovered} voltaram a Pending, {Failed} esgotaram as tentativas.",
            options.StuckAfter,
            recovered,
            failed);
    }

    private async Task AnalyzeVersionAsync(PendingAnalysis candidate, AnalysisRunOptions options, RunTally tally, CancellationToken cancellationToken)
    {
        // Carga e início gravado antes de chamar o portal e a IA: a coleta vê a análise em andamento e adia a revisão,
        // e uma queda do processo deixa o rastro que a recuperação usa (AnalysisStartedAt)
        NoteVersion? version;
        try
        {
            version = await versions.GetByIdAsync(candidate.NoteVersionId, cancellationToken);
            if (version is null || version.AnalysisStatus != AnalysisStatus.Pending)
            {
                // Mudou entre a seleção e agora (outra execução, exclusão): fica para a próxima seleção
                return;
            }

            version.StartAnalysis(timeProvider.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (!OperationTimeout.IsCallerCancellation(exception, cancellationToken))
        {
            tally.Retried++;
            logger.LogWarning(exception, "Não foi possível iniciar a análise da NT {Number} versão {Version}; fica para a próxima execução.", candidate.NoteNumber, candidate.Version);
            return;
        }

        Outcome outcome = await RunAnalysisAsync(version, candidate, options, tally, cancellationToken);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (!OperationTimeout.IsCallerCancellation(exception, cancellationToken))
        {
            await RecoverFailedSaveAsync(candidate, options, exception, tally, cancellationToken);
            return;
        }

        Count(outcome, candidate, tally);
    }

    // Faz a análise e deixa tudo pronto para o SaveChanges (análise, marcos e novo estado da versão)
    private async Task<Outcome> RunAnalysisAsync(
        NoteVersion version,
        PendingAnalysis candidate,
        AnalysisRunOptions options,
        RunTally tally,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ProduceAsync(version, candidate, options, cancellationToken);
        }
        catch (AnalysisFailedException exception) when (exception.Reason == AnalysisFailureReason.NotConfigured)
        {
            version.CancelAnalysis();
            tally.StopReason = AnalysisRunStopReason.NotConfigured;
            logger.LogInformation("Análise por IA não configurada; nenhuma versão foi analisada: {Reason}", exception.Message);
            return Outcome.Untouched;
        }
        catch (AnalysisFailedException exception) when (exception.Reason == AnalysisFailureReason.RateLimited)
        {
            version.CancelAnalysis();
            tally.StopReason = AnalysisRunStopReason.RateLimited;
            tally.RetryAfter = exception.RetryAfter;
            logger.LogWarning("Limite do provedor de IA atingido na NT {Number} versão {Version}; execução encerrada.", candidate.NoteNumber, candidate.Version);
            return Outcome.Retried;
        }
        catch (Exception exception) when (IsTransient(exception) && !OperationTimeout.IsCallerCancellation(exception, cancellationToken))
        {
            return RetryOrFail(version, options, exception, candidate);
        }
        catch (Exception exception) when (!OperationTimeout.IsCallerCancellation(exception, cancellationToken))
        {
            version.FailAnalysis();
            logger.LogWarning(exception, "Análise da NT {Number} versão {Version} falhou.", candidate.NoteNumber, candidate.Version);
            return Outcome.Failed;
        }
        catch (OperationCanceledException)
        {
            await ReleaseOnCancellationAsync(version);
            throw;
        }
    }

    private async Task<Outcome> ProduceAsync(NoteVersion version, PendingAnalysis candidate, AnalysisRunOptions options, CancellationToken cancellationToken)
    {
        // F-002 (NT conjunta): o mesmo PDF já analisado em outra categoria é reaproveitado, sem chamar a IA de novo
        if (version.PdfSha256 is { } hash
            && await analyses.FindLatestForSamePdfAsync(hash, version.Id, cancellationToken) is { } source)
        {
            return await ReuseAsync(version, source, cancellationToken);
        }

        DownloadedPdf pdf = await OperationTimeout.RunAsync(
            token => pdfDownloader.DownloadAsync(version.PdfUrl, token),
            options.PdfTimeout,
            $"O PDF {version.PdfUrl} não foi baixado em {options.PdfTimeout}.",
            cancellationToken);

        PdfText text = await textExtractor.ExtractAsync(pdf.Content, cancellationToken);

        NoteAnalysisRequest request = new(candidate.NoteNumber, version.Version ?? NoVersionLabel, candidate.CategoryCode, candidate.NoteTitle, text);
        NoteAnalysisResult result = await analyzer.AnalyzeAsync(request, cancellationToken);

        // \u0000 sai antes da verificação (o trecho gravado é o mesmo que foi conferido) e antes do JSONB
        NoteAnalysisContent sanitized = NoteAnalysisContentJson.Sanitize(result.Content);
        List<(AnalyzedMilestone Milestone, int Page)> verified = [];
        List<UnverifiedMilestone> unverified = [];
        foreach (AnalyzedMilestone milestone in sanitized.Milestones)
        {
            if (text.FindPageNumber(milestone.SourceExcerpt) is { } page)
            {
                verified.Add((milestone, page));
            }
            else
            {
                unverified.Add(new UnverifiedMilestone(milestone.Date, milestone.Type, milestone.Description, milestone.SourceExcerpt, ExcerptNotFoundReason));
            }
        }

        bool requiresReview = verified.Count == 0 && unverified.Count > 0;
        NoteAnalysisContent content = sanitized with
        {
            Milestones = [.. verified.Select(item => item.Milestone)],
            UnverifiedMilestones = unverified,
        };

        // Todas as entidades são criadas (e validadas) antes de qualquer Add, para nada ficar pela metade
        AnalysisEntity analysis = AnalysisEntity.Create(
            version.Id,
            result.ModelName.Replace("\0", string.Empty, StringComparison.Ordinal),
            NoteAnalysisContentJson.Serialize(content),
            content.Impact,
            timeProvider.GetUtcNow());

        List<Milestone> replaced = [];
        List<Milestone> created = [];
        if (!requiresReview)
        {
            IReadOnlyList<Milestone> existing = await LoadMilestonesAsync(version.Id, cancellationToken);
            List<Milestone> human = [.. existing.Where(IsHumanMilestone)];
            replaced.AddRange(existing.Where(milestone => !IsHumanMilestone(milestone)));
            created.AddRange(verified
                .Where(item => !MatchesHuman(item.Milestone, human))
                .Select(item => Milestone.Create(version.Id, item.Milestone.Date, item.Milestone.Type, item.Milestone.Description, item.Milestone.SourceExcerpt, item.Page)));
        }

        analyses.Add(analysis);
        foreach (Milestone milestone in replaced)
        {
            milestones.Remove(milestone);
        }

        foreach (Milestone milestone in created)
        {
            milestones.Add(milestone);
        }

        version.CompleteAnalysis(requiresReview);
        return Outcome.Completed(created.Count, unverified.Count, requiresReview);
    }

    // Copia a análise e os marcos com trecho de origem da versão de mesmo PDF (o texto é idêntico, então trecho e página
    // continuam valendo); os marcos humanos desta versão ficam, como numa análise normal
    private async Task<Outcome> ReuseAsync(NoteVersion version, AnalysisEntity source, CancellationToken cancellationToken)
    {
        NoteVersion? sourceVersion = await versions.GetByIdAsync(source.NoteVersionId, cancellationToken);
        bool requiresReview = sourceVersion?.RequiresMilestoneReview ?? false;

        AnalysisEntity analysis = AnalysisEntity.Create(version.Id, source.AiModel, source.Content, source.Impact, timeProvider.GetUtcNow());

        List<Milestone> replaced = [];
        List<Milestone> created = [];
        if (!requiresReview)
        {
            IReadOnlyList<Milestone> sourceMilestones = await LoadMilestonesAsync(source.NoteVersionId, cancellationToken);
            IReadOnlyList<Milestone> existing = await LoadMilestonesAsync(version.Id, cancellationToken);
            List<Milestone> human = [.. existing.Where(IsHumanMilestone)];
            replaced.AddRange(existing.Where(milestone => !IsHumanMilestone(milestone)));
            created.AddRange(sourceMilestones
                .Where(milestone => milestone.SourceExcerpt is not null)
                .Where(milestone => !MatchesHuman(new AnalyzedMilestone(milestone.Date, milestone.Type, milestone.Description, milestone.SourceExcerpt!), human))
                .Select(milestone => Milestone.Create(version.Id, milestone.Date, milestone.Type, milestone.Description, milestone.SourceExcerpt, milestone.SourcePage)));
        }

        analyses.Add(analysis);
        foreach (Milestone milestone in replaced)
        {
            milestones.Remove(milestone);
        }

        foreach (Milestone milestone in created)
        {
            milestones.Add(milestone);
        }

        version.CompleteAnalysis(requiresReview);
        logger.LogInformation("Análise reaproveitada da versão {SourceVersionId} (mesmo PDF) para a versão {VersionId}.", source.NoteVersionId, version.Id);
        return Outcome.Completed(created.Count, 0, requiresReview);
    }

    // Erro do repositório (banco fora do ar) é transitório; o cancelamento do chamador segue como veio.
    // Caminho de alteração (T-305): os marcos substituídos são removidos e precisam vir rastreados, com o xmin lido
    private async Task<IReadOnlyList<Milestone>> LoadMilestonesAsync(Guid noteVersionId, CancellationToken cancellationToken)
    {
        try
        {
            return await milestones.ListByVersionsForUpdateAsync([noteVersionId], cancellationToken);
        }
        catch (Exception exception) when (!OperationTimeout.IsCallerCancellation(exception, cancellationToken))
        {
            throw new TransientPersistenceException(exception);
        }
    }

    // A gravação do resultado falhou: o UnitOfWork desanexou tudo. Recarrega a versão (no banco: InProgress, com o início
    // e a tentativa gravados) e a devolve a Pending (ou Failed: conflito definitivo ou tentativas esgotadas).
    // Alteração concorrente (T-305) é transitória: o recarregamento já traz o estado novo e a análise é refeita depois
    private async Task RecoverFailedSaveAsync(
        PendingAnalysis candidate,
        AnalysisRunOptions options,
        Exception saveFailure,
        RunTally tally,
        CancellationToken cancellationToken)
    {
        logger.LogError(saveFailure, "Não foi possível gravar a análise da NT {Number} versão {Version}.", candidate.NoteNumber, candidate.Version);

        try
        {
            NoteVersion? reloaded = await versions.GetByIdAsync(candidate.NoteVersionId, cancellationToken);
            if (reloaded is not { AnalysisStatus: AnalysisStatus.InProgress })
            {
                tally.Retried++;
                return;
            }

            Outcome outcome;
            if (saveFailure is ConflictException { Reason: not ConflictReason.ConcurrentChange })
            {
                reloaded.FailAnalysis();
                outcome = Outcome.Failed;
            }
            else
            {
                outcome = RetryOrFail(reloaded, options, saveFailure, candidate);
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
            Count(outcome, candidate, tally);
        }
        catch (Exception exception) when (!OperationTimeout.IsCallerCancellation(exception, cancellationToken))
        {
            // Fica InProgress no banco e é recuperada depois de StuckAfter
            tally.Retried++;
            logger.LogError(exception, "A NT {Number} versão {Version} ficou em andamento; será recuperada depois.", candidate.NoteNumber, candidate.Version);
        }
    }

    // Falha transitória: volta a Pending, ou Failed se a versão já gastou as tentativas permitidas
    private Outcome RetryOrFail(NoteVersion version, AnalysisRunOptions options, Exception exception, PendingAnalysis candidate)
    {
        if (version.AnalysisAttempts >= options.MaxAttempts)
        {
            version.FailAnalysis();
            logger.LogWarning(exception, "Análise da NT {Number} versão {Version} falhou de novo e esgotou as {MaxAttempts} tentativas.", candidate.NoteNumber, candidate.Version, options.MaxAttempts);
            return Outcome.Failed;
        }

        version.ResetAnalysis();
        logger.LogWarning(exception, "Análise da NT {Number} versão {Version} adiada (falha transitória, tentativa {Attempt}).", candidate.NoteNumber, candidate.Version, version.AnalysisAttempts);
        return Outcome.Retried;
    }

    private void Count(Outcome outcome, PendingAnalysis candidate, RunTally tally)
    {
        switch (outcome.Kind)
        {
            case OutcomeKind.Completed:
                tally.Completed++;
                tally.MilestonesCreated += outcome.Created;
                tally.MilestonesUnverified += outcome.Unverified;
                logger.LogInformation(
                    "Análise da NT {Number} versão {Version} concluída: {Created} marcos gravados, {Unverified} não verificados (trecho não achado no PDF, guardados para revisão), revisão de marcos: {RequiresReview}.",
                    candidate.NoteNumber,
                    candidate.Version,
                    outcome.Created,
                    outcome.Unverified,
                    outcome.RequiresReview);
                break;
            case OutcomeKind.Retried:
                tally.Retried++;
                break;
            case OutcomeKind.Failed:
                tally.Failed++;
                break;
        }
    }

    // Cadastrado à mão (sem trecho de origem) ou corrigido à mão: a análise nunca apaga
    private static bool IsHumanMilestone(Milestone milestone)
    {
        return milestone.IsManuallyCorrected || milestone.SourceExcerpt is null;
    }

    // Marco da IA equivalente a um humano: mesmo trecho de um corrigido à mão (a correção vence) ou mesmo tipo e data
    // de um cadastrado à mão (sem trecho). Outros marcos do mesmo tipo (ex.: datas por grupo de contribuintes) entram
    private static bool MatchesHuman(AnalyzedMilestone candidate, List<Milestone> human)
    {
        string? key = null;
        foreach (Milestone milestone in human)
        {
            if (milestone.SourceExcerpt is null)
            {
                if (milestone.Type == candidate.Type && milestone.Date == candidate.Date)
                {
                    return true;
                }

                continue;
            }

            key ??= PdfTextNormalizer.SearchKey(candidate.SourceExcerpt);
            if (PdfTextNormalizer.SearchKey(milestone.SourceExcerpt) == key)
            {
                return true;
            }
        }

        return false;
    }

    // Vale tentar de novo mais tarde: provedor fora do ar, portal fora do ar (5xx, 408, 429, rede, conexão cortada),
    // timeout do PDF e erro de persistência. Outros 4xx (404, 410, 403) e conteúdo que não é PDF são definitivos
    private static bool IsTransient(Exception exception)
    {
        return exception switch
        {
            AnalysisFailedException failure => failure.IsTransient,
            TransientPersistenceException => true,
            TimeoutException => true,
            HttpRequestException { StatusCode: null } => true,
            HttpRequestException { StatusCode: { } status } => (int)status >= 500 || status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests,
            IOException => true,
            _ => false,
        };
    }

    // Host parando no meio da análise: devolve a versão a Pending sem contar a tentativa (melhor esforço, com tempo
    // curto) para não esperar StuckAfter; se não der, a recuperação de análises presas resolve depois
    private async Task ReleaseOnCancellationAsync(NoteVersion version)
    {
        try
        {
            version.CancelAnalysis();
            using CancellationTokenSource cleanup = new(CancellationCleanupTimeout);
            await unitOfWork.SaveChangesAsync(cleanup.Token);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Análise interrompida; a versão {NoteVersionId} será recuperada depois.", version.Id);
        }
    }

    // Erro de um repositório durante a análise, tratado como falha transitória
    private sealed class TransientPersistenceException(Exception innerException)
        : Exception("Falha de persistência durante a análise.", innerException);

    private enum OutcomeKind
    {
        Untouched,
        Completed,
        Retried,
        Failed,
    }

    private sealed record Outcome(OutcomeKind Kind, int Created = 0, int Unverified = 0, bool RequiresReview = false)
    {
        public static Outcome Untouched { get; } = new(OutcomeKind.Untouched);

        public static Outcome Retried { get; } = new(OutcomeKind.Retried);

        public static Outcome Failed { get; } = new(OutcomeKind.Failed);

        public static Outcome Completed(int created, int unverified, bool requiresReview) => new(OutcomeKind.Completed, created, unverified, requiresReview);
    }

    // Contadores de uma execução
    private sealed class RunTally
    {
        public int Recovered { get; set; }

        public int Completed { get; set; }

        public int Failed { get; set; }

        public int Retried { get; set; }

        public int MilestonesCreated { get; set; }

        public int MilestonesUnverified { get; set; }

        public AnalysisRunStopReason StopReason { get; set; }

        public TimeSpan? RetryAfter { get; set; }

        public AnalysisRunSummary ToSummary()
        {
            return new AnalysisRunSummary(Recovered, Completed, Failed, Retried, MilestonesCreated, MilestonesUnverified, StopReason, RetryAfter);
        }
    }
}
