using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NtRadar.Application.Features.TechnicalNotes.Queries;
using NtRadar.Application.Common;
using NtRadar.Application.Features.Analysis;
using NtRadar.Domain.Common;
using NtRadar.Domain.Enums;
using NtRadar.Web.Presentation;
using NtRadar.Web.Tests.Support;

namespace NtRadar.Web.Tests.Presentation;

// Mensagens de erro das ações de revisão, filtro de links externos, rótulos dos grupos e a guarda de autenticação
public class ReviewPresentationTests
{
    [Fact]
    public void ReviewErrorMessage_Conflict_AlwaysAsksToReload()
    {
        string? withoutHint = ReviewErrorMessage.For(new ConflictException("Já existe.", ConflictReason.Outdated));
        string? withHint = ReviewErrorMessage.For(new ConflictException(ConflictMessages.AnalysisOutdated, ConflictReason.Outdated));

        Assert.Contains("Recarregue a página", withoutHint);
        Assert.Equal(ConflictMessages.AnalysisOutdated, withHint);
    }

    [Fact]
    public void ReviewErrorMessage_NotFoundAndDomain_ShowTheirOwnPortugueseMessage()
    {
        Assert.Equal("Versão não encontrada.", ReviewErrorMessage.For(new NotFoundException("Versão não encontrada.")));
        Assert.Equal("Regra violada.", ReviewErrorMessage.For(new DomainException("Regra violada.")));
    }

    [Fact]
    public void ReviewErrorMessage_UnexpectedError_ReturnsNullSoTheScreenShowsTheGenericText()
    {
        Assert.Null(ReviewErrorMessage.For(new InvalidOperationException("detalhe técnico")));
    }

    [Theory]
    [InlineData("https://exemplo.gov.br/a", true)]
    [InlineData("http://exemplo.gov.br/a", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("ftp://exemplo.gov.br/a", false)]
    [InlineData("data:text/html,x", false)]
    [InlineData("file:///c:/segredo.txt", false)]
    public void ExternalLink_AllowsOnlyHttpAndHttps(string url, bool expected)
    {
        Assert.Equal(expected, ExternalLink.IsSafe(new Uri(url)));
    }

    [Fact]
    public void ExternalLink_NullOrRelative_IsNotSafe()
    {
        Assert.False(ExternalLink.IsSafe(null));
        Assert.False(ExternalLink.IsSafe(new Uri("/relativo", UriKind.Relative)));
    }

    [Fact]
    public void DeveloperChangeLabels_EveryKindHasATitleAndOtherComesLast()
    {
        foreach (DeveloperChangeKind kind in Enum.GetValues<DeveloperChangeKind>())
        {
            Assert.Contains(kind, DeveloperChangeLabels.DisplayOrder);
            Assert.False(string.IsNullOrWhiteSpace(DeveloperChangeLabels.Title(kind)));
        }

        Assert.Equal(DeveloperChangeKind.Other, DeveloperChangeLabels.DisplayOrder[^1]);
    }

    [Fact]
    public async Task ApplicationNoteReviewActions_Anonymous_IsRefusedBeforeTouchingAnyService()
    {
        // Sem nenhum serviço registrado: se tentasse resolver a Application, falharia com outro erro
        ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
        var actions = new ApplicationNoteReviewActions(provider.GetRequiredService<IServiceScopeFactory>(), FakeCurrentUser.Anonymous());

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => actions.ConcludeMilestoneReviewAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => actions.RequeueFailedAnalysisAsync(Guid.NewGuid()));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            actions.CorrectMilestoneAsync(new(Guid.NewGuid(), new DateOnly(2026, 1, 1), MilestoneType.Production, "x")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            actions.PromoteUnverifiedMilestoneAsync(new(Guid.NewGuid(), Guid.NewGuid(), 0, new DateOnly(2026, 1, 1), MilestoneType.Production, "x")));
    }

    // As ilhas InteractiveServer recebem estes valores como parâmetros, serializados em JSON pelo Blazor:
    // precisam ir e voltar sem perder nada (inclusive o PromotedMilestoneId opcional)
    [Fact]
    public void IslandParameters_SurviveJsonRoundTrip()
    {
        IReadOnlyList<MilestoneDetailDto> milestones =
            [NoteDetailTestData.Milestone(corrected: true), NoteDetailTestData.Milestone(MilestoneType.Mandatory, effective: false, daysUntil: -4)];
        IReadOnlyList<UnverifiedMilestone> unverified =
            [NoteDetailTestData.Unverified(), NoteDetailTestData.Unverified(promotedId: Guid.NewGuid())];

        var options = new JsonSerializerOptions();
        var milestonesBack = JsonSerializer.Deserialize<IReadOnlyList<MilestoneDetailDto>>(JsonSerializer.Serialize(milestones, options), options);
        var unverifiedBack = JsonSerializer.Deserialize<IReadOnlyList<UnverifiedMilestone>>(JsonSerializer.Serialize(unverified, options), options);

        Assert.Equal(milestones, milestonesBack);
        Assert.Equal(unverified, unverifiedBack);
    }
}
