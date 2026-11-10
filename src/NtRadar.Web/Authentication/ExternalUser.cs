namespace NtRadar.Web.Authentication;

// Dados mínimos do usuário no provedor externo (F-001); Email só quando o provedor o marca como verificado
public sealed record ExternalUser(string Id, string? Email, string? Name);
