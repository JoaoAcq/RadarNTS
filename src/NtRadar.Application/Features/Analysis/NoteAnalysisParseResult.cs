namespace NtRadar.Application.Features.Analysis;

// Resultado da leitura do JSON da IA: conteúdo validado, motivos dos itens descartados (em português)
// e o texto JSON sem a cerca de markdown, pronto para gravar em JSONB (Analysis.Content exige um objeto JSON)
public sealed record NoteAnalysisParseResult(NoteAnalysisContent Content, IReadOnlyList<string> Issues, string Json);
