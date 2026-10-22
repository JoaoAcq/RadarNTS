namespace NtRadar.Application.Features.Analysis;

// Documento citado pela NT (manual, pacote de schemas, outra NT); Url só quando for http(s) absoluta
public sealed record DocumentationReference(string Title, string? Description, Uri? Url);
