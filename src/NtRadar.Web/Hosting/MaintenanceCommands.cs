using System.Text;
using NtRadar.Application.Features.Maintenance;

namespace NtRadar.Web.Hosting;

// Comandos de manutenção (T-206): rodam uma vez, imprimem o resultado no console e encerram o processo
// sem subir o servidor web. Documentado em docs/MANUTENCAO.md
public static class MaintenanceCommands
{
    public const string CleanupNonCurrentNotesArgument = "--maintenance:cleanup-non-current-notes";

    public const string DryRunArgument = "--dry-run";

    public const string MergeDuplicateNotesArgument = "--maintenance:merge-duplicate-notes";

    public const string MaxMergesArgument = "--max-merges";

    public const string ForceArgument = "--force";

    public const string MaxDeletionsArgument = "--max-deletions";

    // Código de saída: 0 = tudo executado, sem falhas nem categorias ignoradas; 1 = falha inesperada;
    // 2 = concluído com categoria ignorada ou falha ao apagar alguma NT
    public const int Success = 0;

    public const int Failure = 1;

    public const int PartiallyCompleted = 2;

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

    // Lê --max-deletions N (ou --max-deletions=N) e --force; valor ausente ou inválido lança ArgumentException
    public static NonCurrentNotesCleanupOptions ParseOptions(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        int maxDeletions = NonCurrentNotesCleanupOptions.DefaultMaxDeletions;
        bool force = false;
        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            if (string.Equals(arg, ForceArgument, StringComparison.OrdinalIgnoreCase))
            {
                force = true;
            }
            else if (string.Equals(arg, MaxDeletionsArgument, StringComparison.OrdinalIgnoreCase))
            {
                maxDeletions = ParseMaxDeletions(i + 1 < args.Count ? args[i + 1] : null);
            }
            else if (arg.StartsWith(MaxDeletionsArgument + "=", StringComparison.OrdinalIgnoreCase))
            {
                maxDeletions = ParseMaxDeletions(arg[(MaxDeletionsArgument.Length + 1)..]);
            }
        }

