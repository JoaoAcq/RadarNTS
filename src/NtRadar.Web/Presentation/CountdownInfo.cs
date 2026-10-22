namespace NtRadar.Web.Presentation;

// Resultado da contagem: dias (negativo = passado), texto ("em 13 dias", "hoje", "há 3 dias") e urgência
public readonly record struct CountdownInfo(int Days, string Text, CountdownUrgency Urgency)
{
    public Tone Tone => Countdown.ToneFor(Urgency);
}
