namespace NtRadar.Application.Common;

// Mensagens de duplicidade usadas tanto na pré-checagem dos casos de uso quanto na tradução da violação
// de unicidade do banco (janela de concorrência): o usuário vê o mesmo texto nos dois caminhos
public static class ConflictMessages
{
    public const string TechnicalNoteNumber = "Já existe uma NT com este número nesta categoria.";

    public const string NoteVersion = "Esta versão já está cadastrada para a NT.";

    public const string CategoryCode = "Já existe uma categoria com este código.";

    public const string Generic = "Já existe um registro com estes dados.";
}
