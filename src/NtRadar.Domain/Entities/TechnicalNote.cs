using NtRadar.Domain.Common;

namespace NtRadar.Domain.Entities;

// Nota Técnica (ex.: Number "2026.007"); as versões publicadas ficam em NoteVersion
// O formato do número não é validado aqui: cada portal tem o seu e o scraper já o entrega normalizado
public sealed class TechnicalNote : Entity
{
    // Construtor para o EF Core (T-103)
    private TechnicalNote()
    {
        Number = string.Empty;
        Title = string.Empty;
    }

    private TechnicalNote(string number, string title, Guid categoryId)
    {
        Number = number;
        Title = title;
        CategoryId = categoryId;
    }

    public string Number { get; private set; }

    public string Title { get; private set; }

    public Guid CategoryId { get; private set; }

    public static TechnicalNote Create(string number, string title, Guid categoryId)
    {
        return new TechnicalNote(
            Guard.NotBlank(number, "Número da NT"),
            Guard.NotBlank(title, "Título da NT"),
            Guard.NotEmpty(categoryId, "Categoria da NT"));
    }

    // O portal pode corrigir o título entre versões
    public void ChangeTitle(string title)
    {
        Title = Guard.NotBlank(title, "Título da NT");
    }
}
