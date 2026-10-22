using Microsoft.AspNetCore.Identity;
using NtRadar.Web.Authentication;

namespace NtRadar.Web.Tests.Authentication;

// Mensagens do Identity em português, mantendo os códigos originais (usados para tratar erros por código)
public class PortugueseIdentityErrorDescriberTests
{
    private readonly PortugueseIdentityErrorDescriber _describer = new();

    [Fact]
    public void PasswordTooShort_IsTranslatedAndKeepsCode()
    {
        IdentityError error = _describer.PasswordTooShort(8);

        Assert.Equal(nameof(IdentityErrorDescriber.PasswordTooShort), error.Code);
        Assert.Equal("A senha precisa ter pelo menos 8 caracteres.", error.Description);
    }

    [Fact]
    public void DuplicateEmailAndUserName_ShareTheSameMessage()
    {
        // O nome de usuário é o próprio e-mail: as duas mensagens precisam ser iguais para aparecerem uma vez só
        IdentityError email = _describer.DuplicateEmail("a@exemplo.com");
        IdentityError userName = _describer.DuplicateUserName("a@exemplo.com");

        Assert.Equal(nameof(IdentityErrorDescriber.DuplicateEmail), email.Code);
        Assert.Equal(nameof(IdentityErrorDescriber.DuplicateUserName), userName.Code);
        Assert.Equal("Já existe uma conta com este e-mail.", email.Description);
        Assert.Equal(email.Description, userName.Description);
    }

    [Fact]
    public void InvalidEmail_IsTranslated()
    {
        IdentityError error = _describer.InvalidEmail("x");

        Assert.Equal("O e-mail 'x' é inválido.", error.Description);
    }
}
