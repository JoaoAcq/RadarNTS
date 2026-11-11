using System.Reflection;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.Collection;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Tests.Fakes;

// Fake em memória de todos os contratos de persistência da T-104
// Como no EF, Add/Remove só ficam pendentes até SaveChangesAsync; consultas enxergam apenas o que já foi gravado
// SaveFailures simula falhas de gravação como o UnitOfWork real: descarta o que estava pendente e "desanexa" as
// versões e marcos carregados (GetByIdAsync/ListStuckAnalysisAsync), devolvendo-os ao estado gravado. Como o fake
// devolve sempre a mesma instância, a próxima leitura enxerga o estado do banco, como faria o EF depois do Clear
internal sealed class InMemoryStore :
    ICategoryRepository,
    ITechnicalNoteRepository,
    INoteVersionRepository,
    IMilestoneRepository,
    IAnalysisRepository,
    ITrackingRepository,
    IUserCategoryRepository,
    IUnitOfWork
{
    private readonly List<object> _pending = [];
    private readonly List<Milestone> _pendingRemovals = [];
    private readonly List<Annotation> _pendingAnnotationRemovals = [];
    private readonly List<UserCategory> _pendingUserCategoryRemovals = [];
    private readonly Dictionary<object, Dictionary<PropertyInfo, object?>> _loaded = new(ReferenceEqualityComparer.Instance);
    private int _saveAttempts;

    // Falha da próxima consulta de marcos (ListByVersionsAsync) ou de versão (GetByIdAsync), para simular o banco fora do ar
    public Exception? MilestoneQueryFailure { get; set; }

    public Exception? VersionLookupFailure { get; set; }

    public List<Category> Categories { get; } = [];

    public List<TechnicalNote> Notes { get; } = [];

    public List<NoteVersion> Versions { get; } = [];

    public List<Milestone> Milestones { get; } = [];

    public List<Analysis> Analyses { get; } = [];

    public List<Tracking> Trackings { get; } = [];

    public List<Annotation> Annotations { get; } = [];

    public List<UserCategory> UserCategories { get; } = [];

    // Ação executada no início da N-ésima tentativa de gravação (1 = primeira): simula outra sessão gravando no meio
    public Dictionary<int, Action> ConcurrentWritesAt { get; } = [];

    public int SaveCount { get; private set; }

    public Queue<Exception> SaveFailures { get; } = new();

    // Falha na N-ésima tentativa de gravação (1 = primeira), para simular a queda numa gravação específica
    public Dictionary<int, Exception> SaveFailuresAt { get; } = [];

    // Semeia direto como gravado (sem passar pelo SaveChanges)
    public Category SeedCategory(string code = "NFE", string name = "NF-e/NFC-e")
    {
        Category category = Category.Create(code, name);
        Categories.Add(category);
        return category;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        _saveAttempts++;
        if (ConcurrentWritesAt.Remove(_saveAttempts, out Action? concurrentWrite))
        {
            concurrentWrite();
        }

        if (SaveFailures.TryDequeue(out Exception? failure) || SaveFailuresAt.Remove(_saveAttempts, out failure))
        {
            _pending.Clear();
            _pendingRemovals.Clear();
            _pendingAnnotationRemovals.Clear();
            _pendingUserCategoryRemovals.Clear();
            foreach ((object entity, Dictionary<PropertyInfo, object?> saved) in _loaded)
            {
                foreach ((PropertyInfo property, object? value) in saved)
                {
                    property.SetValue(entity, value);
                }
            }

            _loaded.Clear();
            throw failure;
        }

        foreach (object entity in _loaded.Keys.ToList())
        {
            _loaded[entity] = Snapshot(entity);
        }

        foreach (object entity in _pending)
        {
            switch (entity)
            {
                case Category category: Categories.Add(category); break;
                case TechnicalNote note: Notes.Add(note); break;
                case NoteVersion version: Versions.Add(version); break;
                case Milestone milestone: Milestones.Add(milestone); break;
                case Analysis analysis: Analyses.Add(analysis); break;
                case Tracking tracking: Trackings.Add(tracking); break;
                case Annotation annotation: Annotations.Add(annotation); break;
                case UserCategory userCategory: UserCategories.Add(userCategory); break;
            }
        }

        foreach (Milestone removed in _pendingRemovals)
        {
            Milestones.Remove(removed);
        }

        foreach (UserCategory removed in _pendingUserCategoryRemovals)
        {
            UserCategories.Remove(removed);
        }

        foreach (Annotation removed in _pendingAnnotationRemovals)
        {
            Annotations.Remove(removed);
        }

        _pending.Clear();
        _pendingRemovals.Clear();
        _pendingAnnotationRemovals.Clear();
        _pendingUserCategoryRemovals.Clear();
        SaveCount++;
        return Task.CompletedTask;
    }

    // Entidade carregada para alteração: guarda o estado gravado para restaurá-lo se a gravação falhar
    private T? Load<T>(T? entity)
        where T : class
    {
        if (entity is not null && !_loaded.ContainsKey(entity))
        {
            _loaded[entity] = Snapshot(entity);
        }

        return entity;
    }

    private static Dictionary<PropertyInfo, object?> Snapshot(object entity)
    {
        return entity.GetType()
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(property => property.SetMethod is not null)
            .ToDictionary(property => property, property => property.GetValue(entity));
    }

    Task<Category?> ICategoryRepository.GetByCodeAsync(string code, CancellationToken cancellationToken)
    {
        return Task.FromResult(Categories.SingleOrDefault(category => category.Code == code));
    }

    Task<IReadOnlyList<Category>> ICategoryRepository.ListAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<Category>>(Categories.OrderBy(category => category.Name).ToList());
    }

    void ICategoryRepository.Add(Category category) => _pending.Add(category);

    Task<TechnicalNote?> ITechnicalNoteRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return Task.FromResult(Notes.SingleOrDefault(note => note.Id == id));
    }

    Task<bool> ITechnicalNoteRepository.NumberExistsAsync(Guid categoryId, string number, CancellationToken cancellationToken)
    {
        return Task.FromResult(Notes.Any(note =>
            note.CategoryId == categoryId && string.Equals(note.Number, number, StringComparison.OrdinalIgnoreCase)));
    }

    void ITechnicalNoteRepository.Add(TechnicalNote note) => _pending.Add(note);

    Task<NoteVersion?> INoteVersionRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        if (VersionLookupFailure is { } failure)
        {
            VersionLookupFailure = null;
            throw failure;
        }

        return Task.FromResult(Load(Versions.SingleOrDefault(version => version.Id == id)));
    }

    Task<IReadOnlyList<NoteVersion>> INoteVersionRepository.ListByNoteAsync(Guid technicalNoteId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<NoteVersion>>(Versions.Where(version => version.TechnicalNoteId == technicalNoteId).ToList());
    }

    void INoteVersionRepository.Add(NoteVersion version) => _pending.Add(version);

    Task<IReadOnlyList<KnownNoteVersion>> INoteVersionRepository.ListKnownAsync(IReadOnlyCollection<string> categoryCodes, CancellationToken cancellationToken)
    {
        List<KnownNoteVersion> known =
        [
            .. from version in Versions
               join note in Notes on version.TechnicalNoteId equals note.Id
               join category in Categories on note.CategoryId equals category.Id
               where categoryCodes.Contains(category.Code)
               select new KnownNoteVersion(
                   category.Code,
                   note.Number,
                   version.Version,
                   version.PdfSha256,
                   version.PdfUrl,
                   version.PublishedOn,
                   note.Id,
                   version.Id),
        ];

        return Task.FromResult<IReadOnlyList<KnownNoteVersion>>(known);
    }

    Task<KnownNoteVersion?> INoteVersionRepository.FindByHashAsync(string categoryCode, string sha256, CancellationToken cancellationToken)
    {
        KnownNoteVersion? found = (
                from version in Versions
                join note in Notes on version.TechnicalNoteId equals note.Id
                join category in Categories on note.CategoryId equals category.Id
                where category.Code == categoryCode && version.PdfSha256 == sha256
                orderby version.PublishedOn, version.Id
                select new KnownNoteVersion(
                    category.Code,
                    note.Number,
                    version.Version,
                    version.PdfSha256,
                    version.PdfUrl,
                    version.PublishedOn,
                    note.Id,
                    version.Id))
            .FirstOrDefault();

        return Task.FromResult(found);
    }

    Task<Milestone?> IMilestoneRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return Task.FromResult(Load(Milestones.SingleOrDefault(milestone => milestone.Id == id)));
    }

    Task<IReadOnlyList<Milestone>> IMilestoneRepository.ListByVersionsAsync(IReadOnlyCollection<Guid> noteVersionIds, CancellationToken cancellationToken)
    {
        if (MilestoneQueryFailure is { } failure)
        {
            MilestoneQueryFailure = null;
            throw failure;
        }

        return Task.FromResult<IReadOnlyList<Milestone>>(Milestones.Where(milestone => noteVersionIds.Contains(milestone.NoteVersionId)).ToList());
    }

    // Caminho de alteração (T-305): "rastreia" os marcos, como o EF, para o Remove poder apagá-los
    Task<IReadOnlyList<Milestone>> IMilestoneRepository.ListByVersionsForUpdateAsync(IReadOnlyCollection<Guid> noteVersionIds, CancellationToken cancellationToken)
    {
        if (MilestoneQueryFailure is { } failure)
        {
            MilestoneQueryFailure = null;
            throw failure;
        }

        return Task.FromResult<IReadOnlyList<Milestone>>(Milestones
            .Where(milestone => noteVersionIds.Contains(milestone.NoteVersionId))
            .Select(milestone => Load(milestone)!)
            .ToList());
    }

    void IMilestoneRepository.Add(Milestone milestone) => _pending.Add(milestone);

    // Como o MilestoneRepository (T-305): só apaga marco carregado pelo caminho rastreado (GetByIdAsync ou
    // ListByVersionsForUpdateAsync); o lido por ListByVersionsAsync não tem o token xmin e daria conflito falso no banco
    void IMilestoneRepository.Remove(Milestone milestone)
    {
        if (!_loaded.ContainsKey(milestone))
        {
            throw new InvalidOperationException("Marco não rastreado: carregue-o por GetByIdAsync ou ListByVersionsForUpdateAsync antes de removê-lo.");
        }

        _pendingRemovals.Add(milestone);
    }

    void IAnalysisRepository.Add(Analysis analysis) => _pending.Add(analysis);

    Task<Analysis?> IAnalysisRepository.GetLatestByVersionAsync(Guid noteVersionId, CancellationToken cancellationToken)
    {
        return Task.FromResult(Load(Analyses
            .Where(analysis => analysis.NoteVersionId == noteVersionId)
            .OrderByDescending(analysis => analysis.GeneratedAt)
            .FirstOrDefault()));
    }

    Task<Analysis?> IAnalysisRepository.FindLatestForSamePdfAsync(string pdfSha256, Guid excludingNoteVersionId, CancellationToken cancellationToken)
    {
        return Task.FromResult(
            (from analysis in Analyses
             join version in Versions on analysis.NoteVersionId equals version.Id
             where version.PdfSha256 == pdfSha256 && version.Id != excludingNoteVersionId && version.AnalysisStatus == AnalysisStatus.Completed
             orderby analysis.GeneratedAt descending
             select analysis).FirstOrDefault());
    }

    Task<IReadOnlyList<PendingAnalysis>> INoteVersionRepository.ListPendingAnalysisAsync(int limit, CancellationToken cancellationToken)
    {
        List<PendingAnalysis> pending =
        [
            .. (from version in Versions
                join note in Notes on version.TechnicalNoteId equals note.Id
                join category in Categories on note.CategoryId equals category.Id
                where version.AnalysisStatus == AnalysisStatus.Pending
                orderby version.AnalysisAttempts, version.PublishedOn descending, version.Id
                select new PendingAnalysis(version.Id, category.Code, note.Number, note.Title, version.Version, version.PdfUrl))
               .Take(limit),
        ];

        return Task.FromResult<IReadOnlyList<PendingAnalysis>>(pending);
    }

    Task<IReadOnlyList<NoteVersion>> INoteVersionRepository.ListStuckAnalysisAsync(DateTimeOffset startedBefore, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<NoteVersion>>(Versions
            .Where(version => version.AnalysisStatus == AnalysisStatus.InProgress
                && (version.AnalysisStartedAt is null || version.AnalysisStartedAt < startedBefore))
            .Select(version => Load(version)!)
            .ToList());
    }

    Task<Tracking?> ITrackingRepository.GetAsync(Guid userId, Guid technicalNoteId, CancellationToken cancellationToken)
    {
        return Task.FromResult(Load(Trackings.SingleOrDefault(tracking => tracking.UserId == userId && tracking.TechnicalNoteId == technicalNoteId)));
    }

    void ITrackingRepository.Add(Tracking tracking) => _pending.Add(tracking);

    void ITrackingRepository.AddAnnotation(Annotation annotation) => _pending.Add(annotation);

    Task<Annotation?> ITrackingRepository.GetAnnotationAsync(Guid userId, Guid annotationId, CancellationToken cancellationToken)
    {
        return Task.FromResult(Load(Annotations.SingleOrDefault(annotation => annotation.Id == annotationId
            && Trackings.Any(tracking => tracking.Id == annotation.TrackingId && tracking.UserId == userId))));
    }

    void ITrackingRepository.RemoveAnnotation(Annotation annotation) => _pendingAnnotationRemovals.Add(annotation);

    Task<IReadOnlyDictionary<Guid, int>> ICategoryRepository.CountNotesAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyDictionary<Guid, int>>(Notes.GroupBy(note => note.CategoryId).ToDictionary(group => group.Key, group => group.Count()));
    }

    Task<IReadOnlyList<UserCategory>> IUserCategoryRepository.ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<UserCategory>>(UserCategories.Where(userCategory => userCategory.UserId == userId).ToList());
    }

    void IUserCategoryRepository.Add(UserCategory userCategory) => _pending.Add(userCategory);

    void IUserCategoryRepository.Remove(UserCategory userCategory) => _pendingUserCategoryRemovals.Add(userCategory);
}
