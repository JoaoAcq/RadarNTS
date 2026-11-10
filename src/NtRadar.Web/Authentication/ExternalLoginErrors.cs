namespace NtRadar.Web.Authentication;

// Códigos de erro do login externo na URL do Entrar (?erro=...) e as mensagens mostradas; código desconhecido = sem mensagem
public static class ExternalLoginErrors
{
    public const string Failed = "externo";
    public const string EmailInUse = "email-em-uso";
    public const string MissingEmail = "sem-email";
    public const string NotAllowed = "bloqueado";

    public static string CodeFor(ExternalLoginOutcome outcome) => outcome switch
    {
        ExternalLoginOutcome.EmailInUse => EmailInUse,
        ExternalLoginOutcome.MissingEmail => MissingEmail,
        ExternalLoginOutcome.NotAllowed => NotAllowed,
        _ => Failed,
    };

    public static string? MessageFor(string? code) => code switch
    {
        Failed => "Não foi possível entrar com o provedor externo. Tente novamente.",
        EmailInUse => "Já existe uma conta com este e-mail. Entre com e-mail e senha.",
        MissingEmail => "O provedor não informou um e-mail verificado. Verifique o e-mail na sua conta do provedor ou crie uma conta com senha.",
        NotAllowed => "O login desta conta não está liberado no momento.",
        _ => null,
    };
}
