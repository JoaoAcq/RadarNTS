namespace NtRadar.Web.Presentation;

// Estado do indicador de coleta: Healthy até 12 h, Stale depois disso, Failed se a última falhou
public enum CollectionHealth
{
    Unknown,
    Running,
    Healthy,
    Stale,
    Failed
}
