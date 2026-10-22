using System.Text.Json.Serialization;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Features.Analysis;

// Marco devolvido pela IA que não virou Milestone (review da T-303): fica no conteúdo gravado da análise
// (unverifiedMilestones), com o motivo, para revisão humana; nunca entra no Cronograma sozinho.
// T-304: a pessoa pode promovê-lo a Milestone (AnalysisReviewService); o item continua na lista, com o Id do marco
// criado em PromotedMilestoneId, para o histórico mostrar o que a IA disse e o que foi confirmado
public sealed record UnverifiedMilestone(DateOnly Date, MilestoneType Type, string Description, string SourceExcerpt, string Reason)
{
    // Nulo enquanto não promovido; omitido no JSON nesse caso (conteúdos gravados antes da T-304 não têm a chave)
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? PromotedMilestoneId { get; init; }
}
