using NtRadar.Application.Common;
using NtRadar.Application.Features.PersonalTracking;
using NtRadar.Application.Tests.Fakes;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Tests.Features.PersonalTracking;

// Testes do acompanhamento pessoal (T-501)
public class TrackingServiceTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private readonly InMemoryStore _store = new();
    private readonly TrackingService _service;
    private readonly TechnicalNote _note;

    public TrackingServiceTests()
    {
        _service = new TrackingService(_store, _store, _store, TimeProvider.System);
        Category category = _store.SeedCategory();
        _note = TechnicalNote.Create("2026.001", "NT de teste", category.Id);
        _store.Notes.Add(_note);
    }

    [Fact]
    public async Task SetStatusAsync_FirstUse_CreatesTrackingWithStatus()
    {
        await _service.SetStatusAsync(new SetTrackingStatusCommand(UserId, _note.Id, TrackingStatus.InProgress));

        Tracking saved = Assert.Single(_store.Trackings);
        Assert.Equal(UserId, saved.UserId);
        Assert.Equal(_note.Id, saved.TechnicalNoteId);
        Assert.Equal(TrackingStatus.InProgress, saved.Status);
        Assert.Equal(1, _store.SaveCount);
    }

    [Fact]
    public async Task SetStatusAsync_ExistingTracking_ChangesStatusWithoutDuplicating()
    {
        await _service.SetStatusAsync(new SetTrackingStatusCommand(UserId, _note.Id, TrackingStatus.InProgress));

        await _service.SetStatusAsync(new SetTrackingStatusCommand(UserId, _note.Id, TrackingStatus.Implemented));

        Assert.Equal(TrackingStatus.Implemented, Assert.Single(_store.Trackings).Status);
    }

    [Fact]
    public async Task SetStatusAsync_OtherUser_KeepsTrackingsIndependent()
    {
        Guid other = Guid.NewGuid();
        await _service.SetStatusAsync(new SetTrackingStatusCommand(UserId, _note.Id, TrackingStatus.Implemented));
        await _service.SetStatusAsync(new SetTrackingStatusCommand(other, _note.Id, TrackingStatus.NotApplicable));

        Assert.Equal(2, _store.Trackings.Count);
        Assert.Equal(TrackingStatus.Implemented, _store.Trackings.Single(t => t.UserId == UserId).Status);
    }

    [Fact]
    public async Task SetStatusAsync_UnknownNote_ThrowsNotFoundAndSavesNothing()
    {
        await Assert.ThrowsAsync<NotFoundException>(
            () => _service.SetStatusAsync(new SetTrackingStatusCommand(UserId, Guid.NewGuid(), TrackingStatus.InProgress)));

        Assert.Empty(_store.Trackings);
        Assert.Equal(0, _store.SaveCount);
    }

    [Fact]
    public async Task SetStatusAsync_EmptyUser_ThrowsDomainException()
    {
        await Assert.ThrowsAsync<DomainException>(
            () => _service.SetStatusAsync(new SetTrackingStatusCommand(Guid.Empty, _note.Id, TrackingStatus.InProgress)));

        Assert.Equal(0, _store.SaveCount);
    }

    [Fact]
    public async Task SetStatusAsync_UndefinedStatus_ThrowsDomainException()
    {
        await Assert.ThrowsAsync<DomainException>(
            () => _service.SetStatusAsync(new SetTrackingStatusCommand(UserId, _note.Id, (TrackingStatus)99)));

        Assert.Empty(_store.Trackings);
    }

    [Fact]
    public async Task SetStatusAsync_RaceOnFirstUse_ReloadsAndAppliesStatusToTheExistingTracking()
    {
        // Outra sessão do mesmo usuário cria o acompanhamento entre a leitura e a gravação
        _store.ConcurrentWritesAt[1] = () => _store.Trackings.Add(Tracking.Create(UserId, _note.Id));
        _store.SaveFailuresAt[1] = new ConflictException(ConflictMessages.Generic);

        await _service.SetStatusAsync(new SetTrackingStatusCommand(UserId, _note.Id, TrackingStatus.Implemented));

        Assert.Equal(TrackingStatus.Implemented, Assert.Single(_store.Trackings).Status);
    }

    [Fact]
    public async Task SetStatusAsync_PersistentConflict_PropagatesAfterOneRetry()
    {
        _store.SaveFailuresAt[1] = new ConflictException(ConflictMessages.Generic);
        _store.SaveFailuresAt[2] = new ConflictException(ConflictMessages.Generic);

        await Assert.ThrowsAsync<ConflictException>(
            () => _service.SetStatusAsync(new SetTrackingStatusCommand(UserId, _note.Id, TrackingStatus.Implemented)));
    }
}
