namespace NtRadar.Web.Presentation;

// Categoria de documento fiscal conhecida pela Web: código (o mesmo do banco e dos scrapers) e rótulo
public sealed record CategoryLabel(string Code, string Text);
