using NtRadar.Worker.Collection;

namespace NtRadar.Worker.Tests.Collection;

// Decisão da varredura completa diária (D-07): pelo relógio, com tolerância de meio intervalo de execução
public class FullSweepPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Day = TimeSpan.FromHours(24);
    private static readonly TimeSpan SixHours = TimeSpan.FromHours(6);

    [Fact]
    public void IsDue_NeverSwept_IsTrue()
    {
        Assert.True(FullSweepPolicy.IsDue(null, Now, Day, SixHours));
    }

    [Fact]
    public void IsDue_SweptRecently_IsFalse()
    {
        Assert.False(FullSweepPolicy.IsDue(Now - TimeSpan.FromHours(18), Now, Day, SixHours));
    }

    [Fact]
    public void IsDue_AfterFullInterval_IsTrue()
    {
        Assert.True(FullSweepPolicy.IsDue(Now - Day, Now, Day, SixHours));
    }

    [Fact]
    public void IsDue_SlightlyBeforeFullInterval_IsTrueWithinHalfARunInterval()
    {
        // A última varredura rodou alguns minutos depois do tick (atraso inicial, duração da coleta):
        // sem tolerância, a varredura diária escorregaria para o tick seguinte (a cada 30 h)
        Assert.True(FullSweepPolicy.IsDue(Now - Day + TimeSpan.FromMinutes(10), Now, Day, SixHours));
        Assert.False(FullSweepPolicy.IsDue(Now - Day + TimeSpan.FromHours(4), Now, Day, SixHours));
    }
}
