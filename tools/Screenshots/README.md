# Screenshots (T-607)

Console tool (Microsoft.Playwright for .NET) that captures PNGs (viewport only by default, `--full-page` for the whole page) of Radar, Notas, Detalhe, Cronograma, Perfil and Entrar at 390/768/1440 px in light and dark themes, into `docs/screenshots/{page}-{width}-{theme}.png`.
It uses the locally installed Microsoft Edge (fallback: Chrome); it downloads no browser. Not part of NtRadar.slnx.

## Usage
1. Start the app: `ASPNETCORE_ENVIRONMENT=Development Collector__Enabled=false Analyzer__Enabled=false dotnet run --project src/NtRadar.Web --launch-profile http`
2. `dotnet run --project tools/Screenshots -- http://localhost:5080 <email> [password] docs/screenshots [noteId] [page]`
   (noteId: a note with analysis, e.g. "EX 2026.002 v1.01"; page: only one page, e.g. `detalhe`).

## Dev-only test account (local dev DB only)
- E-mail: prints@exemplo.test
- Senha: não versionada. Crie a conta pela página de cadastro com uma senha sua e passe-a pela variável de ambiente `SCREENSHOTS_PASSWORD` (ou como 3º argumento).
The tool logs in with it, or creates it via /Account/Register on first run.

## Capture mode (T-608)
- `--viewport-only` (default): only the visible viewport, so fixed navs (top/bottom bars) are not repeated mid-image. Used for README shots.
- `--full-page`: whole scrollable page. Pass either flag anywhere in the arguments.
