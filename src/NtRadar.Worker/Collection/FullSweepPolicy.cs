namespace NtRadar.Worker.Collection;

// Decide se a execução da coleta faz a varredura completa (baixa o PDF de todas as versões conhecidas, D-07)
// Lógica pura sobre o relógio: devida quando nunca houve varredura (ex.: host recém-iniciado) ou quando a última
// tem pelo menos FullSweepInterval. A tolerância de meio intervalo de execução evita que o atraso inicial e a duração
// da coleta empurrem a varredura diária para o tick seguinte (a cada 30 h em vez de 24 h com intervalo de 6 h)
public static class FullSweepPolicy
{
    public static bool IsDue(DateTimeOffset? lastFullSweep, DateTimeOffset now, TimeSpan fullSweepInterval, TimeSpan runInterval)
    {
        if (lastFullSweep is null)
        {
            return true;
        }

        return now - lastFullSweep.Value + (runInterval / 2) >= fullSweepInterval;
    }
}
