using NtRadar.Application.Interfaces;

namespace NtRadar.Web.Tests.Support;

// ICurrentUser de mentira: logado (com Id) ou anônimo (null)
public sealed class FakeCurrentUser(Guid? userId) : ICurrentUser
{
    public static FakeCurrentUser Signed() => new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"));

    public static FakeCurrentUser Anonymous() => new(null);

    public Guid? UserId { get; } = userId;
}
