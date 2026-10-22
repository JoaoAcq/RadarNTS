using NtRadar.Domain.Enums;

namespace NtRadar.Domain.Tests.Enums;

// Testes dos enums (T-101): valores explícitos a partir de 1, para que 0 (default) seja sempre inválido
public class EnumValuesTests
{
    [Fact]
    public void MilestoneType_HasExplicitValues()
    {
        Assert.Equal(1, (int)MilestoneType.Homologation);
        Assert.Equal(2, (int)MilestoneType.Production);
        Assert.Equal(3, (int)MilestoneType.Mandatory);
    }

    [Fact]
    public void TrackingStatus_HasExplicitValues()
    {
        Assert.Equal(1, (int)TrackingStatus.NotStarted);
        Assert.Equal(2, (int)TrackingStatus.InProgress);
        Assert.Equal(3, (int)TrackingStatus.Implemented);
        Assert.Equal(4, (int)TrackingStatus.NotApplicable);
    }

    [Fact]
    public void AnalysisStatus_HasExplicitValues()
    {
        Assert.Equal(1, (int)AnalysisStatus.Pending);
        Assert.Equal(2, (int)AnalysisStatus.InProgress);
        Assert.Equal(3, (int)AnalysisStatus.Completed);
        Assert.Equal(4, (int)AnalysisStatus.Failed);
    }

    [Fact]
    public void ImpactLevel_HasExplicitValues()
    {
        Assert.Equal(1, (int)ImpactLevel.Low);
        Assert.Equal(2, (int)ImpactLevel.Medium);
        Assert.Equal(3, (int)ImpactLevel.High);
    }

    [Fact]
    public void Enums_DoNotDefineZero()
    {
        Assert.False(Enum.IsDefined((MilestoneType)0));
        Assert.False(Enum.IsDefined((TrackingStatus)0));
        Assert.False(Enum.IsDefined((AnalysisStatus)0));
        Assert.False(Enum.IsDefined((ImpactLevel)0));
    }
}
