using NtRadar.Application.Features.Categories;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Tudo o que a regra MilestoneTimeline precisa para uma NT: todas as versões e todos os marcos delas
// (entidades lidas sem rastreamento: só leitura, nunca alterar nem gravar)
public sealed record NoteMilestoneSource(
    Guid TechnicalNoteId,
    string Number,
    string Title,
    CategoryDto Category,
    IReadOnlyList<NoteVersion> Versions,
    IReadOnlyList<Milestone> Milestones);
