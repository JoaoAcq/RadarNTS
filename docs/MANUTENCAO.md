# Manutenção

Comandos de manutenção rodam uma vez, imprimem o resultado no console e encerram, sem subir o servidor web
nem o Worker. Usam a mesma configuração da aplicação (connection string em user-secrets ou na variável
`ConnectionStrings__Default`).

## Limpar NTs não vigentes (T-206)

O coletor guarda apenas as NTs da seção **"Documentos vigentes"** do portal. Este comando remove do banco as NTs
que já foram coletadas, mas não estão mais na listagem vigente.

Como funciona:

1. Para cada fonte (scraper), lê a lista vigente atual (categoria + número).
2. Compara com as NTs gravadas da mesma categoria. São candidatas as que **não** estão na lista vigente e cujo
   número **não** começa com `EX ` (exemplos de desenvolvimento, sempre preservados).
3. Se um scraper falhar ou devolver a listagem vazia, a categoria inteira é ignorada: nunca se apaga com base
   numa listagem falha.
4. Cada NT candidata é apagada em ordem segura para as chaves estrangeiras (anotações, acompanhamentos, marcos,
   análises, versões e a NT), num único `SaveChanges` por NT. A falha de uma NT não interrompe as demais.

O resumo impresso traz, por categoria, quantas NTs estão vigentes no portal, quantas são candidatas, quantas
foram apagadas e a lista dos números candidatos. O mesmo é registrado no log.

### Simular (não apaga nada)

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project src/NtRadar.Web --no-launch-profile -- --maintenance:cleanup-non-current-notes --dry-run
```

### Apagar de verdade

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project src/NtRadar.Web --no-launch-profile -- --maintenance:cleanup-non-current-notes
```

Rode sempre o `--dry-run` primeiro e confira a lista. A remoção é definitiva (inclui acompanhamentos e anotações
dos usuários nessas NTs); faça um backup do banco antes, se houver dados que importam.

Código de saída: `0` quando o comando conclui, `1` em falha inesperada.
