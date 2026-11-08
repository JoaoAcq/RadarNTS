using Microsoft.Extensions.Time.Testing;
using NtRadar.Application.Common;
using NtRadar.Application.Features.PersonalTracking;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Tests.Fakes;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Application.Tests.Features.PersonalTracking;

// Testes das anotações privadas (T-502)
public class AnnotationServiceTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 11, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly InMemoryStore _store = new();
    private readonly TrackingService _service;
    private readonly TechnicalNote _note;

    public AnnotationServiceTests()
    {
        _service = new TrackingService(_store, _store, _store, new FakeTimeProvider(Now));
        Category category = _store.SeedCategory();
        _note = TechnicalNote.Create("2026.001", "NT de teste", category.Id);
        _store.Notes.Add(_note);
    }

    [Fact]
    public async Task AddAnnotationAsync_NoTracking_CreatesNotStartedTrackingAndAnnotation()
    {
        AnnotationDto result = await Add(UserId, "  Falar com o time fiscal  ");

        Tracking tracking = Assert.Single(_store.Trackings);
        Assert.Equal(TrackingStatus.NotStarted, tracking.Status);
        Annotation saved = Assert.Single(_store.Annotations);
        Assert.Equal(tracking.Id, saved.TrackingId);
        Assert.Equal("Falar com o time fiscal", saved.Text);
        Assert.Equal(Now, saved.CreatedAt);
        Assert.Equal((saved.Id, saved.Text, saved.CreatedAt), (result.Id, result.Text, result.CreatedAt));
    }

    [Fact]
    public async Task AddAnnotationAsync_ExistingTracking_KeepsStatusAndReusesIt()
    {
        await _service.SetStatusAsync(new SetTrackingStatusCommand(UserId, _note.Id, TrackingStatus.Implemented));

        await Add(UserId, "primeira");
        await Add(UserId, "segunda");

        Tracking tracking = Assert.Single(_store.Trackings);
        Assert.Equal(TrackingStatus.Implemented, tracking.Status);
        Assert.Equal(2, _store.Annotations.Count);
        Assert.All(_store.Annotations, annotation => Assert.Equal(tracking.Id, annotation.TrackingId));
    }

    [Fact]
    public async Task AddAnnotationAsync_BlankText_ThrowsDomainExceptionAndSavesNothing()
    {
        await Assert.ThrowsAsync<DomainException>(() => Add(UserId, "   "));

        Assert.Empty(_store.Annotations);
        Assert.Empty(_store.Trackings);
        Assert.Equal(0, _store.SaveCount);
    }

    [Fact]
    public async Task AddAnnotationAsync_TextOverLimit_ThrowsDomainException()
    {
        await Assert.ThrowsAsync<DomainException>(() => Add(UserId, new string('a', Annotation.MaxTextLength + 1)));

        Assert.Empty(_store.Annotations);
        Assert.Empty(_store.Trackings);
    }

    [Fact]
    public async Task AddAnnotationAsync_TextAtLimit_Saves()
    {
        await Add(UserId, new string('a', Annotation.MaxTextLength));

        Assert.Single(_store.Annotations);
    }

    [Fact]
    public async Task AddAnnotationAsync_EmptyUser_ThrowsDomainException()
    {
        await Assert.ThrowsAsync<DomainException>(() => Add(Guid.Empty, "texto"));

        Assert.Equal(0, _store.SaveCount);
    }

    [Fact]
    public async Task AddAnnotationAsync_UnknownNote_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(
            () => _service.AddAnnotationAsync(new AddAnnotationCommand(UserId, Guid.NewGuid(), "texto")));

        Assert.Empty(_store.Annotations);
    }

    [Fact]
    public async Task AddAnnotationAsync_RaceOnFirstUse_ReusesTheTrackingCreatedByTheOtherSession()
    {
        _store.ConcurrentWritesAt[1] = () => _store.Trackings.Add(Tracking.Create(UserId, _note.Id));
        _store.SaveFailuresAt[1] = new ConflictException(ConflictMessages.Generic);

        await Add(UserId, "texto");

        Assert.Single(_store.Trackings);
        Assert.Single(_store.Annotations);
    }

    [Fact]
    public async Task DeleteAnnotationAsync_Owner_RemovesIt()
    {
        AnnotationDto first = await Add(UserId, "a apagar");
        await Add(UserId, "fica");

        await _service.DeleteAnnotationAsync(new DeleteAnnotationCommand(UserId, first.Id));

        Assert.Equal("fica", Assert.Single(_store.Annotations).Text);
    }

    [Fact]
    public async Task DeleteAnnotationAsync_OtherUsersAnnotation_ThrowsNotFoundAndKeepsIt()
    {
        Guid other = Guid.NewGuid();
        AnnotationDto theirs = await Add(other, "privada");

        NotFoundException exception = await Assert.ThrowsAsync<NotFoundException>(
            () => _service.DeleteAnnotationAsync(new DeleteAnnotationCommand(UserId, theirs.Id)));

        Assert.Single(_store.Annotations);

        // Mesma resposta de uma anotação que não existe: não revela que ela existe
        NotFoundException missing = await Assert.ThrowsAsync<NotFoundException>(
            () => _service.DeleteAnnotationAsync(new DeleteAnnotationCommand(UserId, Guid.NewGuid())));
        Assert.Equal(missing.Message, exception.Message);
    }

    [Fact]
    public async Task DeleteAnnotationAsync_EmptyUser_ThrowsDomainException()
    {
        await Assert.ThrowsAsync<DomainException>(
            () => _service.DeleteAnnotationAsync(new DeleteAnnotationCommand(Guid.Empty, Guid.NewGuid())));
    }

    [Fact]
    public async Task Annotations_AreIsolatedBetweenUsers()
    {
        Guid other = Guid.NewGuid();
        await Add(UserId, "minha");
        AnnotationDto theirs = await Add(other, "dele");

        Assert.Equal(2, _store.Trackings.Count);
        Annotation mine = _store.Annotations.Single(a => a.Text == "minha");
        Annotation his = _store.Annotations.Single(a => a.Text == "dele");
        Assert.Equal(UserId, _store.Trackings.Single(t => t.Id == mine.TrackingId).UserId);
        Assert.Equal(other, _store.Trackings.Single(t => t.Id == his.TrackingId).UserId);

        await _service.DeleteAnnotationAsync(new DeleteAnnotationCommand(other, theirs.Id));
        Assert.Equal("minha", Assert.Single(_store.Annotations).Text);
    }

    private Task<AnnotationDto> Add(Guid userId, string text) =>
        _service.AddAnnotationAsync(new AddAnnotationCommand(userId, _note.Id, text));
}
