using NtRadar.Application.Interfaces;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Tests.Fakes;

// Fake em memória de todos os contratos de persistência da T-104
// Como no EF, Add só fica pendente até SaveChangesAsync; consultas enxergam apenas o que já foi gravado
internal sealed class InMemoryStore :
    ICategoryRepository,
    ITechnicalNoteRepository,
    INoteVersionRepository,
    IMilestoneRepository,
    IUnitOfWork
{
    private readonly List<object> _pending = [];

    public List<Category> Categories { get; } = [];

    public List<TechnicalNote> Notes { get; } = [];

    public List<NoteVersion> Versions { get; } = [];

    public List<Milestone> Milestones { get; } = [];

    public int SaveCount { get; private set; }

    // Semeia direto como gravado (sem passar pelo SaveChanges)
    public Category SeedCategory(string code = "NFE", string name = "NF-e/NFC-e")
    {
        Category category = Category.Create(code, name);
        Categories.Add(category);
        return category;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        foreach (object entity in _pending)
        {
            switch (entity)
            {
                case Category category: Categories.Add(category); break;
                case TechnicalNote note: Notes.Add(note); break;
                case NoteVersion version: Versions.Add(version); break;
                case Milestone milestone: Milestones.Add(milestone); break;
            }
        }

        _pending.Clear();
        SaveCount++;
        return Task.CompletedTask;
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
        return Task.FromResult(Versions.SingleOrDefault(version => version.Id == id));
    }

    Task<IReadOnlyList<NoteVersion>> INoteVersionRepository.ListByNoteAsync(Guid technicalNoteId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<NoteVersion>>(Versions.Where(version => version.TechnicalNoteId == technicalNoteId).ToList());
    }

    void INoteVersionRepository.Add(NoteVersion version) => _pending.Add(version);

    Task<Milestone?> IMilestoneRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return Task.FromResult(Milestones.SingleOrDefault(milestone => milestone.Id == id));
    }

    Task<IReadOnlyList<Milestone>> IMilestoneRepository.ListByVersionsAsync(IReadOnlyCollection<Guid> noteVersionIds, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<Milestone>>(Milestones.Where(milestone => noteVersionIds.Contains(milestone.NoteVersionId)).ToList());
    }

    void IMilestoneRepository.Add(Milestone milestone) => _pending.Add(milestone);
}
