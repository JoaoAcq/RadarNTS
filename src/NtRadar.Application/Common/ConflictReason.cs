namespace NtRadar.Application.Common;

// Por que a gravação foi recusada (T-305): quem chama decide se vale tentar de novo
public enum ConflictReason
{
    // O registro já existe (pré-checagem do caso de uso ou violação de unicidade no banco): definitivo
    Duplicate,

    // A tela mostrou um dado que já mudou (marco já promovido, análise substituída por reanálise): recarregar
    Outdated,

    // Outra operação gravou a linha entre a leitura e a gravação (token de concorrência xmin): recarregar e tentar de novo
    ConcurrentChange,
}
