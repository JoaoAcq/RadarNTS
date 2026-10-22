namespace NtRadar.Application.Common;

// Mensagens de conflito na gravação. As de duplicidade são usadas tanto na pré-checagem dos casos de uso quanto na tradução da violação
// de unicidade do banco (janela de concorrência): o usuário vê o mesmo texto nos dois caminhos
public static class ConflictMessages
{
    public const string TechnicalNoteNumber = "Já existe uma NT com este número nesta categoria.";

    public const string NoteVersion = "Esta versão já está cadastrada para a NT.";

    public const string CategoryCode = "Já existe uma categoria com este código.";

    // T-304: a pessoa tentou promover um marco não verificado que já virou marco
    public const string UnverifiedMilestonePromoted = "Este marco não verificado já foi promovido a marco.";

    // T-304: a tela mostrou uma análise que já foi substituída por uma reanálise
    public const string AnalysisOutdated = "A análise da versão foi refeita; recarregue a página antes de revisar os marcos.";

    // T-305: outra operação gravou a mesma linha entre a leitura e a gravação (token de concorrência)
    public const string ConcurrentChange = "Os dados foram alterados por outra operação. Recarregue e tente de novo.";

    public const string Generic = "Já existe um registro com estes dados.";
}
