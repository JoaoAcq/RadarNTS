namespace NtRadar.Application.Features.Collection;

// Publicação coletada classificada pela chave; Known é a versão gravada quando Status = KnownVersion
public sealed record PublicationClassification(
    CollectedPublication Publication,
    PublicationKeyStatus Status,
    KnownNoteVersion? Known);