        return new NonCurrentNotesCleanupOptions(maxDeletions, force);
    }

    private static int ParseMaxDeletions(string? value) => ParseCount(MaxDeletionsArgument, value);

    private static int ParseCount(string argument, string? value)
    {
        if (!int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int result))
        {
            throw new ArgumentException($"{argument} exige um número inteiro maior ou igual a zero (recebido: '{value}').");
        }

        return result;
    }

    public static bool IsMergeDuplicatesRequested(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        return args.Any(arg => string.Equals(arg, MergeDuplicateNotesArgument, StringComparison.OrdinalIgnoreCase));
    }

    // Lê --max-merges N (ou --max-merges=N) e --force (T-703); valor ausente ou inválido lança ArgumentException
    public static DuplicateNotesMergeOptions ParseMergeOptions(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        int maxMerges = DuplicateNotesMergeOptions.DefaultMaxMerges;
        bool force = false;
        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            if (string.Equals(arg, ForceArgument, StringComparison.OrdinalIgnoreCase))
            {
                force = true;
            }
            else if (string.Equals(arg, MaxMergesArgument, StringComparison.OrdinalIgnoreCase))
            {
                maxMerges = ParseCount(MaxMergesArgument, i + 1 < args.Count ? args[i + 1] : null);
            }
            else if (arg.StartsWith(MaxMergesArgument + "=", StringComparison.OrdinalIgnoreCase))
            {
                maxMerges = ParseCount(MaxMergesArgument, arg[(MaxMergesArgument.Length + 1)..]);
            }
        }

        return new DuplicateNotesMergeOptions(maxMerges, force);
    }

    // 0 só quando nada foi ignorado nem falhou
    public static int ExitCodeFor(DuplicateNotesMergeSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);

        return summary.HasProblems ? PartiallyCompleted : Success;
    }

    // Executa a junção de duplicatas (T-703) com as opções lidas dos argumentos e imprime o resumo
    public static async Task<int> RunMergeDuplicatesAsync(IServiceProvider services, IReadOnlyList<string> args, TextWriter output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);

        DuplicateNotesMergeOptions options;
        try
        {
            options = ParseMergeOptions(args);
        }
        catch (ArgumentException exception)
        {
            await output.WriteLineAsync($"Argumento inválido: {exception.Message}");
            return Failure;
        }

        try
        {
            await using AsyncServiceScope scope = services.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<DuplicateNotesMergeService>();

            DuplicateNotesMergeSummary summary = await service.RunAsync(IsDryRun(args), options, cancellationToken);
            await output.WriteLineAsync(FormatSummary(summary));
            return ExitCodeFor(summary);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await output.WriteLineAsync($"Falha na junção de duplicatas: {exception.Message}");
            return Failure;
        }
    }

    public static string FormatSummary(DuplicateNotesMergeSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);

        StringBuilder builder = new();
        builder.AppendLine(summary.DryRun
            ? "Junção de duplicatas (DRY RUN: nada foi alterado)"
            : "Junção de duplicatas");

        foreach (CategoryMergeResult category in summary.Categories)
        {
            builder.AppendLine($"- {category.CategoryCode}");
            if (category.Skipped)
            {
                builder.AppendLine($"    ignorada: {category.SkippedReason}");
            }

            builder.AppendLine($"    versões a regravar: {category.PlannedCanonicalizations} (regravadas: {category.Canonicalized})");
            builder.AppendLine($"    versões duplicadas a juntar: {category.PlannedMerges} (juntadas: {category.MergedVersions})");
            builder.AppendLine($"    NTs vazias a apagar: {category.PlannedNoteDeletions} (apagadas: {category.DeletedNotes})");
            foreach (string skipped in category.SkippedMerges)
            {
                builder.AppendLine($"    ignorada: {skipped}");
            }

            if (category.Failed > 0)
            {
                builder.AppendLine($"    falhas: {category.Failed}");
            }

            foreach (string detail in category.Details)
            {
                builder.AppendLine($"      {detail}");
            }
        }

        builder.Append($"Total: {summary.TotalCanonicalized} versões regravadas, {summary.TotalMergedVersions} versões juntadas, {summary.TotalDeletedNotes} NTs apagadas.");
        return builder.ToString();
    }

    // 0 só quando nada foi ignorado nem falhou
    public static int ExitCodeFor(NonCurrentNotesCleanupSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);

        return summary.HasProblems ? PartiallyCompleted : Success;
    }

    // Executa a limpeza com as opções lidas dos argumentos da linha de comando
    public static async Task<int> RunCleanupAsync(IServiceProvider services, IReadOnlyList<string> args, TextWriter output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);

        NonCurrentNotesCleanupOptions options;
        try
        {
            options = ParseOptions(args);
        }
        catch (ArgumentException exception)
        {
            await output.WriteLineAsync($"Argumento inválido: {exception.Message}");
            return Failure;
        }

        return await RunCleanupAsync(services, IsDryRun(args), output, options, cancellationToken);
    }

    // Executa a limpeza num escopo da aplicação já construída e imprime o resumo
    public static Task<int> RunCleanupAsync(IServiceProvider services, bool dryRun, TextWriter output, CancellationToken cancellationToken = default)
    {
        return RunCleanupAsync(services, dryRun, output, null, cancellationToken);
    }

    private static async Task<int> RunCleanupAsync(
        IServiceProvider services,
        bool dryRun,
        TextWriter output,
        NonCurrentNotesCleanupOptions? options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(output);

        try
        {
            await using AsyncServiceScope scope = services.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<NonCurrentNotesCleanupService>();

            NonCurrentNotesCleanupSummary summary = await service.RunAsync(dryRun, options, cancellationToken);
            await output.WriteLineAsync(FormatSummary(summary));
            return ExitCodeFor(summary);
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
                if (category.Candidates.Count > 0)
                {
                    builder.AppendLine($"    candidatas (não apagadas): {string.Join(", ", category.Candidates)}");
                }

                continue;
            }

            builder.AppendLine($"    vigentes no portal: {category.CurrentCount}");
            builder.AppendLine($"    candidatas a apagar: {category.Candidates.Count}");
            builder.AppendLine($"    apagadas: {category.Deleted}");
            foreach (string note in category.SkippedNotes)
            {
                builder.AppendLine($"    ignorada: {note}");
            }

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
