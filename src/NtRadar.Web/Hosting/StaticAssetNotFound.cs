using Microsoft.AspNetCore.Diagnostics;

namespace NtRadar.Web.Hosting;

// Arquivo estático ausente (ex.: fonte .woff2 ainda não adicionada) responde um 404 simples e barato:
// sem isso o UseStatusCodePagesWithReExecute renderizaria a página NotFound inteira para cada fonte pedida.
public static class StaticAssetNotFound
{
    private static readonly PathString[] StaticPrefixes = ["/fonts", "/_framework", "/_content"];

    // Deve vir depois de UseStatusCodePagesWithReExecute (que cria a feature desligada aqui)
    public static IApplicationBuilder UsePlainNotFoundForStaticAssets(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (IsStaticAssetRequest(context.Request.Path)
                && context.Features.Get<IStatusCodePagesFeature>() is { } statusCodePages)
            {
                statusCodePages.Enabled = false;
            }

            await next(context);
        });

    // Pastas de arquivos estáticos ou caminho terminando em extensão (as rotas das páginas não têm extensão)
    public static bool IsStaticAssetRequest(PathString path) =>
        StaticPrefixes.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase))
        || Path.HasExtension(path.Value);
}
