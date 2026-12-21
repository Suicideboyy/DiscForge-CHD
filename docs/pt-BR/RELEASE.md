# DiscForge CHD 2.8.0

[English](../../RELEASE.md)

Data de lançamento: 20 de dezembro de 2026

DiscForge CHD 2.8.0 é uma versão portátil para Windows x64 que converte imagens de PlayStation 1 e PlayStation 2 em arquivos CHD verificados.

## Destaques

- Interface redesenhada e responsiva com tema escuro violeta, layout adaptativo, controles acessíveis e telemetria nativa em WinUI 3.
- Perfis de conversão predefinidos e personalizados no mesmo menu rolável, com configurações efetivas sempre visíveis, diálogo único Salvar perfil e parâmetros validados.
- Compilações otimizadas do CHDman para AMD Zen 3 e x64 genérica com seleção inteligente de CPU, validação na inicialização e fallback seguro.
- Pipeline de conversão e gerenciamento de filas aprimorados com pré-extração controlada, pausa após o atual, Parar agora cooperativo, promoção atômica e limpeza.
- Extração de arquivos compactados e gerenciamento de memória aprimorados com SharpCompress como único extrator, limites de dicionário, verificação de espaço livre e temporários em disco.
- Análise incremental de arquivos e redução da atividade de disco com índice técnico compacto e atômico que reutiliza arquivos inalterados e permanece ocioso após as tarefas.
- Identificação online de jogos e metadados com consulta automática sob demanda, atribuição, cache limitado em memória e operação offline.
- Visualizador de capas aprimorado e exportação de capas com visualização ampliada em 200%, rolagem, detalhes em múltiplas colunas e salvamento atômico opcional junto ao CHD.
- Progresso em tempo real, registro de atividades e telemetria do sistema com progresso do ciclo completo e da fila, ETA e velocidade, filtros de log e tags de etapa localizadas.
- Estabilidade, compatibilidade e usabilidade aprimoradas para formatos de arquivo, caminhos Unicode/longos, imagens multifaixa, migração de preferências e localização em inglês/português brasileiro.

## Download e instalação

Baixe `DiscForge-CHD-2.8.0-win-x64.zip`, `SHA256.txt` e o manifesto de arquivos opcional nos anexos da versão. Extraia o ZIP portátil completo em uma pasta vazia e execute `DiscForge-CHD.exe`. Mantenha as pastas `app`, `documentation` e `licenses` juntas.

Requisitos: Windows 10 versão 2004 (build 19041) ou superior, Windows x64; Windows 11 recomendado. Não é necessária instalação separada de .NET, Windows App SDK, WebView2 Runtime ou 7-Zip. A conversão funciona offline; metadados e capas online são opcionais.

## Arquivos da versão

- `DiscForge-CHD-2.8.0-win-x64.zip` — aplicativo portátil para o usuário final.
- `DiscForge-CHD-2.8.0-source.zip` — código-fonte da aplicação desta versão.
- `DiscForge-CHD-2.8.0-corresponding-source.zip` — código-fonte correspondente MAME/CHD e instruções de compilação; separado do ZIP portátil.
- `DiscForge-CHD-2.8.0-manifest.txt` — manifesto de tamanhos e SHA-256 do pacote portátil.
- `SHA256.txt` — checksums SHA-256 dos arquivos da versão.

## Observações

- Perfis CHD v5 visam emuladores atuais baseados em libchdr com suporte aos codecs. Perfis CHD v4 visam leitores mais antigos; o suporte real depende do firmware. `chdman verify` confirma integridade do contêiner/dados, não compatibilidade de execução em emulador. Veja `docs/COMPATIBILITY.md` para categorias de evidência e limitações.
- A interface está disponível em inglês e português brasileiro.
- Componentes de terceiros, licenças e a situação de conformidade verificada para 2.8.0 estão em `THIRD-PARTY.md` e em `licenses/`. Nenhuma capa ou dado de jogo é incluído; metadados e capas online opcionais são solicitados sob demanda e sujeitos aos termos de cada provedor.
- A conformidade é verificada objetivamente contra requisitos concretos: hashes fixados de binários/fontes e scripts reproduzíveis conferem, textos de licença e avisos obrigatórios são incluídos automaticamente e o código-fonte correspondente completo das ferramentas CHD está publicado como ativo separado `DiscForge-CHD-2.8.0-corresponding-source.zip`. Componentes já verificados não exigem nova auditoria enquanto versão, licença e distribuição permanecerem inalteradas; atualizações exigem apenas revisão incremental.
