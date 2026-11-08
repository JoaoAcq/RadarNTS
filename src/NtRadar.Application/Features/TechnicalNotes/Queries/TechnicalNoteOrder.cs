namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Ordenação da lista de NTs. Recent: versão mais recente publicada primeiro (empate pelo número);
// Number: número em ordem crescente. "Próximos prazos" depende dos marcos vigentes (regra em memória) e fica para depois
public enum TechnicalNoteOrder
{
    Recent = 1,
    Number = 2
}
