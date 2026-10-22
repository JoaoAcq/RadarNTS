using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Domain.Tests.Entities;

// Testes da entidade NoteVersion (T-101): validação, hash do PDF e ciclo de vida da análise
public class NoteVersionTests
{
    private const string HashA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string HashB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private static readonly Guid NoteId = Guid.NewGuid();
    private static readonly DateOnly PublishedOn = new(2026, 10, 1);
    private static readonly Uri PdfUrl = new("https://example.com/nt.pdf");
    private static readonly DateTimeOffset StartedAt = new(2026, 10, 22, 12, 0, 0, TimeSpan.FromHours(-3));

    private static NoteVersion Version(string? version = "1.10", string? sha256 = HashA)
    {
        return NoteVersion.Create(NoteId, version, PublishedOn, PdfUrl, sha256);
    }

    [Fact]
    public void Create_ValidValues_SetsPropertiesAndPendingStatus()
    {
        NoteVersion noteVersion = Version();

        Assert.NotEqual(Guid.Empty, noteVersion.Id);
        Assert.Equal(NoteId, noteVersion.TechnicalNoteId);
        Assert.Equal("1.10", noteVersion.Version);
        Assert.Equal(PublishedOn, noteVersion.PublishedOn);
        Assert.Equal(PdfUrl, noteVersion.PdfUrl);
        Assert.Equal(HashA, noteVersion.PdfSha256);
        Assert.Equal(AnalysisStatus.Pending, noteVersion.AnalysisStatus);
        Assert.False(noteVersion.NeedsReanalysis);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankVersion_IsStoredAsNull(string? version)
    {
        Assert.Null(Version(version: version).Version);
    }

    [Fact]
    public void Create_VersionWithSpaces_IsTrimmed()
    {
        Assert.Equal("1.10", Version(version: " 1.10 ").Version);
    }

    [Fact]
    public void Create_WithoutHash_KeepsHashNull()
    {
        Assert.Null(Version(sha256: null).PdfSha256);
    }

    [Fact]
    public void Create_UpperCaseHash_IsNormalizedToLowerCase()
    {
        Assert.Equal(HashA, Version(sha256: HashA.ToUpperInvariant()).PdfSha256);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public void Create_InvalidHash_Throws(string sha256)
    {
        Assert.Throws<DomainException>(() => Version(sha256: sha256));
    }

    [Fact]
    public void Create_EmptyTechnicalNoteId_Throws()
    {
        Assert.Throws<DomainException>(() => NoteVersion.Create(Guid.Empty, "1.00", PublishedOn, PdfUrl, HashA));
    }

    [Fact]
    public void Create_NullPdfUrl_Throws()
    {
        Assert.Throws<DomainException>(() => NoteVersion.Create(NoteId, "1.00", PublishedOn, null!, HashA));
    }

    [Fact]
    public void Create_RelativePdfUrl_Throws()
    {
        Assert.Throws<DomainException>(() => NoteVersion.Create(NoteId, "1.00", PublishedOn, new Uri("nt.pdf", UriKind.Relative), HashA));
    }

    [Fact]
    public void Create_DefaultPublishedOn_Throws()
    {
        Assert.Throws<DomainException>(() => NoteVersion.Create(NoteId, "1.00", default, PdfUrl, HashA));
    }

    [Fact]
    public void SetPdfHash_ValidHash_UpdatesHashWithoutReanalysis()
    {
        NoteVersion noteVersion = Version(sha256: null);

        noteVersion.SetPdfHash(HashB);

        Assert.Equal(HashB, noteVersion.PdfSha256);
        Assert.False(noteVersion.NeedsReanalysis);
    }

    [Fact]
    public void SetPdfHash_InvalidHash_Throws()
    {
        NoteVersion noteVersion = Version();

        Assert.Throws<DomainException>(() => noteVersion.SetPdfHash("123"));
        Assert.Equal(HashA, noteVersion.PdfSha256);
    }

    [Fact]
    public void StartAnalysis_FromPending_GoesToInProgress()
    {
        NoteVersion noteVersion = Version();

        noteVersion.StartAnalysis(StartedAt);

        Assert.Equal(AnalysisStatus.InProgress, noteVersion.AnalysisStatus);
    }

    // T-303: o início da análise é gravado (em UTC) para recuperar análises presas em InProgress
    [Fact]
    public void StartAnalysis_RecordsStartInUtc()
    {
        NoteVersion noteVersion = Version();

        noteVersion.StartAnalysis(StartedAt);

        Assert.Equal(StartedAt, noteVersion.AnalysisStartedAt);
        Assert.Equal(TimeSpan.Zero, noteVersion.AnalysisStartedAt!.Value.Offset);
    }

    [Fact]
    public void StartAnalysis_DefaultStart_Throws()
    {
        NoteVersion noteVersion = Version();

        Assert.Throws<DomainException>(() => noteVersion.StartAnalysis(default));
        Assert.Equal(AnalysisStatus.Pending, noteVersion.AnalysisStatus);
    }

    [Fact]
    public void Create_HasNoAnalysisStart()
    {
        Assert.Null(Version().AnalysisStartedAt);
    }

    [Fact]
    public void ResetAnalysis_FromInProgress_ReturnsToPendingAndKeepsReanalysisFlag()
    {
        NoteVersion noteVersion = Version();
        noteVersion.MarkForReanalysis();
        noteVersion.StartAnalysis(StartedAt);

        noteVersion.ResetAnalysis();

        Assert.Equal(AnalysisStatus.Pending, noteVersion.AnalysisStatus);
        Assert.True(noteVersion.NeedsReanalysis);
        Assert.Null(noteVersion.AnalysisStartedAt);
    }

    [Fact]
    public void ResetAnalysis_WhenNotInProgress_Throws()
    {
        Assert.Throws<DomainException>(() => Version().ResetAnalysis());
    }

    [Fact]
    public void CompleteAndFailAnalysis_ClearTheStart()
    {
        NoteVersion completed = Version();
        completed.StartAnalysis(StartedAt);
        completed.CompleteAnalysis();

        NoteVersion failed = Version();
        failed.StartAnalysis(StartedAt);
        failed.FailAnalysis();

        Assert.Null(completed.AnalysisStartedAt);
        Assert.Null(failed.AnalysisStartedAt);
    }

    // Review da T-303: tentativas de análise (limite de tentativas transitórias) e marcos a revisar
    [Fact]
    public void StartAnalysis_CountsAttempts()
    {
        NoteVersion noteVersion = Version();
        Assert.Equal(0, noteVersion.AnalysisAttempts);

        noteVersion.StartAnalysis(StartedAt);
        noteVersion.ResetAnalysis();
        noteVersion.StartAnalysis(StartedAt);

        Assert.Equal(2, noteVersion.AnalysisAttempts);
    }

    [Fact]
    public void CancelAnalysis_ReturnsToPendingWithoutCountingTheAttempt()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);

        noteVersion.CancelAnalysis();

        Assert.Equal(AnalysisStatus.Pending, noteVersion.AnalysisStatus);
        Assert.Equal(0, noteVersion.AnalysisAttempts);
        Assert.Null(noteVersion.AnalysisStartedAt);
        Assert.Throws<DomainException>(() => noteVersion.CancelAnalysis());
    }

