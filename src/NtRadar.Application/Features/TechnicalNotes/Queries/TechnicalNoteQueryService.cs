using System.Text.Json;
using NtRadar.Application.Common;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.Categories;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;
using NtRadar.Domain.Services;
using AnalysisEntity = NtRadar.Domain.Entities.Analysis;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Consultas das telas Notas Técnicas (T-403) e Detalhe (T-404), só leitura (T-407).
// Filtro, ordenação e paginação da busca rodam no banco (INoteReadRepository); a regra dos marcos vigentes
// (MilestoneTimeline) e a leitura do conteúdo da análise (JSONB) rodam aqui, só para as NTs da página.
// "Hoje" é a data em Brasília (BrazilCalendar), do TimeProvider
public sealed class TechnicalNoteQueryService(INoteReadRepository notes, TimeProvider timeProvider) : ITechnicalNoteQueryService
{
    public async Task<PagedResult<TechnicalNoteListItemDto>> SearchTechnicalNotesAsync(TechnicalNoteSearchQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        int page = Math.Clamp(query.Page, 1, TechnicalNoteSearchQuery.MaxPage);
        int pageSize = Math.Clamp(query.PageSize, 1, TechnicalNoteSearchQuery.MaxPageSize);

        NoteSearchCriteria criteria = new(
            NormalizeText(query.Text),
            NormalizeCategoryCodes(query.CategoryCodes),
            query.Impact,
            query.AnalysisStatus,
            query.UserId is null ? null : query.TrackingStatus,
            query.UserId,
            query.Order,
            (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue),
            pageSize);

        NoteSearchPage result = await notes.SearchAsync(criteria, cancellationToken);
        IReadOnlyList<TechnicalNoteListItemDto> items = await ToListItemsAsync(result.Rows, query.UserId, cancellationToken);

        return new PagedResult<TechnicalNoteListItemDto>(items, page, pageSize, result.TotalCount);
    }

    public async Task<TechnicalNoteDetailDto?> GetTechnicalNoteDetailAsync(
        Guid technicalNoteId,
        Guid? versionId = null,
        Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        NoteDetailData? data = await notes.GetDetailAsync(technicalNoteId, cancellationToken);
        if (data is null || data.Versions.Count == 0)
        {
            return null;
        }

        List<NoteVersion> versions = [.. EffectiveMilestones.NewestFirst(data.Versions)];
        NoteVersion latest = versions[0];
        NoteVersion? selected = versionId is null ? latest : versions.FirstOrDefault(version => version.Id == versionId);
        if (selected is null)
        {
            return null;
        }

        DateOnly today = BrazilCalendar.Today(timeProvider);
        Dictionary<Guid, string?> versionLabels = versions.ToDictionary(version => version.Id, version => version.Version);

        IReadOnlyList<Milestone> effective = MilestoneTimeline.Effective(data.Versions, data.Milestones);
        HashSet<Guid> effectiveIds = [.. effective.Select(milestone => milestone.Id)];

        MilestoneDetailDto ToDetail(Milestone milestone) => new(
            milestone.Id,
            milestone.NoteVersionId,
            versionLabels.GetValueOrDefault(milestone.NoteVersionId),
            milestone.Date,
            milestone.Type,
            milestone.Description,
            milestone.SourceExcerpt,
            milestone.SourcePage,
            milestone.IsManuallyCorrected,
            effectiveIds.Contains(milestone.Id),
            BrazilCalendar.DaysUntil(milestone.Date, today));

        List<MilestoneDetailDto> effectiveDtos = [.. effective.Select(ToDetail)];
        List<MilestoneDetailDto> selectedMilestones =
        [
            .. data.Milestones
                .Where(milestone => milestone.NoteVersionId == selected.Id)
                .OrderBy(milestone => milestone.Date)
                .ThenBy(milestone => milestone.Type)
                .Select(ToDetail),
        ];

        SelectedNoteVersionDto selectedDto = new(
            selected.Id,
            selected.Version,
            selected.PublishedOn,
            selected.PdfUrl,
            selected.PdfSha256,
            selected.AnalysisStatus,
            selected.AnalysisAttempts,
            selected.NeedsReanalysis,
            selected.RequiresMilestoneReview,
            selected.Id == latest.Id,
            selectedMilestones);

        AnalysisEntity? analysis = await notes.GetLatestAnalysisAsync(selected.Id, cancellationToken);
        PersonalTrackingDto? tracking = userId is { } user ? await GetTrackingAsync(user, technicalNoteId, cancellationToken) : null;

        return new TechnicalNoteDetailDto(
            data.Note.Id,
            data.Note.Number,
            data.Note.Title,
            data.Category,
            [.. versions.Select(version => new NoteVersionSummaryDto(version.Id, version.Version, version.PublishedOn, version.AnalysisStatus, version.Id == latest.Id))],
            selectedDto,
            analysis is null ? null : new NoteAnalysisDto(analysis.Id, analysis.AiModel, analysis.GeneratedAt, analysis.Impact, TryReadContent(analysis.Content)),
            effectiveDtos,
            new KeyDatesDto(
                KeyDate(effectiveDtos, MilestoneType.Homologation),
                KeyDate(effectiveDtos, MilestoneType.Production),
                KeyDate(effectiveDtos, MilestoneType.Mandatory)),
            tracking,
            today)
        {
            AlsoPublishedIn = data.RelatedNotes,
        };
    }

