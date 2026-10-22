namespace NtRadar.Web.Hosting;

// Páginas de apoio ao desenvolvimento (ex.: guia de estilo /_ui) que não podem existir fora de Development.
// O Router do Blazor descobre todas as páginas do assembly; por isso o bloqueio é feito no pipeline HTTP.
public static class DevelopmentOnlyPages
{
    public const string UiShowcasePath = "/_ui";

    private static readonly PathString[] Paths = [UiShowcasePath];

    // Fora de Development, responde 404 (a página NotFound é renderizada pelo UseStatusCodePagesWithReExecute)
    public static IApplicationBuilder UseDevelopmentOnlyPages(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            return app;
        }

        return app.Use(async (context, next) =>
        {
            if (Paths.Any(path => context.Request.Path.StartsWithSegments(path, StringComparison.OrdinalIgnoreCase)))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            await next(context);
        });
    }
}
