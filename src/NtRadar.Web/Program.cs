using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NtRadar.Application;
using NtRadar.Application.Interfaces;
using NtRadar.Infrastructure;
using NtRadar.Web.Authentication;
using NtRadar.Web.Components;
using NtRadar.Web.Hosting;
using NtRadar.Web.Presentation;
using NtRadar.Worker;

var builder = WebApplication.CreateBuilder(args);

// Registro de serviços por camada (um método de extensão por camada)
// A Infrastructure já registra o núcleo do Identity (AddIdentityCore, stores, SignInManager, Data Protection)
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Worker:RunInWeb (padrão true, dev local): coleta e análise embutidas na Web. No Docker (D-08) vale false:
// o Worker roda no container próprio (NtRadar.Worker.Host) e a Web não registra o CollectionWorker
builder.Services.AddWorker(runCollectionWorker: !bool.TryParse(builder.Configuration["Worker:RunInWeb"], out bool runInWeb) || runInWeb);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Autenticação por cookie do Identity (T-105, D-06): login e senha; a Web só registra cookies, páginas e o usuário atual
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();
builder.Services.AddScoped<IdentityRedirectManager>();

AuthenticationBuilder authentication = builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme);
authentication.AddIdentityCookies();

// Login com Google e GitHub (F-001): cada provedor só liga com Authentication:<Provedor>:ClientId e ClientSecret
authentication.AddExternalLoginProviders(builder.Configuration);

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = AccountEndpoints.LogoutPath;
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.SlidingExpiration = true;
});

// Cookies:SecureAlways=true (Docker atrás de proxy HTTPS): cookies de login e antiforgery sempre com Secure,
// mesmo que o proxy fale HTTP com a Web. Padrão: acompanha o esquema da requisição (http em dev e nos testes)
builder.Services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
    .Configure<IConfiguration>((options, configuration) => options.Cookie.SecurePolicy = CookieSecurity.Resolve(configuration));
builder.Services.AddAntiforgery();
builder.Services.AddOptions<AntiforgeryOptions>()
    .Configure<IConfiguration>((options, configuration) => options.Cookie.SecurePolicy = CookieSecurity.Resolve(configuration));

builder.Services.AddAuthorization();

// Mensagens do Identity em português (substitui o describer padrão registrado pelo AddIdentityCore)
builder.Services.Replace(ServiceDescriptor.Scoped<IdentityErrorDescriber, PortugueseIdentityErrorDescriber>());

// Usuário logado para os casos de uso da Application
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();

// Detalhe da NT (T-404/T-304): ações de revisão das ilhas interativas, por circuito
builder.Services.AddScoped<INoteReviewActions, ApplicationNoteReviewActions>();

// Meu acompanhamento (T-501): ação da ilha TrackingStatusPicker, por circuito
builder.Services.AddScoped<ITrackingActions, ApplicationTrackingActions>();

// Perfil (T-503): categorias acompanhadas, ação da ilha e da página
builder.Services.AddScoped<IPreferencesActions, ApplicationPreferencesActions>();

builder.Services.AddHealthChecks();

// Apresentação (T-400): contagem regressiva dos marcos pelo relógio injetável
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Countdown>();

// Layout (T-401): status da coleta na barra superior, lido da consulta da Application (T-407).
// O registro "desconhecido" (TryAdd) só vale se nenhuma outra fonte tiver sido registrada antes
builder.Services.AddScoped<ICollectionStatusSource, ApplicationCollectionStatusSource>();
builder.Services.TryAddScoped<ICollectionStatusSource, UnknownCollectionStatusSource>();

// Interface só em português do Brasil: datas, números e mensagens em pt-BR independentemente do navegador
const string PortugueseCulture = "pt-BR";
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.SetDefaultCulture(PortugueseCulture)
        .AddSupportedCultures(PortugueseCulture)
        .AddSupportedUICultures(PortugueseCulture);
    options.RequestCultureProviders.Clear();
});

var app = builder.Build();

// Migrations no startup (T-604): só com Database:MigrateOnStartup=true (Docker Compose)
await DatabaseMigration.MigrateIfEnabledAsync(app.Services, app.Configuration);

// Comando de manutenção (T-206): roda uma vez, imprime o resultado e encerra sem subir o servidor web
if (MaintenanceCommands.IsCleanupRequested(args))
{
    Environment.ExitCode = await MaintenanceCommands.RunCleanupAsync(
        app.Services,
        args,
        Console.Out);
    return;
}

// Comando de manutenção (T-703): junta versões e NTs duplicadas (use --dry-run primeiro); ver docs/MANUTENCAO.md
if (MaintenanceCommands.IsMergeDuplicatesRequested(args))
{
    Environment.ExitCode = await MaintenanceCommands.RunMergeDuplicatesAsync(
        app.Services,
        args,
        Console.Out);
    return;
}

// Dados fictícios de desenvolvimento (só em Development, com connection string; falha vira aviso no log)
await app.SeedDevelopmentDataIfEnabledAsync();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
// Arquivo estático ausente (ex.: fonte não adicionada): 404 simples, sem renderizar a página NotFound
app.UsePlainNotFoundForStaticAssets();
app.UseHttpsRedirection();
app.UseRequestLocalization();

// Guia de estilo /_ui e afins: 404 fora de Development
app.UseDevelopmentOnlyPages();

// Autenticação antes da autorização, e as duas antes do antiforgery (o token é vinculado ao usuário)
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// Health check sempre anônimo, mesmo que uma política global de autorização seja adicionada no futuro
app.MapHealthChecks("/health").AllowAnonymous();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapAccountEndpoints();
app.MapExternalLoginEndpoints();
app.MapThemeEndpoints();

app.Run();

// Exposto para os testes de integração (WebApplicationFactory)
public partial class Program;
