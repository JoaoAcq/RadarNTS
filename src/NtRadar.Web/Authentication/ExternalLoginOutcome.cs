namespace NtRadar.Web.Authentication;

// Resultado do login externo (F-001), ver ExternalLoginEndpoints
public enum ExternalLoginOutcome
{
    SignedIn,
    Created,
    EmailInUse,
    MissingEmail,
    NotAllowed,
    Failed,
}
