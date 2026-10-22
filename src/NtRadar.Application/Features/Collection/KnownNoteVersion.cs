namespace NtRadar.Application.Features.Collection;

// Retrato de uma versão de NT já gravada, usado pelo detector de versões novas (T-204)
// A T-205 carrega estes registros do banco; Version nula é um valor de versão válido
// Sha256 é nulo quando a versão foi gravada sem o hash do PDF
public sealed record KnownNoteVersion(
    string CategoryCode,
    string Number,
    string? Version,
    string? Sha256);
