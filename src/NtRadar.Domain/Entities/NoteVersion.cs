using NtRadar.Domain.Common;
using NtRadar.Domain.Enums;

namespace NtRadar.Domain.Entities;

// Versão publicada de uma NT (PDF próprio, análise e marcos próprios)
// Version nula é válida (portal sem versão); PdfSha256 nulo indica cadastro manual sem o PDF baixado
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
            Guard.OptionalText(version),
            Guard.NotDefault(publishedOn, "Data de publicação"),
            Guard.AbsoluteUri(pdfUrl, "URL do PDF"),
            pdfSha256 is null ? null : Guard.Sha256(pdfSha256, "Hash do PDF"));
    }

    // Grava o hash do PDF sem disparar reanálise (ex.: versão cadastrada à mão que ganhou o PDF)
    public void SetPdfHash(string pdfSha256)
    {
        PdfSha256 = Guard.Sha256(pdfSha256, "Hash do PDF");
    }

    // Pede nova análise: volta para Pending e liga a flag até a próxima análise concluída
    public void MarkForReanalysis()
    {
        if (AnalysisStatus == AnalysisStatus.InProgress)
        {
            throw new DomainException("Não é possível pedir reanálise com uma análise em andamento.");
        }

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

    private void EnsureInProgress()
    {
        if (AnalysisStatus != AnalysisStatus.InProgress)
        {
            throw new DomainException($"A análise não está em andamento (estado {AnalysisStatus}).");
        }
    }
}
