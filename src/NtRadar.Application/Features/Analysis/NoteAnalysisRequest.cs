namespace NtRadar.Application.Features.Analysis;

// Entrada da análise: identificação da versão da NT e o texto do PDF por página (T-301)
// Title é opcional (nem toda listagem de portal traz um título separado do número)
public sealed record NoteAnalysisRequest(string NoteNumber, string Version, string CategoryCode, string? Title, PdfText Text);
