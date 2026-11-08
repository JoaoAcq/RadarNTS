namespace NtRadar.Web.Presentation;

// Dias até um marco, pela data de Brasília; recebe TimeProvider para os testes controlarem o relógio
public sealed class Countdown(TimeProvider timeProvider)
{
    private const int CriticalDays = 7;
    private const int SoonDays = 30;

    public DateOnly Today() => BrazilTime.Today(timeProvider);

    public CountdownInfo To(DateOnly date)
    {
        return FromDays(date.DayNumber - Today().DayNumber);
    }

    // Para dias já calculados (DaysUntil dos DTOs da Application), sem depender do relógio
    public static CountdownInfo FromDays(int days) => new(days, TextFor(days), UrgencyFor(days));

    public static Tone ToneFor(CountdownUrgency urgency) => urgency switch
    {
        CountdownUrgency.Today or CountdownUrgency.Critical => Tone.Danger,
        CountdownUrgency.Soon => Tone.Warning,
        _ => Tone.Neutral
    };

    private static string TextFor(int days) => days switch
    {
        0 => "hoje",
        1 => "em 1 dia",
        -1 => "há 1 dia",
        > 0 => $"em {days} dias",
        _ => $"há {-days} dias"
    };

    private static CountdownUrgency UrgencyFor(int days) => days switch
    {
        < 0 => CountdownUrgency.Past,
        0 => CountdownUrgency.Today,
        <= CriticalDays => CountdownUrgency.Critical,
        <= SoonDays => CountdownUrgency.Soon,
        _ => CountdownUrgency.Later
    };
}
