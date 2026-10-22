using Microsoft.AspNetCore.Identity;

namespace NtRadar.Web.Authentication;

// Mensagens do ASP.NET Core Identity em português (exibidas no cadastro); os códigos continuam os originais
// O nome de usuário é o próprio e-mail, então os textos falam sempre em "e-mail"
public sealed class PortugueseIdentityErrorDescriber : IdentityErrorDescriber
{
    private const string DuplicateAccountMessage = "Já existe uma conta com este e-mail.";

    public override IdentityError DefaultError() =>
        Error(nameof(DefaultError), "Ocorreu um erro inesperado. Tente novamente.");

    public override IdentityError ConcurrencyFailure() =>
        Error(nameof(ConcurrencyFailure), "Os dados foram alterados por outra operação. Recarregue a página e tente novamente.");

    public override IdentityError PasswordMismatch() =>
        Error(nameof(PasswordMismatch), "Senha incorreta.");

    public override IdentityError InvalidToken() =>
        Error(nameof(InvalidToken), "O link usado é inválido ou expirou.");

    public override IdentityError InvalidUserName(string? userName) =>
        Error(nameof(InvalidUserName), $"O e-mail '{userName}' é inválido.");

    public override IdentityError InvalidEmail(string? email) =>
        Error(nameof(InvalidEmail), $"O e-mail '{email}' é inválido.");

    public override IdentityError DuplicateUserName(string userName) =>
        Error(nameof(DuplicateUserName), DuplicateAccountMessage);

    public override IdentityError DuplicateEmail(string email) =>
        Error(nameof(DuplicateEmail), DuplicateAccountMessage);

    public override IdentityError UserAlreadyHasPassword() =>
        Error(nameof(UserAlreadyHasPassword), "A conta já tem uma senha definida.");

    public override IdentityError UserLockoutNotEnabled() =>
        Error(nameof(UserLockoutNotEnabled), "O bloqueio por tentativas não está habilitado para esta conta.");

    public override IdentityError PasswordTooShort(int length) =>
        Error(nameof(PasswordTooShort), $"A senha precisa ter pelo menos {length} caracteres.");

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) =>
        Error(nameof(PasswordRequiresUniqueChars), $"A senha precisa ter pelo menos {uniqueChars} caracteres diferentes.");

    public override IdentityError PasswordRequiresNonAlphanumeric() =>
        Error(nameof(PasswordRequiresNonAlphanumeric), "A senha precisa ter pelo menos um caractere especial.");

    public override IdentityError PasswordRequiresDigit() =>
        Error(nameof(PasswordRequiresDigit), "A senha precisa ter pelo menos um dígito (0-9).");

    public override IdentityError PasswordRequiresLower() =>
        Error(nameof(PasswordRequiresLower), "A senha precisa ter pelo menos uma letra minúscula (a-z).");

    public override IdentityError PasswordRequiresUpper() =>
        Error(nameof(PasswordRequiresUpper), "A senha precisa ter pelo menos uma letra maiúscula (A-Z).");

    private static IdentityError Error(string code, string description) =>
        new() { Code = code, Description = description };
}
