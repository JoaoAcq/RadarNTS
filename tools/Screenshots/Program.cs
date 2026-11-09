// Gera os prints responsivos (T-607). Uso: dotnet run --project tools/Screenshots -- [baseUrl] [email] [senha] [pastaSaida] [idDaNota] [pagina] [--viewport-only | --full-page]
// --viewport-only (padrão, T-608): só a área visível, para os menus fixos não aparecerem no meio da imagem;
// --full-page: página inteira (os menus fixos ficam onde estiverem na rolagem).
// Requer o app rodando e o Microsoft Edge (ou Chrome) instalado; não baixa navegadores.
using Microsoft.Playwright;

bool fullPage = args.Contains("--full-page");
args = args.Where(a => a is not "--full-page" and not "--viewport-only").ToArray();

string baseUrl = args.Length > 0 ? args[0] : "http://localhost:5080";
string email = args.Length > 1 ? args[1] : "prints@exemplo.test";
// Senha: variável de ambiente SCREENSHOTS_PASSWORD (preferida, não fica no histórico do shell); argumento como alternativa
string password = Environment.GetEnvironmentVariable("SCREENSHOTS_PASSWORD") is { Length: > 0 } fromEnv
    ? fromEnv
    : args.Length > 2 ? args[2] : throw new ArgumentException("senha obrigatória: defina SCREENSHOTS_PASSWORD (ou passe como 3º argumento)");
string outDir = args.Length > 3 ? args[3] : Path.Combine("docs", "screenshots");
string? noteId = args.Length > 4 ? args[4] : null;
string? only = args.Length > 5 ? args[5] : null; // opcional: gera só esta página (ex.: detalhe)
Directory.CreateDirectory(outDir);

using var pw = await Playwright.CreateAsync();
IBrowser browser;
try { browser = await pw.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true }); }
catch (PlaywrightException) { browser = await pw.Chromium.LaunchAsync(new() { Channel = "chrome", Headless = true }); }

// Sessão autenticada (cria a conta se ainda não existir).
var authCtx = await browser.NewContextAsync();
var ap = await authCtx.NewPageAsync();
await ap.GotoAsync($"{baseUrl}/Account/Login");
await ap.WaitForSelectorAsync("form.auth-form");
await Task.Delay(1500);
await ap.FillAsync("form.auth-form input[type=email]", email);
await ap.FillAsync("form.auth-form input[type=password]", password);
await ap.ClickAsync("form.auth-form button[type=submit]");
await ap.WaitForLoadStateAsync(LoadState.NetworkIdle);
if (ap.Url.Contains("/Account/Login"))
{
    await ap.GotoAsync($"{baseUrl}/Account/Register");
    await Task.Delay(1500);
    await ap.FillAsync("#register-email", email);
    await ap.FillAsync("#register-password", password);
    await ap.FillAsync("#register-confirm", password);
    await ap.ClickAsync("form.auth-form button[type=submit]");
    await ap.WaitForLoadStateAsync(LoadState.NetworkIdle);
}
var state = await authCtx.StorageStateAsync();
Console.WriteLine($"Após login: {ap.Url}");

// Descobre uma nota com análise se o id não foi informado.
if (noteId is null)
{
    // Só notas com análise concluída, para o print do Detalhe mostrar resumo e marcos
    await ap.GotoAsync($"{baseUrl}/notas?analise=concluida");
    await ap.WaitForLoadStateAsync(LoadState.NetworkIdle);
    await Task.Delay(1500);
    var hrefs = await ap.EvalOnSelectorAllAsync<string[]>("a[href^='/notas/']", "e => e.map(x => x.getAttribute('href'))");
    noteId = hrefs.FirstOrDefault(h => h.Length > "/notas/".Length)?.Split('/').Last();
}
Console.WriteLine($"Nota: {noteId}");

var pages = new (string Name, string Path, bool Auth)[]
{
    ("radar", "/", false), ("notas", "/notas", false), ("detalhe", $"/notas/{noteId}", false),
    ("cronograma", "/cronograma", false), ("perfil", "/perfil", true), ("entrar", "/Account/Login", false),
};
int[] widths = [390, 768, 1440];
foreach (string theme in new[] { "light", "dark" })
foreach (int w in widths)
{
    async Task<IBrowserContext> NewCtx(string? storage) 
    {
        var c = await browser.NewContextAsync(new()
        {
            ViewportSize = new() { Width = w, Height = w >= 1440 ? 900 : 844 },
            StorageState = storage,
            ColorScheme = theme == "dark" ? ColorScheme.Dark : ColorScheme.Light,
        });
        await c.AddCookiesAsync([new() { Name = "radar-theme", Value = theme, Url = baseUrl }]);
        return c;
    }
    var ctx = await NewCtx(state);
    var anon = await NewCtx(null);
    foreach (var (name, path, auth) in pages)
    {
        if (only is not null && name != only) continue;
        var p = await (name == "entrar" ? anon : ctx).NewPageAsync();
        await p.GotoAsync(baseUrl + path);
        await p.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Task.Delay(1500);
        string file = Path.Combine(outDir, $"{name}-{w}-{theme}.png");
        await p.ScreenshotAsync(new() { Path = file, FullPage = fullPage });
        Console.WriteLine($"{file} ({new FileInfo(file).Length / 1024} KB)");
        await p.CloseAsync();
    }
    await ctx.CloseAsync();
    await anon.CloseAsync();
}
await browser.CloseAsync();
