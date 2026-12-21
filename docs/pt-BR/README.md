# DiscForge CHD — Conversor de PS1 e PS2 para CHD no Windows

[English](https://github.com/Suicideboyy/DiscForge-CHD/blob/master/README.md) · [Relatar erro](mailto:andrethiesen@live.com)

Converta imagens ISO, BIN/CUE e arquivos compactados suportados de PlayStation 1 (PS1) e PlayStation 2 (PS2) para CHD verificado no Windows, com interface nativa WinUI 3 em inglês e português brasileiro. O pacote portátil inclui o runtime .NET 10, Windows App SDK e as ferramentas CHD; não é necessário instalar .NET, WebView2 Runtime ou 7-Zip separadamente. A conversão funciona sem internet.

## Download

Versão atual: **2.8.0**.

| Download | Conteúdo |
| --- | --- |
| **[DiscForge CHD 2.8.0 — Windows x64](https://github.com/Suicideboyy/DiscForge-CHD/releases/download/v2.8.0/DiscForge-CHD-2.8.0-win-x64.zip)** | Aplicativo portátil, ferramentas CHD, documentação e licenças |
| [SHA-256](https://github.com/Suicideboyy/DiscForge-CHD/releases/download/v2.8.0/SHA256.txt) | Checksums dos arquivos da versão |
| [Manifesto de arquivos](https://github.com/Suicideboyy/DiscForge-CHD/releases/download/v2.8.0/DiscForge-CHD-2.8.0-manifest.txt) | Lista de tamanhos e SHA-256 do pacote portátil |
| [Código-fonte da aplicação — 2.8.0](https://github.com/Suicideboyy/DiscForge-CHD/releases/download/v2.8.0/DiscForge-CHD-2.8.0-source.zip) | Código-fonte desta versão |
| [Código-fonte correspondente das ferramentas CHD — 2.8.0](https://github.com/Suicideboyy/DiscForge-CHD/releases/download/v2.8.0/DiscForge-CHD-2.8.0-corresponding-source.zip) | Pacote separado de fontes MAME/CHD e instruções de compilação (fora do ZIP executável) |
| [Notas da versão](https://github.com/Suicideboyy/DiscForge-CHD/blob/master/RELEASE.md) | Destaques, requisitos e verificação |

Extraia o ZIP completo em uma pasta vazia e execute `DiscForge-CHD.exe` na raiz. Mantenha as pastas `app`, `documentation` e `licenses` juntas. O pacote não inclui código-fonte, ferramentas de desenvolvimento, testes, preferências, histórico, logs, índice técnico, capas armazenadas, caminhos pessoais ou dados de jogos.

## Versões e branches

| Branch | Versão | Finalidade |
| --- | --- | --- |
| `master` | **2.8.0** | Versão estável |
| `dev` | Branch de desenvolvimento | Alterações futuras antes de uma versão estável |

Versões anteriores permanecem nas releases e tags do GitHub. O pacote portátil desta versão se identifica como DiscForge CHD 2.8.0.

## Principais recursos

- **Interface redesenhada e responsiva**: tema escuro violeta, layout Bento adaptativo, controles WinUI 3 nativos, ajuda contextual, acessibilidade e interface em inglês e português brasileiro.
- **Perfis predefinidos e personalizados**: seis perfis predefinidos e perfis personalizados validados no mesmo menu rolável. As configurações efetivas de compressão ficam sempre visíveis: tipo de mídia identificado, versão CHD, codecs, hunk em bytes, comando/wrapper, verificação obrigatória e threads. O único botão **Salvar perfil** abre uma janela compacta para nome e parâmetros validados; perfis predefinidos nunca são sobrescritos. O controle **Mostrar/Ocultar opções de compressão** persiste o estado e o painel tem rolagem interna e alça redimensionável, mantendo seletor, Salvar perfil, resumo compacto e exclusão de originais visíveis.
- **CHDman otimizado e seleção de CPU**: variantes oficiais MAME 0.289 AMD Zen 3 e x64 genérica; Automático, AMD Zen 3 otimizado e Genérico x64. O automático usa Zen 3 somente após verificar CPU, instruções exigidas e estado AVX do sistema, com fallback seguro antes da conversão. Caminho personalizado de `chdman.exe` também é aceito após validação.
- **Pipeline e fila**: pré-extração controlada, um extrator e um CHDman por vez, pausar após o atual, Parar agora cooperativo, promoção atômica e limpeza preservando originais em falhas e cancelamentos.
- **Extração e memória**: SharpCompress é o único extrator (sem aplicativo ou DLL do 7-Zip). Arquivos ZIP/7z/RAR, TAR e TAR.GZ são validados contra travessia de caminho, links, duplicatas, criptografia e espaço livre; temporários em disco mantêm as imagens acessíveis ao CHDman. O limite de dicionário LZMA/LZMA2 é automático proporcional à RAM ou escolhido entre 64/128/256/512 MiB.
- **Análise incremental e baixa atividade de disco**: índice de análise técnico compacto, versionado, atômico e limitado guarda somente caminho normalizado, tamanho, data, identificação técnica, serial, versão do analisador e assinaturas de dependências. Arquivos inalterados são reutilizados sem reabrir o conteúdo; a aplicação permanece ociosa sem atividade de disco após concluir as tarefas e restaura a fila sem iniciar conversão.
- **Identificação local e metadados online**: lê ISO 9660 `SYSTEM.CNF` (`BOOT` PS1, `BOOT2` PS2) localmente, sem banco local de jogos, com identificação automática ao selecionar. Metadados opcionais sob demanda usam o PSX Data Center com atribuição; capas usam xlenore como reserva por serial. Sem serial rápido, a consulta usa título normalizado, plataforma e região; correspondências aproximadas ficam não confirmadas. Funciona offline.
- **Visualizador ampliado de capa e exportação**: clicar na capa abre uma janela própria em primeiro plano com a capa ampliada à esquerda em zoom padrão de 200%, proporção preservada e rolagem, título em destaque e grade de metadados em múltiplas colunas à direita. ESC fecha sem novos downloads. A opção **Salvar capa do jogo junto ao arquivo CHD** grava atomicamente a capa já carregada ao lado do CHD verificado, com a extensão real `.jpg` ou `.png`, sem sobrescrever e sem bloquear a conversão.
- **Progresso, log e telemetria em tempo real**: barra do arquivo cobre o ciclo completo e a barra da fila integra entradas concluídas, existentes, falhas e restantes, com etapa, arquivo/total, decorrido, ETA e velocidade; etapas não mensuráveis usam progresso indeterminado. O registro orientado a eventos tem Rolagem automática persistida, tokens INFO/STEP/OK/WARN/ERROR e etapas `[ANÁLISE]`, `[EXTRAÇÃO]`, `[CONVERSÃO]`, `[VERIFICAÇÃO]`, `[CAPA]` e `[LIMPEZA]`, filtros, cópia e exportação. A telemetria usa gráficos XAML nativos.
- **Estabilidade, compatibilidade e usabilidade**: verificação obrigatória com `chdman verify`, promoção transacional, reconstrução segura de BIN/CUE multifaixa, nomes de saída por versão, staging Unicode/caminhos longos, relatório de diagnóstico e ícones vetoriais Segoe Fluent Icons com fallback Segoe MDL2 Assets.

## Perfis de conversão

| Perfil | Mídia / comando | CHD | Codecs | Hunk |
| --- | --- | --- | --- | --- |
| PS1: Performance | CD PS1 / createcd | v5 | cdzs | 19.584 B |
| PS1: Smallest size | CD PS1 / createcd | v5 | cdlz,cdzs,cdzl,cdfl | 19.584 B |
| PS2: Performance | CD PS2 / createcd; DVD / createdvd | v5 | CD cdzs; DVD zstd | CD 19.584 B; DVD 4.096 B |
| PS2: Smallest size | CD PS2 / createcd; DVD / createdvd | v5 | CD cdlz,cdzs,cdzl,cdfl; DVD lzma,zstd,zlib,flac | CD 19.584 B; DVD 4.096 B |
| Legacy: CHD v4 | CD/DVD via wrapper genérico chd-v4 | v4 | DEFLATE / zlib | CD 9.792 B; DVD 2.048 B |
| Manual | Plataforma, mídia, versão, codecs e hunk escolhidos | v4 ou v5 | Codecs válidos configuráveis | Hunk válido configurável |

Perfis de performance priorizam velocidade; Menor tamanho usa até quatro codecs e geralmente é menor, mais lento e depende do conteúdo. Legado CHD v4 é destinado a dispositivos/leitores antigos, pode ser maior e mais lento, e a compatibilidade depende do firmware. Perfis personalizados nunca habilitam exclusão de originais nem alteram Desempenho.

## Compatibilidade

A [matriz de compatibilidade CHD](COMPATIBILITY.md) separa evidência testada localmente com as ferramentas CHD, suporte documentado por fontes oficiais MAME/libchdr e casos desconhecidos/parciais.

- A validação local usa fixtures sintéticos/estilo homebrew e `chdman verify`/extração; `chdman verify` comprova integridade do contêiner/dados, não execução em emulador.
- Perfis CHD v5 usam codecs modernos (`cdzs`/`zstd` e combinações) para emuladores atuais baseados em libchdr com suporte aos codecs. Leitores ou firmware antigos podem rejeitá-los.
- Legado CHD v4 grava DEFLATE/zlib com hunks fixos de CD/DVD para leitores mais antigos; a compatibilidade real depende do dispositivo e não é garantida.
- Áudio de CD multifaixa é preservado por metadados CHD. Não há promessa de compatibilidade em runtime de emulador sem mídia inicializável autorizada.

## Requisitos

- Windows 10 versão 2004 (build 19041) ou superior; Windows 11 recomendado.
- Processador Windows x64. A variante AMD Zen 3 é usada somente em CPUs compatíveis comprovadas; x64 genérica é o fallback portátil.
- Sem instalação separada de .NET 10, Windows App SDK, WebView2 Runtime ou 7-Zip.
- Espaço livre para imagens de entrada, imagem temporária extraída e CHD de saída.
- Internet opcional, usada somente quando identificação, metadados ou capas online forem solicitados.

## Guia rápido

1. Baixe e extraia o ZIP portátil completo em uma pasta vazia.
2. Execute `DiscForge-CHD.exe`. Na primeira execução, origem e destino estão vazios, os padrões e os seis perfis predefinidos estão ativos e o CHDman incluído é selecionado automaticamente.
3. Escolha origem e destino, selecione um perfil e revise as configurações efetivas.
4. Opcionalmente ajuste Configurações > Desempenho e Configurações > Metadados e capas.
5. Clique em Iniciar conversão. Use Pausar após o atual, Parar agora ou Abrir destino conforme necessário.

Veja o [guia do usuário](USER-GUIDE.txt) para todos os detalhes.

## Compilar a partir do código-fonte

Requisitos: Windows x64, .NET SDK 10.0.405 (`global.json`), PowerShell 7.1+ e Python 3 para os scripts de validação. As versões NuGet estão travadas em `fontes/packages.lock.json`.

```powershell
dotnet restore fontes/DiscForge-CHD.csproj -p:RestoreLockedMode=true
python BuildTools/Tests/build_staging.py
python -B BuildTools/Tests/run_suite.py --categories unit,integration,security,integrity,compatibility,conversion,cpu-selection,unicode-staging,packaging
```

`Directory.Build.props` centraliza versão e estágio. O build de desenvolvimento gera uma cópia de validação; o build de versão gera o pacote portátil `2.8.0`. Veja [estrutura do código](https://github.com/Suicideboyy/DiscForge-CHD/blob/master/SOURCE.md), [publicação](https://github.com/Suicideboyy/DiscForge-CHD/blob/master/PUBLISHING.md), [gates de qualidade](https://github.com/Suicideboyy/DiscForge-CHD/blob/master/docs/QUALITY-GATES.md) e [testes](https://github.com/Suicideboyy/DiscForge-CHD/blob/master/TESTS.txt). As ferramentas CHD são reproduzíveis com os scripts em `BuildTools/ChdMan/` e `BuildTools/ChdV4/`.

## Licenças e contribuições

Componentes de terceiros, atribuição, licenças e a situação de conformidade verificada para 2.8.0 estão em [THIRD-PARTY.md](THIRD-PARTY.md) e em `licenses/` no pacote. Os textos e avisos de licença devem permanecer junto ao aplicativo, e o código-fonte correspondente completo das ferramentas CHD é publicado como ativo separado da release. Os textos e avisos de licença devem permanecer junto ao aplicativo. Relatos de problemas e sugestões são bem-vindos pelo [GitHub](https://github.com/Suicideboyy/DiscForge-CHD/issues) ou [andrethiesen@live.com](mailto:andrethiesen@live.com). Antes de propor alterações de código, leia [CONTRIBUTING.md](https://github.com/Suicideboyy/DiscForge-CHD/blob/master/CONTRIBUTING.md); as regras de qualidade, privacidade, segurança e licenciamento devem ser preservadas.
