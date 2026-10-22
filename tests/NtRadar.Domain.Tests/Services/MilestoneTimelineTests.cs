using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;
using NtRadar.Domain.Services;

namespace NtRadar.Domain.Tests.Services;

// Testes da regra da T-102: os marcos da versão mais recente substituem os das anteriores no Cronograma
public class MilestoneTimelineTests
{
    private const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private static readonly Guid NoteId = Guid.NewGuid();
    private static readonly Uri PdfUrl = new("https://example.com/nt.pdf");
    private static readonly DateOnly Homologation = new(2027, 1, 4);
    private static readonly DateOnly Production = new(2027, 3, 1);

    private static NoteVersion Version(string? version, DateOnly publishedOn, Guid? noteId = null)
    {
        return NoteVersion.Create(noteId ?? NoteId, version, publishedOn, PdfUrl, Hash);
    }

    private static Milestone CreateMilestone(NoteVersion version, DateOnly date, MilestoneType type, string description = "Marco")
    {
        return Milestone.Create(version.Id, date, type, description, "trecho do PDF");
    }

    [Fact]
    public void Effective_NoVersions_ReturnsEmpty()
    {
        Assert.Empty(MilestoneTimeline.Effective([], []));
    }

    [Fact]
    public void Effective_SingleVersion_ReturnsItsMilestones()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        Milestone homologation = CreateMilestone(v100, Homologation, MilestoneType.Homologation);
        Milestone production = CreateMilestone(v100, Production, MilestoneType.Production);

        IReadOnlyList<Milestone> effective = MilestoneTimeline.Effective([v100], [production, homologation]);

