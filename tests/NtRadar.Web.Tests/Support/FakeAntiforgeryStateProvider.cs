using Microsoft.AspNetCore.Components.Forms;

namespace NtRadar.Web.Tests.Support;

// O bUnit não registra antiforgery: os formulários POST (tema, "Sair") usam <AntiforgeryToken />, que precisa deste provider
public sealed class FakeAntiforgeryStateProvider : AntiforgeryStateProvider
{
    public const string FieldName = "__RequestVerificationToken";
    public const string Token = "token-de-teste";

    public override AntiforgeryRequestToken? GetAntiforgeryToken() => new(Token, FieldName);
}
