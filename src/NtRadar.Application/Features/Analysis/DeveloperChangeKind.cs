namespace NtRadar.Application.Features.Analysis;

// Tipo da mudança técnica; tipo desconhecido devolvido pela IA vira Other (a mudança não é descartada)
public enum DeveloperChangeKind
{
    Other = 0,
    Layout = 1,
    Field = 2,
    ValidationRule = 3,
    WebService = 4,
    Schema = 5
}
