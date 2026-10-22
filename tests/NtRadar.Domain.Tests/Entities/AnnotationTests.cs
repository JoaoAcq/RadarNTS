using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;

namespace NtRadar.Domain.Tests.Entities;

// Testes da entidade Annotation (T-101): texto obrigatório com limite de 10000 caracteres
public class AnnotationTests
{
    private static readonly Guid TrackingId = Guid.NewGuid();
    private static readonly DateTimeOffset CreatedAt = new(2026, 10, 21, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_ValidValues_SetsProperties()
    {
        Annotation annotation = Annotation.Create(TrackingId, "  Revisar o leiaute do grupo X  ", CreatedAt);

        Assert.NotEqual(Guid.Empty, annotation.Id);
        Assert.Equal(TrackingId, annotation.TrackingId);
        Assert.Equal("Revisar o leiaute do grupo X", annotation.Text);
        Assert.Equal(CreatedAt, annotation.CreatedAt);
    }

    [Fact]
    public void Create_TextAtMaxLength_IsAccepted()
    {
        string text = new('a', Annotation.MaxTextLength);

        Assert.Equal(text, Annotation.Create(TrackingId, text, CreatedAt).Text);
    }

    [Fact]
    public void Create_TextAboveMaxLength_Throws()
    {
        string text = new('a', Annotation.MaxTextLength + 1);

        Assert.Throws<DomainException>(() => Annotation.Create(TrackingId, text, CreatedAt));
    }

    [Fact]
    public void MaxTextLength_Is10000()
    {
        Assert.Equal(10000, Annotation.MaxTextLength);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_BlankText_Throws(string? text)
    {
        Assert.Throws<DomainException>(() => Annotation.Create(TrackingId, text!, CreatedAt));
    }

    [Fact]
    public void Create_EmptyTrackingId_Throws()
    {
        Assert.Throws<DomainException>(() => Annotation.Create(Guid.Empty, "Texto", CreatedAt));
    }

    [Fact]
    public void Create_DefaultCreatedAt_Throws()
    {
        Assert.Throws<DomainException>(() => Annotation.Create(TrackingId, "Texto", default));
    }

    // T-104 (pendência da T-103): timestamptz exige offset zero no Npgsql; o domínio normaliza para UTC
    [Fact]
    public void Create_CreatedAtWithOffset_IsNormalizedToUtc()
    {
        DateTimeOffset local = new(2026, 10, 21, 22, 30, 0, TimeSpan.FromHours(-3));

        Annotation annotation = Annotation.Create(TrackingId, "Texto", local);

        Assert.Equal(TimeSpan.Zero, annotation.CreatedAt.Offset);
        Assert.Equal(new DateTimeOffset(2026, 10, 22, 1, 30, 0, TimeSpan.Zero), annotation.CreatedAt);
    }
}
