namespace NtRadar.Application.Features.Collection;

// Resultado de uma execução da coleta. Succeeded: todas as fontes coletaram; PartiallySucceeded: parte das fontes
// falhou; Failed: todas as fontes falharam ou a execução inteira lançou exceção. Valores explícitos (gravados como int)
public enum CollectionRunOutcome
{
    Succeeded = 1,
    PartiallySucceeded = 2,
    Failed = 3
}
