namespace NtRadar.Web.Presentation;

// Situação da coleta vista pela Web (barra superior). Independe da consulta da Application (T-407):
// o ICollectionStatusSource converte o resultado dela para este formato.
// LastRunAt/Succeeded nulos = nenhuma coleta registrada.
public sealed record CollectionStatusView(DateTimeOffset? LastRunAt, bool? Succeeded, bool IsRunning)
{
    public static CollectionStatusView Unknown { get; } = new(null, null, false);
}
