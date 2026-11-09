using NtRadar.Domain.Common;

namespace NtRadar.Domain.Entities;

// Anotação privada de um acompanhamento
public sealed class Annotation : Entity
{
    // Limite de caracteres do texto, o mesmo da tela de referência
    public const int MaxTextLength = 10000;

    // Construtor para o EF Core (T-103)
    private Annotation()
    {
        Text = string.Empty;
    }

    private Annotation(Guid trackingId, string text, DateTimeOffset createdAt)
    {
        TrackingId = trackingId;
        Text = text;
        CreatedAt = createdAt;
    }

    public Guid TrackingId { get; private set; }

    public string Text { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    // Manutenção (T-703): move a anotação para outro acompanhamento (junção de NTs duplicadas), mantendo texto e data
    public void MoveToTracking(Guid trackingId)
    {
        TrackingId = Guard.NotEmpty(trackingId, "Acompanhamento");
    }

    // createdAt vem de quem chama (sem relógio no domínio); o limite vale para o texto já sem espaços nas pontas
    // Gravado em UTC (offset zero): o timestamptz do PostgreSQL/Npgsql exige isso, sem converter no EF
    public static Annotation Create(Guid trackingId, string text, DateTimeOffset createdAt)
    {
        string validText = Guard.MaxLength(Guard.NotBlank(text, "Texto da anotação"), MaxTextLength, "Texto da anotação");

        return new Annotation(
            Guard.NotEmpty(trackingId, "Acompanhamento"),
            validText,
            Guard.NotDefault(createdAt, "Data da anotação").ToUniversalTime());
    }
}
