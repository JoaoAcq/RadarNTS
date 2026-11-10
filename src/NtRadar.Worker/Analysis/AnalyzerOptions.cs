using NtRadar.Application.Features.Analysis;

namespace NtRadar.Worker.Analysis;

// Configuração da análise por IA no Worker (seção "Analyzer", T-303); TimeSpan no formato "hh:mm:ss"
// A análise roda logo depois de cada execução da coleta (mesmo intervalo, Collector:Interval), então só acontece
// com a coleta ligada; o tempo máximo de download do PDF é o da coleta (Collector:PdfTimeout)
public sealed class AnalyzerOptions
{
    public const string SectionName = "Analyzer";

    // Liga a análise. Sem valor configurado, fica ligada só quando há NoteAnalyzer:ApiKey (user-secrets em dev,
    // variável de ambiente NoteAnalyzer__ApiKey no Docker); resolvido no AddWorker. Sem chave nada chama a IA
    public bool? Enabled { get; set; }

    // Versões analisadas no máximo por execução: com a coleta a cada 6 h, 5 por execução = 20 chamadas por dia,
    // bem abaixo da cota diária da camada gratuita do provedor
    public int MaxVersionsPerRun { get; set; } = 5;

    // Intervalo da análise entre as coletas (opcional). Sem valor, a análise roda só depois de cada coleta; com valor,
    // também roda sozinha nesse intervalo, para esvaziar a fila sem esperar a próxima coleta. O limite do provedor
    // (RateLimited + Retry-After) continua valendo, então um intervalo curto não estoura a cota: só adia a análise
    public TimeSpan? Interval { get; set; }

    // Análise em andamento há mais tempo que isso é considerada presa (o processo caiu no meio) e volta a Pending;
    // a recuperação roda depois de cada coleta mesmo com a análise desligada (T-304)
    public TimeSpan StuckAfter { get; set; } = TimeSpan.FromMinutes(30);

    // Tentativas de análise de uma versão antes de uma falha transitória (ou análise presa) virar Failed; uma versão
    // Failed só volta à fila por revisão do PDF ou pedido de reanálise
    public int MaxAttempts { get; set; } = AnalysisRunOptions.DefaultMaxAttempts;
}
