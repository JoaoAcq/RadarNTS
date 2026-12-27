namespace NtRadar.Web.Presentation;

// Urgência de um marco (plano de telas §2.1): já passou, hoje, até 7 dias, 8 a 30 dias ou mais de 30 dias
public enum CountdownUrgency
{
    Past,
    Today,
    Critical,
    Soon,
    Later
}
