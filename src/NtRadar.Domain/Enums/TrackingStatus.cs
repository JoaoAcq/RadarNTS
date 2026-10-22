namespace NtRadar.Domain.Enums;

// Estado do acompanhamento pessoal de uma NT; valores explícitos a partir de 1 (0 é inválido)
public enum TrackingStatus
{
    NotStarted = 1,
    InProgress = 2,
    Implemented = 3,
    NotApplicable = 4
}
