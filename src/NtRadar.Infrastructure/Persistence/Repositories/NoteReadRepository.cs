using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Features.Categories;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Infrastructure.Persistence.Repositories;

// Lado de leitura das telas (T-407): tudo sem rastreamento (AsNoTracking ou projeção), nada daqui é gravado.
// Busca: filtro, ordenação e paginação no banco, sobre uma projeção "NT + versão mais recente" (JOIN da versão
// restrito por uma subconsulta correlacionada; impacto, acompanhamento e contagem de versões também são subconsultas
// por linha, cobertas pelos índices de technical_note_id/note_version_id). Versão mais recente = maior PublishedOn e, no empate, maior
// Version pela collation do banco, com a versão nula como a mais antiga (o MilestoneTimeline compara ordinal; só diverge
// em empate de data com versões exóticas). Texto: lower(número/título) contém o texto já em minúsculas; não ignora acentos (sem unaccent).
// Marcos: o banco entrega versões e marcos e a Application aplica o MilestoneTimeline
public sealed class NoteReadRepository(NtRadarDbContext context) : INoteReadRepository
{
    public async Task<NoteCounts> CountAsync(CancellationToken cancellationToken = default)
    {
        int monitoredNotes = await context.TechnicalNotes.CountAsync(cancellationToken);
        int completedAnalyses = await context.NoteVersions.CountAsync(version => version.AnalysisStatus == AnalysisStatus.Completed, cancellationToken);
        int categoriesCovered = await context.TechnicalNotes.Select(note => note.CategoryId).Distinct().CountAsync(cancellationToken);
        int totalCategories = await context.Categories.CountAsync(cancellationToken);

        return new NoteCounts(monitoredNotes, completedAnalyses, categoriesCovered, totalCategories);
    }

    public async Task<NoteSearchPage> SearchAsync(NoteSearchCriteria criteria, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        int total = await BuildFilteredQuery(criteria).CountAsync(cancellationToken);
        List<NoteRowProjection> rows = await BuildPageQuery(criteria).ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return new NoteSearchPage([], total);
        }

