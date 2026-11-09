using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Domain.Tests.Entities;

// Operações de domínio usadas pela junção de duplicatas (T-703)
public class MergeSupportTests
{
    private const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private static NoteVersion StoredVersion(string? stored)
    {
        NoteVersion version = NoteVersion.Create(Guid.NewGuid(), "1.00", new DateOnly(2026, 1, 1), new Uri("https://example.com/a.pdf"), Hash);
        typeof(NoteVersion).GetProperty(nameof(NoteVersion.Version))!.SetValue(version, stored);
        return version;
    }

    [Theory]
    [InlineData("1.0", "1.00")]
    [InlineData("v1.00", "1.00")]
    [InlineData("1.02B", "1.02b")]
    public void NormalizeVersion_NonCanonical_SetsCanonicalAndReturnsTrue(string stored, string expected)
    {
        NoteVersion version = StoredVersion(stored);
        AnalysisStatus status = version.AnalysisStatus;

        Assert.True(version.NormalizeVersion());

        Assert.Equal(expected, version.Version);
        Assert.Equal(Hash, version.PdfSha256);
        Assert.Equal(status, version.AnalysisStatus);
        Assert.False(version.NeedsReanalysis);
    }

    [Fact]
    public void NormalizeVersion_AlreadyCanonical_ReturnsFalse()
    {
        NoteVersion version = StoredVersion("1.00");

        Assert.False(version.NormalizeVersion());
        Assert.Equal("1.00", version.Version);
    }

    [Fact]
    public void Milestone_MoveToVersion_ChangesVersionAndRejectsEmpty()
    {
        Milestone milestone = Milestone.Create(Guid.NewGuid(), new DateOnly(2026, 1, 1), MilestoneType.Mandatory, "m", null);
        Guid target = Guid.NewGuid();

        milestone.MoveToVersion(target);

        Assert.Equal(target, milestone.NoteVersionId);
        Assert.ThrowsAny<Exception>(() => milestone.MoveToVersion(Guid.Empty));
    }

    [Fact]
    public void Tracking_MoveToNote_ChangesNoteAndKeepsStatus()
    {
        Tracking tracking = Tracking.Create(Guid.NewGuid(), Guid.NewGuid());
        tracking.ChangeStatus(TrackingStatus.Implemented);
        Guid target = Guid.NewGuid();

        tracking.MoveToNote(target);

        Assert.Equal(target, tracking.TechnicalNoteId);
        Assert.Equal(TrackingStatus.Implemented, tracking.Status);
        Assert.ThrowsAny<Exception>(() => tracking.MoveToNote(Guid.Empty));
    }

    [Fact]
    public void Annotation_MoveToTracking_ChangesTrackingAndKeepsText()
    {
        Annotation annotation = Annotation.Create(Guid.NewGuid(), "texto", DateTimeOffset.UtcNow);
        Guid target = Guid.NewGuid();

        annotation.MoveToTracking(target);

        Assert.Equal(target, annotation.TrackingId);
        Assert.Equal("texto", annotation.Text);
        Assert.ThrowsAny<Exception>(() => annotation.MoveToTracking(Guid.Empty));
    }
}
