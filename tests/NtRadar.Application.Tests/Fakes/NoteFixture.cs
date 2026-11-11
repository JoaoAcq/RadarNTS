using NtRadar.Application.Features.Categories;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Tests.Fakes;

// Monta uma NT com versões e marcos (entidades do domínio) para os testes das consultas (T-407)
internal sealed class NoteFixture
{
    public static readonly CategoryDto Nfe = new(Guid.NewGuid(), "NFE", "NF-e/NFC-e");
    public static readonly CategoryDto Cte = new(Guid.NewGuid(), "CTE", "CT-e");
    public static readonly CategoryDto Mdfe = new(Guid.NewGuid(), "MDFE", "MDF-e");

    private static readonly DateTimeOffset AnalysisTime = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    private NoteFixture(TechnicalNote note, CategoryDto category)
    {
        Note = note;
        Category = category;
    }

    public TechnicalNote Note { get; }

    public CategoryDto Category { get; }

    public List<NoteVersion> Versions { get; } = [];

    public List<Milestone> Milestones { get; } = [];

    public static NoteFixture Create(string number, CategoryDto? category = null, string? title = null)
    {
        CategoryDto noteCategory = category ?? Nfe;
        return new NoteFixture(TechnicalNote.Create(number, title ?? $"Nota {number}", noteCategory.Id), noteCategory);
    }

    public NoteVersion AddVersion(string? version, DateOnly publishedOn, AnalysisStatus status = AnalysisStatus.Completed, bool requiresMilestoneReview = false, string? pdfSha256 = null)
    {
        NoteVersion noteVersion = NoteVersion.Create(Note.Id, version, publishedOn, new Uri($"https://example.com/{Note.Number}-{version}.pdf"), pdfSha256);

        switch (status)
        {
            case AnalysisStatus.Completed:
                noteVersion.StartAnalysis(AnalysisTime);
                noteVersion.CompleteAnalysis(requiresMilestoneReview);
                break;
            case AnalysisStatus.InProgress:
                noteVersion.StartAnalysis(AnalysisTime);
                break;
            case AnalysisStatus.Failed:
                noteVersion.StartAnalysis(AnalysisTime);
                noteVersion.FailAnalysis();
                break;
        }

        Versions.Add(noteVersion);
        return noteVersion;
    }

    public Milestone AddMilestone(
        NoteVersion version,
        DateOnly date,
        MilestoneType type = MilestoneType.Homologation,
        string? description = null,
        bool manuallyCorrected = false,
        string? sourceExcerpt = "trecho do PDF",
        int? sourcePage = 1)
    {
        string text = description ?? $"{type} {date:dd/MM/yyyy}";
        Milestone milestone = Milestone.Create(version.Id, date, type, text, sourceExcerpt, sourceExcerpt is null ? null : sourcePage);

        if (manuallyCorrected)
        {
            milestone.Correct(date, type, text);
        }

        Milestones.Add(milestone);
        return milestone;
    }

    public NoteMilestoneSource ToSource() => new(Note.Id, Note.Number, Note.Title, Category, [.. Versions], [.. Milestones]);

    public NoteDetailData ToDetail() => new(Note, Category, [.. Versions], [.. Milestones]);
}
