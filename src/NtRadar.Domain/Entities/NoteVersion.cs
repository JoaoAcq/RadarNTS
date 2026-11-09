using NtRadar.Domain.Common;
using NtRadar.Domain.Enums;

namespace NtRadar.Domain.Entities;

// Versão publicada de uma NT (PDF próprio, análise e marcos próprios)
// Version nula é válida (portal sem versão); PdfSha256 nulo indica cadastro manual sem o PDF baixado
// Version é gravada na forma canônica (NoteVersionNumber.Canonicalize: "M.mm" + sufixo em minúsculas, T-701);
// a chave do VersionChangeDetector (Application) usa a mesma função, então "1.10A", "v1.10a" e "1.10a" são a mesma versão
public sealed class NoteVersion : Entity
{
    // Construtor para o EF Core (T-103)
    private NoteVersion()
    {
        PdfUrl = null!;
    }

    private NoteVersion(Guid technicalNoteId, string? version, DateOnly publishedOn, Uri pdfUrl, string? pdfSha256)
    {
        TechnicalNoteId = technicalNoteId;
        Version = version;
        PublishedOn = publishedOn;
        PdfUrl = pdfUrl;
        PdfSha256 = pdfSha256;
        AnalysisStatus = AnalysisStatus.Pending;
    }

    public Guid TechnicalNoteId { get; private set; }

    public string? Version { get; private set; }

    public DateOnly PublishedOn { get; private set; }

    public Uri PdfUrl { get; private set; }

    public string? PdfSha256 { get; private set; }

    public AnalysisStatus AnalysisStatus { get; private set; }

    // Ligado quando o PDF da versão foi republicado (hash diferente) e a análise precisa ser refeita
    public bool NeedsReanalysis { get; private set; }

    // Início (UTC) da análise em andamento; nulo fora de InProgress
    public DateTimeOffset? AnalysisStartedAt { get; private set; }

    // Tentativas de análise desde a última conclusão/revisão/pedido de reanálise (contada em StartAnalysis);
    // a análise (T-303) marca Failed quando as falhas transitórias passam do limite configurado
    public int AnalysisAttempts { get; private set; }

    // Última análise concluída devolveu marcos, mas nenhum com trecho achado no PDF: os marcos precisam de revisão
    // e a versão não decide sozinha o Cronograma (MilestoneTimeline cai para a versão anterior, como se estivesse Pending)
    public bool RequiresMilestoneReview { get; private set; }

    public static NoteVersion Create(Guid technicalNoteId, string? version, DateOnly publishedOn, Uri pdfUrl, string? pdfSha256)
    {
        return new NoteVersion(
            Guard.NotEmpty(technicalNoteId, "NT da versão"),
            NoteVersionNumber.Canonicalize(version),
            Guard.NotDefault(publishedOn, "Data de publicação"),
            Guard.AbsoluteUri(pdfUrl, "URL do PDF"),
            pdfSha256 is null ? null : Guard.Sha256(pdfSha256, "Hash do PDF"));
    }

    // Manutenção (T-703): regrava a versão já gravada na forma canônica (NoteVersionNumber.Canonicalize); devolve se mudou.
    // Não mexe no hash nem na análise
    public bool NormalizeVersion()
    {
        string? canonical = NoteVersionNumber.Canonicalize(Version);
        if (canonical == Version)
        {
            return false;
        }

        Version = canonical;
        return true;
    }

    // Grava o hash do PDF sem disparar reanálise (ex.: versão cadastrada à mão que ganhou o PDF)
    // Só vale para versão sem hash ou com o mesmo hash; trocar o PDF de uma versão é Revise
    public void SetPdfHash(string pdfSha256)
    {
        string validHash = Guard.Sha256(pdfSha256, "Hash do PDF");

        if (PdfSha256 is not null && PdfSha256 != validHash)
        {
            throw new DomainException("A versão já tem outro hash de PDF; use a revisão para trocar o PDF.");
        }

        PdfSha256 = validHash;
    }

    // Revisão da mesma versão (portal republicou o PDF corrigido): troca o hash e pede reanálise
    // Valida tudo antes de alterar, para que hash e reanálise mudem juntos ou nada mude
    public void Revise(string pdfSha256)
    {
        EnsureNotInProgress();
        string validHash = Guard.Sha256(pdfSha256, "Hash do PDF");

        if (PdfSha256 is null)
        {
            throw new DomainException("A versão não tem hash de PDF; use SetPdfHash para gravar o primeiro.");
        }

        if (PdfSha256 == validHash)
        {
            throw new DomainException("O PDF não mudou (mesmo hash); não há revisão.");
        }

        PdfSha256 = validHash;
        NeedsReanalysis = true;
        AnalysisStatus = AnalysisStatus.Pending;
        AnalysisAttempts = 0;
    }

