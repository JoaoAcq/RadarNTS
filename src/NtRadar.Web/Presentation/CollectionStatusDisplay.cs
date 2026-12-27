namespace NtRadar.Web.Presentation;

// Texto, ícone e tom do indicador de coleta (plano de telas §3.2): verde até 12 h, âmbar depois, vermelho se falhou,
// neutro sem registro; "coletando agora" vence o resultado anterior. A cor sempre vem acompanhada de ícone e texto.
public sealed record CollectionStatusDisplay(CollectionHealth Health, Tone Tone, string Icon, string Text)
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromHours(12);

    public static CollectionStatusDisplay Describe(CollectionStatusView view, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(view);

        if (view.IsRunning)
        {
            return new(CollectionHealth.Running, Tone.Info, "loader-circle", "Coletando agora");
        }

        if (view.Succeeded == false)
        {
            string text = view.LastRunAt is { } failedAt
                ? $"Última coleta falhou {Ago(now - failedAt)}"
                : "Última coleta falhou";
            return new(CollectionHealth.Failed, Tone.Danger, "circle-alert", text);
        }

        if (view.LastRunAt is not { } lastRunAt)
        {
            return new(CollectionHealth.Unknown, Tone.Neutral, "circle", "Coleta sem registro");
        }

        TimeSpan age = now - lastRunAt;
        return age > StaleAfter
            ? new(CollectionHealth.Stale, Tone.Warning, "triangle-alert", $"Última coleta {Ago(age)}")
            : new(CollectionHealth.Healthy, Tone.Success, "circle-check", $"Última coleta {Ago(age)}");
    }

    // "há instantes", "há 25 min", "há 2 h" (até 48 h) e "há 3 dias"; horário no futuro (relógio adiantado) = agora
    private static string Ago(TimeSpan age)
    {
        if (age < TimeSpan.FromMinutes(1))
        {
            return "há instantes";
        }

        if (age < TimeSpan.FromHours(1))
        {
            return $"há {(int)age.TotalMinutes} min";
        }

        if (age < TimeSpan.FromHours(48))
        {
            return $"há {(int)age.TotalHours} h";
        }

        return $"há {(int)age.TotalDays} dias";
    }
}
