namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Cartões de data do Detalhe, um por tipo de marco, a partir dos marcos vigentes: o próximo (de hoje em diante) ou,
// se todos já passaram, o mais recente; null quando a NT não tem marco vigente daquele tipo
public sealed record KeyDatesDto(MilestoneDetailDto? Homologation, MilestoneDetailDto? Production, MilestoneDetailDto? Mandatory);