    // Atualiza os dados da listagem do portal (data e URL do PDF), ex.: link trocado ou republicação com o mesmo PDF
    // Não mexe no hash nem na análise; o coletor (T-205) guarda os valores para só baixar o PDF quando eles mudarem
    public void UpdatePublication(DateOnly publishedOn, Uri pdfUrl)
    {
        EnsureValidPublication(publishedOn, pdfUrl);

        PublishedOn = publishedOn;
        PdfUrl = pdfUrl;
    }

    // Valida data e URL da listagem sem alterar nada: o coletor chama antes de Revise/SetPdfHash, para que
    // um UpdatePublication recusado nunca deixe a versão alterada pela metade
    public static void EnsureValidPublication(DateOnly publishedOn, Uri pdfUrl)
    {
        Guard.NotDefault(publishedOn, "Data de publicação");
        Guard.AbsoluteUri(pdfUrl, "URL do PDF");
    }

    // Pede nova análise: volta para Pending e liga a flag até a próxima análise concluída
    // Também é o caminho para reanalisar uma versão Failed (a análise não repete Failed sozinha), com as tentativas zeradas
    public void MarkForReanalysis()
    {
        EnsureNotInProgress();
        NeedsReanalysis = true;
        AnalysisStatus = AnalysisStatus.Pending;
        AnalysisAttempts = 0;
    }

    // Conclusão da revisão humana dos marcos (T-304): desliga RequiresMilestoneReview e a versão volta a decidir o
    // Cronograma (MilestoneTimeline): com os marcos que tiver (promovidos, corrigidos ou cadastrados à mão) ou, sem
    // nenhum, deixando a NT sem datas. Não mexe no estado da análise; uma análise concluída depois recalcula a flag
    public void ConcludeMilestoneReview()
    {
        if (!RequiresMilestoneReview)
        {
            throw new DomainException("A versão não tem revisão de marcos pendente.");
        }

        RequiresMilestoneReview = false;
    }

    // Pending ou Failed -> InProgress; startedAt vem de quem chama (sem relógio no domínio) e é gravado em UTC,
    // para a análise (T-303) reconhecer uma análise presa em InProgress (processo caiu no meio) e devolvê-la a Pending
    public void StartAnalysis(DateTimeOffset startedAt)
    {
        DateTimeOffset validStart = Guard.NotDefault(startedAt, "Início da análise").ToUniversalTime();

        if (AnalysisStatus is not (AnalysisStatus.Pending or AnalysisStatus.Failed))
        {
            throw new DomainException($"Não é possível iniciar a análise no estado {AnalysisStatus}.");
        }

        AnalysisStatus = AnalysisStatus.InProgress;
        AnalysisStartedAt = validStart;
        AnalysisAttempts++;
    }

    // InProgress -> Completed; a reanálise pendente é atendida e as tentativas são zeradas
    // requiresMilestoneReview: a IA devolveu marcos, mas nenhum foi verificado no PDF (ver RequiresMilestoneReview)
    public void CompleteAnalysis(bool requiresMilestoneReview = false)
    {
        EnsureInProgress();
        AnalysisStatus = AnalysisStatus.Completed;
        NeedsReanalysis = false;
        AnalysisStartedAt = null;
        AnalysisAttempts = 0;
        RequiresMilestoneReview = requiresMilestoneReview;
    }

    // InProgress -> Failed; a flag de reanálise é mantida
    public void FailAnalysis()
    {
        EnsureInProgress();
        AnalysisStatus = AnalysisStatus.Failed;
        AnalysisStartedAt = null;
    }

    // InProgress -> Pending: a análise foi interrompida sem resultado e deve ser tentada de novo
    // (falha transitória do provedor, analisador sem configuração ou análise presa depois de uma queda do processo);
    // a flag de reanálise é mantida
    public void ResetAnalysis()
    {
        EnsureInProgress();
        AnalysisStatus = AnalysisStatus.Pending;
        AnalysisStartedAt = null;
    }

    // InProgress -> Pending sem contar a tentativa: a interrupção não foi culpa da versão
    // (limite do provedor, analisador sem configuração, host parando)
    public void CancelAnalysis()
    {
        ResetAnalysis();
        AnalysisAttempts = Math.Max(0, AnalysisAttempts - 1);
    }

    private void EnsureNotInProgress()
    {
        if (AnalysisStatus == AnalysisStatus.InProgress)
        {
            throw new DomainException("Operação não permitida com uma análise em andamento.");
        }
    }

    private void EnsureInProgress()
    {
        if (AnalysisStatus != AnalysisStatus.InProgress)
        {
            throw new DomainException($"A análise não está em andamento (estado {AnalysisStatus}).");
        }
    }
}
