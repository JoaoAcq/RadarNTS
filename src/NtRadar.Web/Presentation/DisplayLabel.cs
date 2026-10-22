namespace NtRadar.Web.Presentation;

// Como um valor aparece na tela: texto em português, ícone Lucide e tom (a cor nunca vem sozinha)
public sealed record DisplayLabel(string Text, string Icon, Tone Tone);
