using NtRadar.Domain.Common;
using NtRadar.Domain.Enums;

namespace NtRadar.Domain.Entities;

// Versão publicada de uma NT (PDF próprio, análise e marcos próprios)
// Version nula é válida (portal sem versão); PdfSha256 nulo indica cadastro manual sem o PDF baixado
// Version é gravada em minúsculas; a chave do VersionChangeDetector (Application) usa a mesma normalização,
// então "1.10A" e "1.10a" são a mesma versão nos dois lados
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

    public static NoteVersion Create(Guid technicalNoteId, string? version, DateOnly publishedOn, Uri pdfUrl, string? pdfSha256)
    {
        return new NoteVersion(
            Guard.NotEmpty(technicalNoteId, "NT da versão"),
            Guard.OptionalText(version)?.ToLowerInvariant(),
            Guard.NotDefault(publishedOn, "Data de publicação"),
            Guard.AbsoluteUri(pdfUrl, "URL do PDF"),
            pdfSha256 is null ? null : Guard.Sha256(pdfSha256, "Hash do PDF"));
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
    public void MarkForReanalysis()
    {
        EnsureNotInProgress();
        NeedsReanalysis = true;
        AnalysisStatus = AnalysisStatus.Pending;
    }

    // Pending ou Failed -> InProgress
    public void StartAnalysis()
    {
        if (AnalysisStatus is not (AnalysisStatus.Pending or AnalysisStatus.Failed))
        {
            throw new DomainException($"Não é possível iniciar a análise no estado {AnalysisStatus}.");
        }

        AnalysisStatus = AnalysisStatus.InProgress;
    }

    // InProgress -> Completed; a reanálise pendente é atendida
    public void CompleteAnalysis()
    {
        EnsureInProgress();
        AnalysisStatus = AnalysisStatus.Completed;
        NeedsReanalysis = false;
    }

    // InProgress -> Failed; a flag de reanálise é mantida
    public void FailAnalysis()
    {
        EnsureInProgress();
        AnalysisStatus = AnalysisStatus.Failed;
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
