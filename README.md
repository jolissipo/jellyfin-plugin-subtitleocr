# Subtitle OCR — Jellyfin 12.4

Versão experimental 12.4.0.3 baseada em [IDisposable](https://github.com/IDisposable/jellyfin-plugin-subtitleocr). Mantém a licença e o ID do original. Não instales ambos.

## Instalação pelo catálogo

Adiciona este repositório, instala Subtitle OCR 12.4.0.3 e reinicia o servidor.

`https://raw.githubusercontent.com/jolissipo/jellyfin-plugin-subtitleocr/main/manifest.json`

## Teste de um filme


1. Em Plugins > Subtitle OCR, preenche Exact media path com o caminho completo do MKV tal como aparece no Jellyfin dentro do contentor. Se ficar vazio, a tarefa pesquisa toda a biblioteca.
2. Escolhe SRT e pt-PT. Guarda e volta a abrir para confirmar o caminho antes de iniciar. Usa a tarefa OCR image-based subtitles em Tarefas agendadas. Não uses Reprocess all. A pesquisa inicial não tem horário predefinido.
3. Confirma o registo de extrações e a nova legenda .srt junto ao filme. O servidor precisa de permissão de escrita na pasta. Seleciona o SRT na TV e confirma HEVC (direct) e o indicador HDR10+.

Com o filtro pt-PT e as duas opções de fallback ativas, a prioridade é pt-PT → por → pt-BR. Se já houver texto no idioma escolhido e a opção de ignorar idiomas com texto estiver ativa, não se procura uma variante inferior. As pistas sem região mantêm por. O nome do ficheiro e o registo de extrações indicam pt-PT ou pt-BR apenas se a região estiver identificada. Os dois fallbacks podem ser desativados em separado. O OCR pode conter erros.

Para reverter, para o servidor, retira a pasta instalada e volta a iniciar. As legendas criadas ficam junto dos filmes.
Compilação .NET 10 com Jellyfin.Controller 12.4.0. Testes do núcleo aprovados. Sem teste integral no servidor ou com o filme real.

## Build

Use .NET 10. Run `dotnet build Jellyfin.Plugin.SubtitleOcr -c Release` and `dotnet test SubtitleOcr.Core.Tests`. Package the three DLLs listed in build.yaml. See LICENSE and NOTICE.md.
