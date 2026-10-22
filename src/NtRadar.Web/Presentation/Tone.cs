namespace NtRadar.Web.Presentation;

// Tom visual de badges e destaques; cada um corresponde a um par de tokens --color-<tom> / --color-<tom>-soft.
// Os três últimos são dos tipos de marco (--color-milestone-<tipo>): Obrigatoriedade usa âmbar escuro,
// diferente do Warning, que fica reservado para prazos próximos.
public enum Tone
{
    Neutral,
    Primary,
    Accent,
    Info,
    Success,
    Warning,
    Danger,
    Homologation,
    Production,
    Mandatory
}
