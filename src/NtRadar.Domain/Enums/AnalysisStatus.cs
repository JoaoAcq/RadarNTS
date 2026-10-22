namespace NtRadar.Domain.Enums;

// Estado da análise por IA de uma versão; valores explícitos a partir de 1 (0 é inválido)
public enum AnalysisStatus
{
    Pending = 1,
    InProgress = 2,
    Completed = 3,
    Failed = 4
}
