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
3. Se um scraper falhar, devolver a listagem vazia ou **parcial** (algum item "vigente" não pôde ser
   interpretado), a categoria inteira é ignorada: nunca se apaga com base numa listagem falha ou incompleta.
   Motivo impresso: `listagem parcial: N itens não interpretados`.
4. Travas de segurança (a categoria inteira é ignorada, sem apagar nada, e o motivo é impresso):
   - mais candidatas que o limite (padrão **20**, ajustável com `--max-deletions N`);
   - alguma candidata tem acompanhamentos ou anotações de usuários, a menos que `--force` seja passado.
   `--force` só libera as NTs com dados de usuários; não contorna listagem parcial nem o limite.
5. Cada NT candidata é apagada em ordem segura para as chaves estrangeiras (anotações, acompanhamentos, marcos,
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

Opções:

| Opção | Efeito |
|---|---|
| `--dry-run` | só simula, não apaga nada (as travas também são avaliadas) |
| `--max-deletions N` (ou `--max-deletions=N`) | limite de candidatas por categoria (padrão 20) |
| `--force` | permite apagar NTs que têm acompanhamentos/anotações de usuários |

```powershell
dotnet run --project src/NtRadar.Web --no-launch-profile -- --maintenance:cleanup-non-current-notes --max-deletions 50 --force
```

Rode sempre o `--dry-run` primeiro e confira a lista. A remoção é definitiva (inclui acompanhamentos e anotações
dos usuários nessas NTs); faça um backup do banco antes, se houver dados que importam.

Código de saída:

- `0`: tudo executado, sem falhas e sem categorias ignoradas;
- `2`: alguma categoria foi ignorada (coleta falhou, listagem vazia/parcial, limite excedido, dados de usuários sem
  `--force`) ou alguma remoção falhou; confira o resumo;
- `1`: falha inesperada ou argumento inválido (ex.: `--max-deletions` sem número).

## Juntar duplicatas (T-703)

Versões e NTs já gravadas em duplicidade (versões escritas de formas diferentes, mesmo PDF registrado mais de uma vez,
NT duplicada) são juntadas por este comando. Roda por categoria, sobre um retrato do banco, e **não usa os scrapers**.

Como funciona:

1. **Versão canônica:** toda versão cujo texto difere da forma canônica (`NoteVersionNumber.Canonicalize`, ex.: `1.0` ->
   `1.00`, `v1.02B` -> `1.02b`) é regravada. Hash do PDF e análise não são tocados.
   Só o minor zero é completado (`1.0` -> `1.00`); um minor de um dígito diferente de zero (`1.1`, `1.4`) fica como está,
   porque é ambíguo (na NF-e o minor anda de dez em dez, em CT-e/NFS-e de um em um): nunca se adivinha (a forma canônica de `1.1`
   nunca colide com `1.01` nem `1.10`). Uma versão solta só é regravada se nenhuma outra versão da mesma NT já tem o texto
   canônico (índice único); senão é relatada.
2. **Duplicatas da mesma versão:** (a) mesma NT e mesma versão canônica; (b) mesmo hash de PDF (não nulo) na
   categoria, em NTs ou versões diferentes. Em cada grupo **fica** a versão com análise concluída, senão a com mais
   marcos, senão a mais antiga. Os marcos manuais da duplicata passam para a mantida se ela não tem marco do mesmo tipo e
   data; ao passar, o marco **não manual** da mantida que corresponde ao corrigido (mesmo tipo e mesmo trecho de origem, ou
   o único marco do tipo) é apagado, para o Cronograma mostrar só a data corrigida. Se a mantida já tem um marco **manual**
   do mesmo tipo com outra data, o grupo inteiro é ignorado e relatado, mesmo com `--force` (resolva à mão). O mesmo vale quando a mantida tem 2+ marcos da IA do tipo e nenhum casa pelo trecho ("não foi possível identificar o marco que a correção substitui"). Se a mantida já tem marco do mesmo tipo e data, ele recebe a descrição corrigida. As análises, os
   marcos e a versão da duplicata são apagados. Quando os PDFs do grupo têm hashes diferentes, a linha do grupo traz
   `PDFs diferentes` e o começo de cada hash; sem versão aparece `sem versão`; em junção entre NTs a linha diz qual NT permanece.
3. **NT duplicada:** se a NT da duplicata ficou sem versões, os acompanhamentos vão para a NT mantida (se o usuário já
   acompanha as duas, vale o status da mantida e só as anotações passam) e a NT vazia é apagada. Uma NT que ainda tem
   versões nunca é apagada.
4. Travas de segurança:
   - mais junções (versões duplicadas) que o limite (padrão **20**, `--max-merges N`): a categoria inteira é ignorada,
     sem alterar nada, e o motivo é impresso;
   - sem `--force`, é ignorada (e listada no resumo) a junção em que a duplicata tem **marcos manuais** ou em que um
     usuário acompanha a NT duplicada **e** a mantida. `--force` libera só isso; não contorna o limite nem o conflito de
     marco manual na mantida (ver item 2).
5. Um `SaveChanges` por grupo; a falha de um grupo não interrompe os demais.

O resumo traz, por categoria, o que foi planejado (versões a regravar, a juntar e NTs vazias a apagar), o que foi
gravado, as junções ignoradas e uma linha por grupo (`manter NT x v1.00, juntar NT y v1.00; apagar NT vazia y`).

### Simular (não altera nada)

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project src/NtRadar.Web --no-launch-profile -- --maintenance:merge-duplicate-notes --dry-run
```

### Juntar de verdade

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project src/NtRadar.Web --no-launch-profile -- --maintenance:merge-duplicate-notes
```

| Opção | Efeito |
|---|---|
| `--dry-run` | só planeja e relata, não grava nada (as travas também são avaliadas) |
| `--max-merges N` (ou `--max-merges=N`) | limite de versões duplicadas por categoria (padrão 20) |
| `--force` | permite juntar com marcos manuais na duplicata ou acompanhamentos de usuários a juntar |

Antes de rodar de verdade:

1. **Pare o Worker** (container `Worker.Host`, ou o Coletor/Analisador quando rodam dentro da Web) durante a junção:
   uma coleta ou análise concorrente pode gravar nas mesmas versões e recriar a duplicata ou causar conflito.
2. **Faça backup** do banco (a remoção é definitiva), por exemplo:

```bash
pg_dump --host <host> --port <porta> --username <usuario> --format custom --file radarnts-antes-da-juncao.dump <banco>
```

3. Rode o `--dry-run` e confira a lista; só então rode sem ele. Suba o Worker de novo ao terminar.

Limite conhecido: uma publicação ignorada na coleta por ter o mesmo PDF de uma versão já gravada não é gravada, então o PDF
é baixado de novo a cada varredura completa.

Código de saída: `0` tudo certo; `2` categoria ou junção ignorada, ou algum grupo falhou (confira o resumo); `1` falha
inesperada ou argumento inválido (ex.: `--max-merges` sem número).
