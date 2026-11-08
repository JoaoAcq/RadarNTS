using System.Text;
using NtRadar.Application.Features.Maintenance;

namespace NtRadar.Web.Hosting;

// Comandos de manutenção (T-206): rodam uma vez, imprimem o resultado no console e encerram o processo
// sem subir o servidor web. Documentado em docs/MANUTENCAO.md
public static class MaintenanceCommands
{
    public const string CleanupNonCurrentNotesArgument = "--maintenance:cleanup-non-current-notes";

    public const string DryRunArgument = "--dry-run";

    // Código de saída: 0 = concluído, 1 = falha inesperada
    public const int Success = 0;

    public const int Failure = 1;

    public static bool IsCleanupRequested(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        return args.Any(arg => string.Equals(arg, CleanupNonCurrentNotesArgument, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsDryRun(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        return args.Any(arg => string.Equals(arg, DryRunArgument, StringComparison.OrdinalIgnoreCase));
    }

    // Executa a limpeza num escopo da aplicação já construída e imprime o resumo
    public static async Task<int> RunCleanupAsync(IServiceProvider services, bool dryRun, TextWriter output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(output);

        try
        {
            await using AsyncServiceScope scope = services.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<NonCurrentNotesCleanupService>();

            NonCurrentNotesCleanupSummary summary = await service.RunAsync(dryRun, cancellationToken);
            await output.WriteLineAsync(FormatSummary(summary));
            return Success;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await output.WriteLineAsync($"Falha na limpeza de NTs não vigentes: {exception.Message}");
            return Failure;
        }
    }

    public static string FormatSummary(NonCurrentNotesCleanupSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);

        StringBuilder builder = new();
        builder.AppendLine(summary.DryRun
            ? "Limpeza de NTs não vigentes (DRY RUN: nada foi apagado)"
            : "Limpeza de NTs não vigentes");

        foreach (CategoryCleanupResult category in summary.Categories)
        {
            builder.AppendLine($"- {category.CategoryCode} (fonte {category.SourceName})");
            if (category.Skipped)
            {
                builder.AppendLine($"    ignorada: {category.SkippedReason}");
                continue;
            }

            builder.AppendLine($"    vigentes no portal: {category.CurrentCount}");
            builder.AppendLine($"    candidatas a apagar: {category.Candidates.Count}");
            builder.AppendLine($"    apagadas: {category.Deleted}");
            if (category.Failed > 0)
            {
                builder.AppendLine($"    falhas: {category.Failed}");
            }

            foreach (string number in category.Candidates)
            {
                builder.AppendLine($"      {number}");
            }
        }

        builder.Append($"Total: {summary.TotalCandidates} candidatas, {summary.TotalDeleted} apagadas.");
        return builder.ToString();
    }
}
