# Fontes self-hosted

Os arquivos vão em `src/NtRadar.Web/wwwroot/fonts/`.

O `src/NtRadar.Web/wwwroot/app.css` declara as fontes com `@font-face` (`font-display: swap`) apontando para os arquivos abaixo.
Os arquivos **não** estão no repositório: enquanto eles não forem colocados lá, o navegador usa a pilha de
fontes do sistema (`system-ui`, Segoe UI, Roboto… e `ui-monospace`, Cascadia Code, Menlo…) e o layout continua correto.

## Arquivos esperados em `wwwroot/fonts`

| Arquivo (nome exato) | Família | Pesos | Uso |
|---|---|---|---|
| `plus-jakarta-sans-variable.woff2` | Plus Jakarta Sans (variável, normal) | 200–800 | títulos e texto |
| `jetbrains-mono-variable.woff2` | JetBrains Mono (variável, normal) | 100–800 | códigos e campos na análise para devs |

Precisa ser a versão **variável** em **WOFF2**, com pelo menos o subconjunto latino (acentos do português).
Se baixar com outro nome, renomeie para o nome da tabela.

## Onde obter (licença SIL Open Font License 1.1)

- **Plus Jakarta Sans**
  - Repositório oficial: https://github.com/tokotype/PlusJakartaSans (variável em TTF; converter para WOFF2, ex.: `woff2_compress`).
  - Já em WOFF2: pacote `@fontsource-variable/plus-jakarta-sans` (arquivo `files/plus-jakarta-sans-latin-wght-normal.woff2`).
  - Página no Google Fonts: https://fonts.google.com/specimen/Plus+Jakarta+Sans
- **JetBrains Mono**
  - Repositório oficial: https://github.com/JetBrains/JetBrainsMono (release `.zip`, pasta `fonts/webfonts`, arquivo variável `JetBrainsMono[wght].woff2`).
  - Alternativa: pacote `@fontsource-variable/jetbrains-mono` (arquivo `files/jetbrains-mono-latin-wght-normal.woff2`).
  - Página no Google Fonts: https://fonts.google.com/specimen/JetBrains+Mono

## Licença

As duas famílias são OFL 1.1: podem ser hospedadas e distribuídas com o app. Ao adicionar os arquivos,
inclua também o texto da licença de cada família em `wwwroot/fonts` (`OFL-PlusJakartaSans.txt` e `OFL-JetBrainsMono.txt`).

As fontes também estão listadas em `THIRD-PARTY-NOTICES.md`, na raiz do repositório.

Se um arquivo estiver faltando, o pedido responde 404 simples (sem renderizar a página NotFound; ver `Hosting/StaticAssetNotFound.cs`).