        Assert.Equal([homologation, production], effective);
    }

    [Fact]
    public void Effective_NewerVersionWithMilestones_ReplacesAllMilestonesOfOlderVersions()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion v110 = Version("1.10", new DateOnly(2026, 9, 1));
        Milestone oldHomologation = CreateMilestone(v100, Homologation, MilestoneType.Homologation);
        Milestone oldMandatory = CreateMilestone(v100, new DateOnly(2027, 6, 1), MilestoneType.Mandatory);
        Milestone newProduction = CreateMilestone(v110, new DateOnly(2027, 4, 1), MilestoneType.Production);

        IReadOnlyList<Milestone> effective = MilestoneTimeline.Effective(
            [v100, v110],
            [oldHomologation, oldMandatory, newProduction]);

        // Nem os tipos que a versão nova não trouxe (obrigatoriedade) sobrevivem da versão antiga
        Assert.Equal([newProduction], effective);
    }

    [Fact]
    public void Effective_NewestVersionWithoutMilestonesYet_KeepsPreviousVersionMilestones()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion v110 = Version("1.10", new DateOnly(2026, 9, 1));
        Milestone oldProduction = CreateMilestone(v100, Production, MilestoneType.Production);

        IReadOnlyList<Milestone> effective = MilestoneTimeline.Effective([v100, v110], [oldProduction]);

        Assert.Equal([oldProduction], effective);
    }

    [Fact]
    public void Effective_InputOrderDoesNotMatter()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion v110 = Version("1.10", new DateOnly(2026, 9, 1));
        NoteVersion v120 = Version("1.20", new DateOnly(2026, 10, 1));
        Milestone m100 = CreateMilestone(v100, Homologation, MilestoneType.Homologation);
        Milestone m110 = CreateMilestone(v110, Production, MilestoneType.Production);

        IReadOnlyList<Milestone> effective = MilestoneTimeline.Effective([v120, v100, v110], [m110, m100]);

        Assert.Equal([m110], effective);
    }

    [Fact]
    public void Effective_SamePublicationDate_UsesVersionOrdinalAsTiebreak()
    {
        DateOnly sameDay = new(2026, 9, 1);
        NoteVersion v100 = Version("1.00", sameDay);
        NoteVersion v101 = Version("1.01", sameDay);
        Milestone m100 = CreateMilestone(v100, Homologation, MilestoneType.Homologation);
        Milestone m101 = CreateMilestone(v101, Production, MilestoneType.Production);

        IReadOnlyList<Milestone> effective = MilestoneTimeline.Effective([v101, v100], [m101, m100]);

        Assert.Equal([m101], effective);
    }

    [Fact]
    public void Effective_SamePublicationDate_VersionWithoutNumberIsOlder()
    {
        DateOnly sameDay = new(2026, 9, 1);
        NoteVersion withoutNumber = Version(null, sameDay);
        NoteVersion v100 = Version("1.00", sameDay);
        Milestone fromWithoutNumber = CreateMilestone(withoutNumber, Homologation, MilestoneType.Homologation);
        Milestone fromV100 = CreateMilestone(v100, Production, MilestoneType.Production);

        IReadOnlyList<Milestone> effective = MilestoneTimeline.Effective([v100, withoutNumber], [fromWithoutNumber, fromV100]);

        Assert.Equal([fromV100], effective);
    }

    [Fact]
    public void Effective_ManuallyCorrectedMilestoneOfOlderVersion_IsSupersededByNewerVersion()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion v110 = Version("1.10", new DateOnly(2026, 9, 1));
        Milestone corrected = CreateMilestone(v100, Production, MilestoneType.Production);
        corrected.Correct(new DateOnly(2027, 3, 15), MilestoneType.Production, "Corrigido à mão");
        Milestone newProduction = CreateMilestone(v110, new DateOnly(2027, 4, 1), MilestoneType.Production);

        IReadOnlyList<Milestone> effective = MilestoneTimeline.Effective([v100, v110], [corrected, newProduction]);

        Assert.Equal([newProduction], effective);
    }

    [Fact]
    public void Effective_ManuallyCorrectedMilestoneOfNewestVersion_IsReturned()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        Milestone corrected = CreateMilestone(v100, Production, MilestoneType.Production);
        corrected.Correct(new DateOnly(2027, 3, 15), MilestoneType.Production, "Corrigido à mão");

        Assert.Equal([corrected], MilestoneTimeline.Effective([v100], [corrected]));
    }

    [Fact]
    public void Effective_DuplicatedMilestonesInEffectiveVersion_ReturnsOnlyOne()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        Milestone first = CreateMilestone(v100, Production, MilestoneType.Production, "Início em produção");
        Milestone sameNormalized = CreateMilestone(v100, Production, MilestoneType.Production, "  INÍCIO   em produção ");

        IReadOnlyList<Milestone> effective = MilestoneTimeline.Effective([v100], [first, sameNormalized]);

        Assert.Single(effective);
    }

    [Fact]
    public void Effective_DuplicatedMilestones_PrefersTheManuallyCorrectedOne()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        Milestone generated = CreateMilestone(v100, Production, MilestoneType.Production, "Início em produção");
        Milestone corrected = CreateMilestone(v100, new DateOnly(2027, 2, 1), MilestoneType.Production, "Rascunho");
        corrected.Correct(Production, MilestoneType.Production, "Início em produção");

        Assert.Equal([corrected], MilestoneTimeline.Effective([v100], [generated, corrected]));
    }

    [Fact]
    public void Effective_SameDateAndTypeWithDifferentDescriptions_KeepsBoth()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        Milestone nfe = CreateMilestone(v100, Production, MilestoneType.Production, "Produção do grupo A");
        Milestone nfce = CreateMilestone(v100, Production, MilestoneType.Production, "Produção do grupo B");

        Assert.Equal(2, MilestoneTimeline.Effective([v100], [nfe, nfce]).Count);
    }

    [Fact]
    public void Effective_SameDateAndDescriptionWithDifferentTypes_KeepsBoth()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        Milestone production = CreateMilestone(v100, Production, MilestoneType.Production, "Grupo A");
        Milestone mandatory = CreateMilestone(v100, Production, MilestoneType.Mandatory, "Grupo A");

        Assert.Equal([production, mandatory], MilestoneTimeline.Effective([v100], [mandatory, production]));
    }

    [Fact]
    public void Effective_ResultIsOrderedByDateThenType()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        Milestone mandatory = CreateMilestone(v100, new DateOnly(2027, 6, 1), MilestoneType.Mandatory);
        Milestone production = CreateMilestone(v100, Production, MilestoneType.Production);
        Milestone homologation = CreateMilestone(v100, Homologation, MilestoneType.Homologation);

        IReadOnlyList<Milestone> effective = MilestoneTimeline.Effective([v100], [mandatory, production, homologation]);

        Assert.Equal([homologation, production, mandatory], effective);
    }

    [Fact]
    public void Effective_VersionsOfDifferentNotes_Throws()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion otherNote = Version("1.00", new DateOnly(2026, 6, 1), Guid.NewGuid());

        Assert.Throws<DomainException>(() => MilestoneTimeline.Effective([v100, otherNote], []));
    }

    [Fact]
    public void Effective_MilestoneOfUnknownVersion_Throws()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion notInformed = Version("1.10", new DateOnly(2026, 9, 1));
        Milestone orphan = CreateMilestone(notInformed, Production, MilestoneType.Production);

        Assert.Throws<DomainException>(() => MilestoneTimeline.Effective([v100], [orphan]));
    }

    [Fact]
    public void Effective_RepeatedVersionNumber_Throws()
    {
        NoteVersion first = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion repeated = Version("1.00", new DateOnly(2026, 9, 1));

        Assert.Throws<DomainException>(() => MilestoneTimeline.Effective([first, repeated], []));
    }

    [Fact]
    public void Effective_TwoVersionsWithoutNumber_Throws()
    {
        NoteVersion first = Version(null, new DateOnly(2026, 6, 1));
        NoteVersion second = Version(null, new DateOnly(2026, 9, 1));

        Assert.Throws<DomainException>(() => MilestoneTimeline.Effective([first, second], []));
    }

    [Fact]
    public void Effective_SameVersionNumberWithDifferentCase_Throws()
    {
        // NoteVersion grava a versão em minúsculas, então "1.10A" e "1.10a" são a mesma versão
        NoteVersion upper = Version("1.10A", new DateOnly(2026, 6, 1));
        NoteVersion lower = Version("1.10a", new DateOnly(2026, 9, 1));

        Assert.Throws<DomainException>(() => MilestoneTimeline.Effective([upper, lower], []));
    }

    // Decisão do orquestrador (review da T-102): versão com análise concluída tem a palavra final

    [Fact]
    public void Effective_NewestVersionCompletedWithoutMilestones_ReturnsEmpty()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion v110 = Version("1.10", new DateOnly(2026, 9, 1));
        Completed(v110);
        Milestone oldProduction = CreateMilestone(v100, Production, MilestoneType.Production);

        Assert.Empty(MilestoneTimeline.Effective([v100, v110], [oldProduction]));
    }

    [Theory]
    [InlineData(AnalysisStatus.Pending)]
    [InlineData(AnalysisStatus.InProgress)]
    [InlineData(AnalysisStatus.Failed)]
    public void Effective_NewestVersionNotCompletedWithoutMilestones_KeepsPreviousMilestones(AnalysisStatus status)
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion v110 = Version("1.10", new DateOnly(2026, 9, 1));
        MoveTo(v110, status);
        Milestone oldProduction = CreateMilestone(v100, Production, MilestoneType.Production);

        Assert.Equal([oldProduction], MilestoneTimeline.Effective([v100, v110], [oldProduction]));
    }

    [Fact]
    public void Effective_NewestVersionNotCompletedWithManualMilestones_UsesThem()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion v110 = Version("1.10", new DateOnly(2026, 9, 1));
        Milestone oldProduction = CreateMilestone(v100, Production, MilestoneType.Production);
        Milestone manual = Milestone.Create(v110.Id, new DateOnly(2027, 4, 1), MilestoneType.Production, "Cadastro manual", null);

        Assert.Equal([manual], MilestoneTimeline.Effective([v100, v110], [oldProduction, manual]));
    }

    [Fact]
    public void Effective_MiddleVersionCompletedWithoutMilestones_StopsTheFallback()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion v110 = Version("1.10", new DateOnly(2026, 9, 1));
        NoteVersion v120 = Version("1.20", new DateOnly(2026, 10, 1));
        Completed(v110);
        Milestone oldProduction = CreateMilestone(v100, Production, MilestoneType.Production);

        // v1.20 ainda pendente sem marcos; v1.10 concluída sem marcos encerra a busca: v1.00 não volta
        Assert.Empty(MilestoneTimeline.Effective([v100, v110, v120], [oldProduction]));
    }

    // Review da T-303: a IA devolveu marcos, mas nenhum trecho foi achado no PDF (todos descartados):
    // a versão concluída fica "a revisar" e não decide, para o Cronograma não perder os marcos da versão anterior
    [Fact]
    public void Effective_NewestVersionCompletedRequiringMilestoneReview_KeepsPreviousMilestones()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion v110 = Version("1.10", new DateOnly(2026, 9, 1));
        v110.StartAnalysis(DateTimeOffset.UtcNow);
        v110.CompleteAnalysis(requiresMilestoneReview: true);
        Milestone oldProduction = CreateMilestone(v100, Production, MilestoneType.Production);

        Assert.Equal([oldProduction], MilestoneTimeline.Effective([v100, v110], [oldProduction]));
    }

    [Fact]
    public void Effective_VersionRequiringReviewWithItsOwnMilestones_UsesThem()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion v110 = Version("1.10", new DateOnly(2026, 9, 1));
        v110.StartAnalysis(DateTimeOffset.UtcNow);
        v110.CompleteAnalysis(requiresMilestoneReview: true);
        Milestone oldProduction = CreateMilestone(v100, Production, MilestoneType.Production);
        Milestone ownPrevious = CreateMilestone(v110, new DateOnly(2027, 4, 1), MilestoneType.Production);

        Assert.Equal([ownPrevious], MilestoneTimeline.Effective([v100, v110], [oldProduction, ownPrevious]));
    }

    private static void Completed(NoteVersion version)
    {
        version.StartAnalysis(DateTimeOffset.UtcNow);
        version.CompleteAnalysis();
    }

    private static void MoveTo(NoteVersion version, AnalysisStatus status)
    {
        switch (status)
        {
            case AnalysisStatus.InProgress:
                version.StartAnalysis(DateTimeOffset.UtcNow);
                break;
            case AnalysisStatus.Failed:
                version.StartAnalysis(DateTimeOffset.UtcNow);
                version.FailAnalysis();
                break;
        }
    }

    [Fact]
    public void Effective_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => MilestoneTimeline.Effective(null!, []));
        Assert.Throws<ArgumentNullException>(() => MilestoneTimeline.Effective([], null!));
    }

    // T-304: concluída a revisão, a versão volta a decidir: sem marcos, o Cronograma fica vazio para a NT
    [Fact]
    public void Effective_ReviewConcludedWithoutMilestones_DecidesEmpty()
    {
        NoteVersion v100 = Version("1.00", new DateOnly(2026, 6, 1));
        NoteVersion v110 = Version("1.10", new DateOnly(2026, 9, 1));
        v110.StartAnalysis(new DateTimeOffset(2026, 9, 2, 0, 0, 0, TimeSpan.Zero));
        v110.CompleteAnalysis(requiresMilestoneReview: true);
        Milestone oldProduction = CreateMilestone(v100, Production, MilestoneType.Production);

        v110.ConcludeMilestoneReview();

        Assert.Empty(MilestoneTimeline.Effective([v100, v110], [oldProduction]));
    }
}