    private async Task<IReadOnlyList<TechnicalNoteListItemDto>> ToListItemsAsync(IReadOnlyList<NoteListRow> rows, Guid? userId, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        DateOnly today = BrazilCalendar.Today(timeProvider);
        IReadOnlyList<NoteMilestoneSource> sources = await notes.ListMilestoneSourcesAsync(
            null,
            [.. rows.Select(row => row.TechnicalNoteId)],
            cancellationToken);

        // Próximo marco vigente de cada NT da página (de hoje em diante)
        Dictionary<Guid, NextMilestoneDto> nextByNote = EffectiveMilestones.Of(sources)
            .Where(pair => pair.Milestone.Date >= today)
            .GroupBy(pair => pair.Source.TechnicalNoteId)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    Milestone next = group.Select(pair => pair.Milestone).OrderBy(milestone => milestone.Date).ThenBy(milestone => milestone.Type).First();
                    return new NextMilestoneDto(next.Date, next.Type, next.Description, BrazilCalendar.DaysUntil(next.Date, today));
                });

        return
        [
            .. rows.Select(row =>
            {
                NoteAnalysisContent? content = row.AnalysisContent is null ? null : TryReadContent(row.AnalysisContent);

                return new TechnicalNoteListItemDto(
                    row.TechnicalNoteId,
                    row.Number,
                    row.Title,
                    new CategoryDto(row.CategoryId, row.CategoryCode, row.CategoryName),
                    row.LatestVersionId,
                    row.LatestVersion,
                    row.PublishedOn,
                    row.AnalysisStatus,
                    row.RequiresMilestoneReview,
                    row.Impact,
                    string.IsNullOrWhiteSpace(content?.Headline) ? null : content.Headline,
                    TextSnippet.Truncate(content?.Summary),
                    nextByNote.GetValueOrDefault(row.TechnicalNoteId),
                    // Com usuário, a NT sem acompanhamento conta como "não iniciada"; sem usuário não há status
                    row.TrackingStatus ?? (userId is null ? null : TrackingStatus.NotStarted),
                    row.VersionCount);
            }),
        ];
    }

    private async Task<PersonalTrackingDto> GetTrackingAsync(Guid userId, Guid technicalNoteId, CancellationToken cancellationToken)
    {
        TrackingData? data = await notes.GetTrackingAsync(userId, technicalNoteId, cancellationToken);
        if (data is null)
        {
            return new PersonalTrackingDto(TrackingStatus.NotStarted, false, []);
        }

        return new PersonalTrackingDto(
            data.Tracking.Status,
            true,
            [
                .. data.Annotations
                    .OrderByDescending(annotation => annotation.CreatedAt)
                    .Select(annotation => new AnnotationDto(annotation.Id, annotation.Text, annotation.CreatedAt)),
            ]);
    }

    // Cartão de data: o próximo marco do tipo (de hoje em diante) ou, se todos passaram, o mais recente
    private static MilestoneDetailDto? KeyDate(IReadOnlyList<MilestoneDetailDto> effective, MilestoneType type)
    {
        List<MilestoneDetailDto> ofType = [.. effective.Where(milestone => milestone.Type == type)];

        return ofType.Where(milestone => milestone.DaysUntil >= 0).OrderBy(milestone => milestone.Date).FirstOrDefault()
            ?? ofType.OrderByDescending(milestone => milestone.Date).FirstOrDefault();
    }

    // Conteúdo gravado ilegível (formato antigo ou corrompido) não derruba a tela: a análise aparece sem conteúdo
    private static NoteAnalysisContent? TryReadContent(string json)
    {
        try
        {
            return NoteAnalysisContentJson.Deserialize(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Sem espaços nas pontas, em minúsculas (o repositório compara com lower() no banco) e com tamanho limitado
    private static string? NormalizeText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        string trimmed = text.Trim();
        if (trimmed.Length > TechnicalNoteSearchQuery.MaxTextLength)
        {
            trimmed = trimmed[..TechnicalNoteSearchQuery.MaxTextLength].TrimEnd();
        }

        return trimmed.ToLowerInvariant();
    }

    internal static IReadOnlyList<string> NormalizeCategoryCodes(IReadOnlyCollection<string>? codes)
    {
        if (codes is null)
        {
            return [];
        }

        return
        [
            .. codes
                .Where(code => !string.IsNullOrWhiteSpace(code))
                .Select(code => code.Trim().ToUpperInvariant())
                .Distinct(StringComparer.Ordinal),
        ];
    }
}
