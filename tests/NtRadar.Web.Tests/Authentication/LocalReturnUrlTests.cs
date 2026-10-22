using NtRadar.Web.Authentication;

namespace NtRadar.Web.Tests.Authentication;

// Proteção contra open redirect: só caminhos locais são aceitos; o resto vira a home
public class LocalReturnUrlTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/perfil")]
    [InlineData("/notas?categoria=nfe#topo")]
    public void LocalPath_IsKept(string url)
    {
        Assert.Equal(url, LocalReturnUrl.Normalize(url));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("perfil")]
    [InlineData("https://malicioso.example/")]
    [InlineData("http://localhost/perfil")]
    [InlineData("//malicioso.example")]
    [InlineData("/\\malicioso.example")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/\r\nSet-Cookie: x=1")]
    [InlineData("/\tmalicioso")]
    public void NonLocalOrInvalid_ReturnsHome(string? url)
    {
        Assert.Equal("/", LocalReturnUrl.Normalize(url));
    }
}