        // Conteúdo (JSONB) só da análise vigente (maior GeneratedAt) das versões da página; o desempate de datas iguais fica abaixo
        List<Guid> versionIds = [.. rows.Select(row => row.LatestVersionId)];
        var analyses = await context.Analyses
            .AsNoTracking()
            .Where(analysis => versionIds.Contains(analysis.NoteVersionId)
                && !context.Analyses.Any(newer => newer.NoteVersionId == analysis.NoteVersionId && newer.GeneratedAt > analysis.GeneratedAt))
            .Select(analysis => new { analysis.NoteVersionId, analysis.GeneratedAt, analysis.Content })
            .ToListAsync(cancellationToken);
        Dictionary<Guid, string> contentByVersion = analyses
            .GroupBy(analysis => analysis.NoteVersionId)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(analysis => analysis.GeneratedAt).First().Content);

        return new NoteSearchPage(
            [
                .. rows.Select(row => new NoteListRow(
                    row.TechnicalNoteId,
                    row.Number,
                    row.Title,
                    row.CategoryId,
                    row.CategoryCode,
                    row.CategoryName,
                    row.LatestVersionId,
                    row.LatestVersion,
                    row.PublishedOn,
                    row.AnalysisStatus,
                    row.RequiresMilestoneReview,
                    row.Impact,
                    contentByVersion.GetValueOrDefault(row.LatestVersionId),
                    row.TrackingStatus,
                    row.VersionCount)),
            ],
            total);
    }

    public async Task<IReadOnlyList<NoteMilestoneSource>> ListMilestoneSourcesAsync(
        IReadOnlyCollection<string>? categoryCodes,
        IReadOnlyCollection<Guid>? noteIds,
        CancellationToken cancellationToken = default)
    {
        IQueryable<TechnicalNote> notes = context.TechnicalNotes.AsNoTracking();

        if (categoryCodes is { Count: > 0 })
        {
            List<string> codes = [.. categoryCodes];
            notes = notes.Where(note => context.Categories.Any(category => category.Id == note.CategoryId && codes.Contains(category.Code)));
        }

        if (noteIds is { Count: > 0 })
        {
            List<Guid> ids = [.. noteIds];
            notes = notes.Where(note => ids.Contains(note.Id));
        }

        var headers = await (
                from note in notes
                join category in context.Categories.AsNoTracking() on note.CategoryId equals category.Id
                select new { note.Id, note.Number, note.Title, CategoryId = category.Id, category.Code, category.Name })
            .ToListAsync(cancellationToken);

        if (headers.Count == 0)
        {
            return [];
        }

        // Subconsultas sobre o mesmo filtro (sem lista enorme de Ids quando não há filtro)
        List<NoteVersion> versions = await context.NoteVersions
            .AsNoTracking()
            .Where(version => notes.Any(note => note.Id == version.TechnicalNoteId))
            .ToListAsync(cancellationToken);

        // Só os marcos das versões já carregadas: uma versão inserida entre as duas consultas não derruba a leitura
        List<Guid> versionIds = [.. versions.Select(version => version.Id)];
        List<Milestone> milestones = MilestonesOfVersions(
            versions,
            await context.Milestones.AsNoTracking().Where(milestone => versionIds.Contains(milestone.NoteVersionId)).ToListAsync(cancellationToken));

        ILookup<Guid, NoteVersion> versionsByNote = versions.ToLookup(version => version.TechnicalNoteId);
        Dictionary<Guid, Guid> noteByVersion = versions.ToDictionary(version => version.Id, version => version.TechnicalNoteId);
        ILookup<Guid, Milestone> milestonesByNote = milestones.ToLookup(milestone => noteByVersion[milestone.NoteVersionId]);

        return
        [
            .. headers.Select(header => new NoteMilestoneSource(
                header.Id,
                header.Number,
                header.Title,
                new CategoryDto(header.CategoryId, header.Code, header.Name),
                [.. versionsByNote[header.Id]],
                [.. milestonesByNote[header.Id]])),
        ];
    }

    public async Task<NoteDetailData?> GetDetailAsync(Guid technicalNoteId, CancellationToken cancellationToken = default)
    {
        TechnicalNote? note = await context.TechnicalNotes.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == technicalNoteId, cancellationToken);
        if (note is null)
        {
            return null;
        }

        Category category = await context.Categories.AsNoTracking().SingleAsync(candidate => candidate.Id == note.CategoryId, cancellationToken);

        List<NoteVersion> versions = await context.NoteVersions
            .AsNoTracking()
            .Where(version => version.TechnicalNoteId == technicalNoteId)
            .ToListAsync(cancellationToken);

        // Só os marcos das versões já carregadas (ver ListMilestoneSourcesAsync)
        List<Guid> versionIds = [.. versions.Select(version => version.Id)];
        List<Milestone> milestones = MilestonesOfVersions(
            versions,
            await context.Milestones.AsNoTracking().Where(milestone => versionIds.Contains(milestone.NoteVersionId)).ToListAsync(cancellationToken));

        // F-002: outras NTs com alguma versão de mesmo PDF (NT conjunta publicada em mais de um portal)
        List<string> hashes = [.. versions.Where(version => version.PdfSha256 != null).Select(version => version.PdfSha256!).Distinct()];
        List<RelatedNoteDto> related = hashes.Count == 0
            ? []
            : (await (
                    from version in context.NoteVersions.AsNoTracking()
                    join other in context.TechnicalNotes.AsNoTracking() on version.TechnicalNoteId equals other.Id
                    join otherCategory in context.Categories.AsNoTracking() on other.CategoryId equals otherCategory.Id
                    where version.PdfSha256 != null && hashes.Contains(version.PdfSha256) && other.Id != technicalNoteId
                    select new { other.Id, other.Number, otherCategory })
                .ToListAsync(cancellationToken))
                .DistinctBy(item => item.Id)
                .OrderBy(item => item.otherCategory.Code, StringComparer.Ordinal)
                .Select(item => new RelatedNoteDto(item.Id, item.Number, CategoryDto.From(item.otherCategory)))
                .ToList();

        return new NoteDetailData(note, CategoryDto.From(category), versions, milestones) { RelatedNotes = related };
    }

    public Task<Analysis?> GetLatestAnalysisAsync(Guid noteVersionId, CancellationToken cancellationToken = default)
    {
        return context.Analyses
            .AsNoTracking()
            .Where(analysis => analysis.NoteVersionId == noteVersionId)
            .OrderByDescending(analysis => analysis.GeneratedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<TrackingData?> GetTrackingAsync(Guid userId, Guid technicalNoteId, CancellationToken cancellationToken = default)
    {
        Tracking? tracking = await context.Trackings
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.UserId == userId && candidate.TechnicalNoteId == technicalNoteId, cancellationToken);

        if (tracking is null)
        {
            return null;
        }

        List<Annotation> annotations = await context.Annotations
            .AsNoTracking()
            .Where(annotation => annotation.TrackingId == tracking.Id)
            .OrderByDescending(annotation => annotation.CreatedAt)
            .ToListAsync(cancellationToken);

        return new TrackingData(tracking, annotations);
    }

    public async Task<IReadOnlyList<string>> ListPreferredCategoryCodesAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await (
                from preference in context.UserCategories.AsNoTracking()
                join category in context.Categories.AsNoTracking() on preference.CategoryId equals category.Id
                where preference.UserId == userId
                orderby category.Code
                select category.Code)
            .ToListAsync(cancellationToken);
    }

    // Descarta marcos de versões fora do conjunto carregado (defesa contra inserção concorrente entre as consultas)
    internal static List<Milestone> MilestonesOfVersions(IEnumerable<NoteVersion> versions, IEnumerable<Milestone> milestones)
    {
        HashSet<Guid> versionIds = [.. versions.Select(version => version.Id)];
        return [.. milestones.Where(milestone => versionIds.Contains(milestone.NoteVersionId))];
    }

    // NT + versão mais recente, com os filtros aplicados (sem ordenação nem página): base da contagem e da página.
    // NTs sem versão ficam de fora
    internal IQueryable<NoteRowProjection> BuildFilteredQuery(NoteSearchCriteria criteria)
    {
        Guid? userId = criteria.UserId;

        // A versão entra por JOIN (uma vez por linha) e o WHERE a restringe à mais recente da NT; o INNER JOIN deixa de
        // fora as NTs sem versão
        IQueryable<NoteRowProjection> query =
            from note in context.TechnicalNotes.AsNoTracking()
            join category in context.Categories.AsNoTracking() on note.CategoryId equals category.Id
            join latest in context.NoteVersions.AsNoTracking() on note.Id equals latest.TechnicalNoteId
            where latest.Id == context.NoteVersions
                .Where(version => version.TechnicalNoteId == note.Id)
                .OrderByDescending(version => version.PublishedOn)
                .ThenByDescending(version => version.Version != null)
                .ThenByDescending(version => version.Version)
                .Select(version => version.Id)
                .FirstOrDefault()
            select new NoteRowProjection
            {
                TechnicalNoteId = note.Id,
                Number = note.Number,
                Title = note.Title,
                CategoryId = category.Id,
                CategoryCode = category.Code,
                CategoryName = category.Name,
                LatestVersionId = latest.Id,
                LatestVersion = latest.Version,
                PublishedOn = latest.PublishedOn,
                AnalysisStatus = latest.AnalysisStatus,
                RequiresMilestoneReview = latest.RequiresMilestoneReview,
                Impact = context.Analyses
                    .Where(analysis => analysis.NoteVersionId == latest.Id)
                    .OrderByDescending(analysis => analysis.GeneratedAt)
                    .Select(analysis => (ImpactLevel?)analysis.Impact)
                    .FirstOrDefault(),
                TrackingStatus = context.Trackings
                    .Where(tracking => tracking.UserId == userId && tracking.TechnicalNoteId == note.Id)
                    .Select(tracking => (TrackingStatus?)tracking.Status)
                    .FirstOrDefault(),
                VersionCount = context.NoteVersions.Count(version => version.TechnicalNoteId == note.Id),
            };

        if (criteria.Text is { } text)
        {
            query = query.Where(row => row.Number.ToLower().Contains(text) || row.Title.ToLower().Contains(text));
        }

        if (criteria.CategoryCodes.Count > 0)
        {
            List<string> codes = [.. criteria.CategoryCodes];
            query = query.Where(row => codes.Contains(row.CategoryCode));
        }

        if (criteria.Impact is { } impact)
        {
            query = query.Where(row => row.Impact == impact);
        }

        if (criteria.AnalysisStatus is { } status)
        {
            query = query.Where(row => row.AnalysisStatus == status);
        }

        // Sem acompanhamento a NT conta como "não iniciada" para o usuário
        if (userId is not null && criteria.TrackingStatus is { } trackingStatus)
        {
            query = query.Where(row => (row.TrackingStatus ?? TrackingStatus.NotStarted) == trackingStatus);
        }

        return query;
    }

    // Página ordenada; o Id no fim deixa a ordem estável entre páginas
    internal IQueryable<NoteRowProjection> BuildPageQuery(NoteSearchCriteria criteria)
    {
        IQueryable<NoteRowProjection> filtered = BuildFilteredQuery(criteria);

        IOrderedQueryable<NoteRowProjection> ordered = criteria.Order == TechnicalNoteOrder.Number
            ? filtered.OrderBy(row => row.Number).ThenBy(row => row.TechnicalNoteId)
            : filtered.OrderByDescending(row => row.PublishedOn).ThenBy(row => row.Number).ThenBy(row => row.TechnicalNoteId);

        return ordered.Skip(criteria.Skip).Take(criteria.Take);
    }

    // Projeção da busca (classe com setters: o EF compõe filtros e ordenação sobre ela)
    internal sealed class NoteRowProjection
    {
        public Guid TechnicalNoteId { get; init; }

        public string Number { get; init; } = string.Empty;

        public string Title { get; init; } = string.Empty;

        public Guid CategoryId { get; init; }

        public string CategoryCode { get; init; } = string.Empty;

        public string CategoryName { get; init; } = string.Empty;

        public Guid LatestVersionId { get; init; }

        public string? LatestVersion { get; init; }

        public DateOnly PublishedOn { get; init; }

        public AnalysisStatus AnalysisStatus { get; init; }

        public bool RequiresMilestoneReview { get; init; }

        public ImpactLevel? Impact { get; init; }

        public TrackingStatus? TrackingStatus { get; init; }

        public int VersionCount { get; init; }
    }
}
