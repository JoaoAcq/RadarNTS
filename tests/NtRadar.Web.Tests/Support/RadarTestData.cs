using NtRadar.Application.Features.Categories;
using NtRadar.Application.Features.Radar;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Features.Timeline;
using NtRadar.Domain.Enums;

namespace NtRadar.Web.Tests.Support;

// Dados fictícios e genéricos para os testes das telas (sem banco)
public static class RadarTestData
{
    public static readonly CategoryDto CteCategory = new(Guid.Parse("00000000-0000-0000-0000-0000000000c1"), "CTE", "CT-e");

    public static readonly CategoryDto NfeCategory = new(Guid.Parse("00000000-0000-0000-0000-0000000000c2"), "NFE", "NF-e/NFC-e");

    public static TechnicalNoteListItemDto Note(
        string number = "2026.004",
        string? version = "1.00",
        AnalysisStatus status = AnalysisStatus.Completed,
        ImpactLevel? impact = ImpactLevel.High,
        string? summary = "Resumo curto da nota técnica.",
        bool requiresReview = false,
        NextMilestoneDto? next = null,
        CategoryDto? category = null,
        Guid? id = null) =>
        new(
            id ?? Guid.NewGuid(),
            number,
            $"Título da NT {number}",
            category ?? CteCategory,
            Guid.NewGuid(),
            version,
            new DateOnly(2026, 10, 1),
            status,
            requiresReview,
            impact,
            summary is null ? null : "Destaque",
            summary,
            next,
            null,
            1);

    public static TimelineItemDto Milestone(
        DateOnly date,
        int daysUntil,
        MilestoneType type = MilestoneType.Homologation,
        string number = "2026.004",
        Guid? noteId = null) =>
        new(
            Guid.NewGuid(),
            date,
            type,
            $"Descrição do marco da NT {number}",
            false,
            daysUntil,
            noteId ?? Guid.NewGuid(),
            number,
            $"Título da NT {number}",
            CteCategory,
            Guid.NewGuid(),
            "1.00");

    public static RadarSummaryDto Summary(
        IReadOnlyList<TechnicalNoteListItemDto>? recent = null,
        IReadOnlyList<TimelineItemDto>? upcoming = null,
        RadarKpisDto? kpis = null) =>
        new(
            kpis ?? new RadarKpisDto(462, 96, 9, 3, 4),
            recent ?? [],
            upcoming ?? [],
            new DateOnly(2026, 10, 8));
}
