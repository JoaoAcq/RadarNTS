using NtRadar.Application.Features.Categories;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// F-002: mesma NT publicada em outro portal (outra categoria), reconhecida por uma versão com o mesmo PDF (hash)
public sealed record RelatedNoteDto(Guid TechnicalNoteId, string Number, CategoryDto Category);
