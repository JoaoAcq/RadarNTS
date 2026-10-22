using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Domain.Tests.Entities;

// Testes da entidade Tracking (T-101): acompanhamento pessoal com 4 estados
public class TrackingTests
{
    [Fact]
    public void Create_ValidIds_StartsAsNotStarted()
    {
        Guid userId = Guid.NewGuid();
        Guid noteId = Guid.NewGuid();

        Tracking tracking = Tracking.Create(userId, noteId);

        Assert.NotEqual(Guid.Empty, tracking.Id);
        Assert.Equal(userId, tracking.UserId);
        Assert.Equal(noteId, tracking.TechnicalNoteId);
        Assert.Equal(TrackingStatus.NotStarted, tracking.Status);
    }

    [Fact]
    public void Create_EmptyUserId_Throws()
    {
        Assert.Throws<DomainException>(() => Tracking.Create(Guid.Empty, Guid.NewGuid()));
    }

    [Fact]
    public void Create_EmptyTechnicalNoteId_Throws()
    {
        Assert.Throws<DomainException>(() => Tracking.Create(Guid.NewGuid(), Guid.Empty));
    }

    [Theory]
    [InlineData(TrackingStatus.InProgress)]
    [InlineData(TrackingStatus.Implemented)]
    [InlineData(TrackingStatus.NotApplicable)]
    [InlineData(TrackingStatus.NotStarted)]
    public void ChangeStatus_DefinedStatus_UpdatesStatus(TrackingStatus status)
    {
        Tracking tracking = Tracking.Create(Guid.NewGuid(), Guid.NewGuid());
        tracking.ChangeStatus(TrackingStatus.Implemented);

        tracking.ChangeStatus(status);

        Assert.Equal(status, tracking.Status);
    }

    [Fact]
    public void ChangeStatus_UndefinedStatus_ThrowsAndKeepsStatus()
    {
        Tracking tracking = Tracking.Create(Guid.NewGuid(), Guid.NewGuid());

        Assert.Throws<DomainException>(() => tracking.ChangeStatus((TrackingStatus)0));
        Assert.Equal(TrackingStatus.NotStarted, tracking.Status);
    }
}
