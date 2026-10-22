namespace NtRadar.Application.Features.Analysis;

// Saída da análise: conteúdo validado, modelo que respondeu e o JSON bruto (gravado em JSONB na T-303).
// O JSON bruto pode ser relido com NoteAnalysisResponseParser, que aplica de novo as mesmas regras de validação.
// Issues lista, em português, os itens descartados e o motivo; InputTruncated indica que o texto passou do limite
public sealed record NoteAnalysisResult(
    NoteAnalysisContent Content,
    string ModelName,
    string RawJson,
    IReadOnlyList<string> Issues,
    bool InputTruncated);