    [Fact]
    public void CompleteAnalysis_ResetsAttemptsAndStoresReviewFlag()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);

        noteVersion.CompleteAnalysis(requiresMilestoneReview: true);

        Assert.Equal(0, noteVersion.AnalysisAttempts);
        Assert.True(noteVersion.RequiresMilestoneReview);

        noteVersion.MarkForReanalysis();
        noteVersion.StartAnalysis(StartedAt);
        noteVersion.CompleteAnalysis();
        Assert.False(noteVersion.RequiresMilestoneReview);
    }

    [Fact]
    public void ReviseAndMarkForReanalysis_RequeueAFailedVersionWithAttemptsReset()
    {
        NoteVersion revised = Version();
        revised.StartAnalysis(StartedAt);
        revised.FailAnalysis();
        NoteVersion marked = Version();
        marked.StartAnalysis(StartedAt);
        marked.FailAnalysis();

        revised.Revise(HashB);
        marked.MarkForReanalysis();

        Assert.All([revised, marked], version =>
        {
            Assert.Equal(AnalysisStatus.Pending, version.AnalysisStatus);
            Assert.Equal(0, version.AnalysisAttempts);
        });
    }

    [Fact]
    public void CompleteAnalysis_FromInProgress_GoesToCompleted()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);

        noteVersion.CompleteAnalysis();

        Assert.Equal(AnalysisStatus.Completed, noteVersion.AnalysisStatus);
    }

    [Fact]
    public void FailAnalysis_FromInProgress_GoesToFailed()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);

        noteVersion.FailAnalysis();

        Assert.Equal(AnalysisStatus.Failed, noteVersion.AnalysisStatus);
    }

    [Fact]
    public void StartAnalysis_AfterFailure_IsAllowed()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);
        noteVersion.FailAnalysis();

        noteVersion.StartAnalysis(StartedAt);

        Assert.Equal(AnalysisStatus.InProgress, noteVersion.AnalysisStatus);
    }

    [Fact]
    public void StartAnalysis_WhenInProgress_Throws()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);

        Assert.Throws<DomainException>(() => noteVersion.StartAnalysis(StartedAt));
    }

    [Fact]
    public void StartAnalysis_WhenCompleted_Throws()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);
        noteVersion.CompleteAnalysis();

        Assert.Throws<DomainException>(() => noteVersion.StartAnalysis(StartedAt));
    }

    [Fact]
    public void CompleteAnalysis_WhenPending_Throws()
    {
        Assert.Throws<DomainException>(() => Version().CompleteAnalysis());
    }

    [Fact]
    public void FailAnalysis_WhenPending_Throws()
    {
        Assert.Throws<DomainException>(() => Version().FailAnalysis());
    }

    [Fact]
    public void MarkForReanalysis_AfterCompleted_SetsFlagAndReturnsToPending()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);
        noteVersion.CompleteAnalysis();

        noteVersion.MarkForReanalysis();

        Assert.True(noteVersion.NeedsReanalysis);
        Assert.Equal(AnalysisStatus.Pending, noteVersion.AnalysisStatus);
    }

    [Fact]
    public void MarkForReanalysis_WhenInProgress_Throws()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);

        Assert.Throws<DomainException>(() => noteVersion.MarkForReanalysis());
    }

    [Fact]
    public void CompleteAnalysis_AfterReanalysis_ClearsFlag()
    {
        NoteVersion noteVersion = Version();
        noteVersion.MarkForReanalysis();
        noteVersion.StartAnalysis(StartedAt);

        noteVersion.CompleteAnalysis();

        Assert.False(noteVersion.NeedsReanalysis);
        Assert.Equal(AnalysisStatus.Completed, noteVersion.AnalysisStatus);
    }

    // Pendências do review da T-101, tratadas na T-102

    [Fact]
    public void Create_UpperCaseVersion_IsNormalizedToLowerCase()
    {
        Assert.Equal("1.10a", Version(version: " 1.10A ").Version);
    }

    [Theory]
    [InlineData("ftp://example.com/nt.pdf")]
    [InlineData("file:///c:/nt.pdf")]
    [InlineData("mailto:nt@example.com")]
    public void Create_NonHttpPdfUrl_Throws(string url)
    {
        Assert.Throws<DomainException>(() => NoteVersion.Create(NoteId, "1.00", PublishedOn, new Uri(url), HashA));
    }

    [Fact]
    public void Create_HttpPdfUrl_IsAccepted()
    {
        Uri httpUrl = new("http://example.com/nt.pdf");

        Assert.Equal(httpUrl, NoteVersion.Create(NoteId, "1.00", PublishedOn, httpUrl, HashA).PdfUrl);
    }

    [Fact]
    public void SetPdfHash_SameHash_IsAllowedAndKeepsState()
    {
        NoteVersion noteVersion = Version();

        noteVersion.SetPdfHash(HashA.ToUpperInvariant());

        Assert.Equal(HashA, noteVersion.PdfSha256);
        Assert.False(noteVersion.NeedsReanalysis);
    }

    [Fact]
    public void SetPdfHash_DifferentHash_ThrowsAndKeepsHash()
    {
        NoteVersion noteVersion = Version();

        Assert.Throws<DomainException>(() => noteVersion.SetPdfHash(HashB));
        Assert.Equal(HashA, noteVersion.PdfSha256);
    }

    [Fact]
    public void Revise_DifferentHash_SwapsHashAndMarksForReanalysis()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);
        noteVersion.CompleteAnalysis();

        noteVersion.Revise(HashB.ToUpperInvariant());

        Assert.Equal(HashB, noteVersion.PdfSha256);
        Assert.True(noteVersion.NeedsReanalysis);
        Assert.Equal(AnalysisStatus.Pending, noteVersion.AnalysisStatus);
    }

    [Fact]
    public void Revise_WhenAnalysisInProgress_ThrowsAndKeepsHash()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);

        Assert.Throws<DomainException>(() => noteVersion.Revise(HashB));
        Assert.Equal(HashA, noteVersion.PdfSha256);
        Assert.False(noteVersion.NeedsReanalysis);
        Assert.Equal(AnalysisStatus.InProgress, noteVersion.AnalysisStatus);
    }

    [Fact]
    public void Revise_InvalidHash_ThrowsAndKeepsState()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);
        noteVersion.CompleteAnalysis();

        Assert.Throws<DomainException>(() => noteVersion.Revise("123"));
        Assert.Equal(HashA, noteVersion.PdfSha256);
        Assert.False(noteVersion.NeedsReanalysis);
        Assert.Equal(AnalysisStatus.Completed, noteVersion.AnalysisStatus);
    }

    [Fact]
    public void Revise_SameHash_Throws()
    {
        NoteVersion noteVersion = Version();

        Assert.Throws<DomainException>(() => noteVersion.Revise(HashA.ToUpperInvariant()));
        Assert.False(noteVersion.NeedsReanalysis);
    }

    [Fact]
    public void Revise_VersionWithoutHash_Throws()
    {
        NoteVersion noteVersion = Version(sha256: null);

        Assert.Throws<DomainException>(() => noteVersion.Revise(HashB));
        Assert.Null(noteVersion.PdfSha256);
        Assert.False(noteVersion.NeedsReanalysis);
    }

    [Fact]
    public void Revise_WhenAnalysisInProgress_MessageDoesNotMentionReanalysisRequest()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);

        DomainException exception = Assert.Throws<DomainException>(() => noteVersion.Revise(HashB));

        Assert.Contains("análise em andamento", exception.Message);
        Assert.DoesNotContain("pedir reanálise", exception.Message);
    }

    [Fact]
    public void MarkForReanalysis_FromPending_SetsFlagAndStaysPending()
    {
        NoteVersion noteVersion = Version();

        noteVersion.MarkForReanalysis();

        Assert.True(noteVersion.NeedsReanalysis);
        Assert.Equal(AnalysisStatus.Pending, noteVersion.AnalysisStatus);
    }

    [Fact]
    public void MarkForReanalysis_FromFailed_SetsFlagAndReturnsToPending()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);
        noteVersion.FailAnalysis();

        noteVersion.MarkForReanalysis();

        Assert.True(noteVersion.NeedsReanalysis);
        Assert.Equal(AnalysisStatus.Pending, noteVersion.AnalysisStatus);
    }

    [Fact]
    public void FailAnalysis_DuringReanalysis_KeepsFlag()
    {
        NoteVersion noteVersion = Version();
        noteVersion.MarkForReanalysis();
        noteVersion.StartAnalysis(StartedAt);

        noteVersion.FailAnalysis();

        Assert.True(noteVersion.NeedsReanalysis);
    }

    [Fact]
    public void UpdatePublication_ChangesUrlAndDateWithoutTouchingAnalysis()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);
        noteVersion.CompleteAnalysis();
        Uri movedUrl = new("https://example.com/nova-url.pdf");

        noteVersion.UpdatePublication(new DateOnly(2026, 10, 9), movedUrl);

        // Só os dados da listagem mudam: hash, estado da análise e flag de reanálise ficam como estavam
        Assert.Equal(new DateOnly(2026, 10, 9), noteVersion.PublishedOn);
        Assert.Equal(movedUrl, noteVersion.PdfUrl);
        Assert.Equal(HashA, noteVersion.PdfSha256);
        Assert.Equal(AnalysisStatus.Completed, noteVersion.AnalysisStatus);
        Assert.False(noteVersion.NeedsReanalysis);
    }

    [Fact]
    public void UpdatePublication_InvalidValues_ThrowWithoutChanging()
    {
        NoteVersion noteVersion = Version();

        Assert.Throws<DomainException>(() => noteVersion.UpdatePublication(default, new Uri("https://example.com/x.pdf")));
        Assert.Throws<DomainException>(() => noteVersion.UpdatePublication(new DateOnly(2026, 10, 9), new Uri("ftp://example.com/x.pdf")));

        Assert.Equal(PublishedOn, noteVersion.PublishedOn);
        Assert.Equal(PdfUrl, noteVersion.PdfUrl);
    }

    [Fact]
    public void EnsureValidPublication_AcceptsValidAndRejectsInvalidValues()
    {
        // Validação sem alterar nada, para o coletor checar a listagem antes de Revise/SetPdfHash
        NoteVersion.EnsureValidPublication(PublishedOn, PdfUrl);

        Assert.Throws<DomainException>(() => NoteVersion.EnsureValidPublication(default, PdfUrl));
        Assert.Throws<DomainException>(() => NoteVersion.EnsureValidPublication(PublishedOn, new Uri("ftp://example.com/x.pdf")));
    }

    // ---------- Conclusão da revisão de marcos (T-304) ----------

    [Fact]
    public void ConcludeMilestoneReview_UnderReview_ClearsTheFlagAndKeepsTheAnalysisState()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);
        noteVersion.CompleteAnalysis(requiresMilestoneReview: true);

        noteVersion.ConcludeMilestoneReview();

        Assert.False(noteVersion.RequiresMilestoneReview);
        Assert.Equal(AnalysisStatus.Completed, noteVersion.AnalysisStatus);
        Assert.False(noteVersion.NeedsReanalysis);
    }

    [Fact]
    public void ConcludeMilestoneReview_NotUnderReview_Throws()
    {
        NoteVersion noteVersion = Version();
        noteVersion.StartAnalysis(StartedAt);
        noteVersion.CompleteAnalysis();

        Assert.Throws<DomainException>(() => noteVersion.ConcludeMilestoneReview());
        Assert.Throws<DomainException>(() => Version().ConcludeMilestoneReview());
    }
}
