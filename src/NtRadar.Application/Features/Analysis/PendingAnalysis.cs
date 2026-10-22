namespace NtRadar.Application.Features.Analysis;

// Retrato (só leitura) de uma versão à espera de análise, com a identificação da NT que vai no prompt (T-303)
// Version nula é válida (portal sem versão); a versão em si é recarregada pelo Id para mudar de estado
public sealed record PendingAnalysis(
    Guid NoteVersionId,
    string CategoryCode,
    string NoteNumber,
    string? NoteTitle,
    string? Version,
    Uri PdfUrl);
