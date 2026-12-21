# Desenvolvimento e publicação estável

[English](../../PUBLISHING.md)

A `master` mantém a versão estável atual (2.8.0). Todas as alterações futuras vão para `dev`, que reúne checkpoints de desenvolvimento e RCs.

1. Trabalhe na `dev` e execute as verificações adequadas. Os checkpoints usam artefatos do Spec Kit v1.5.1 em `specs/`.
2. `Directory.Build.props` é a fonte única de `DiscForgeVersion` (2.8.0) e `DiscForgeStage`. O build de desenvolvimento passa `-p:DiscForgeStage=DEV` e exibe `2.8.0 DEV`; o build estável usa `Stable` e exibe `2.8.0` sem o identificador DEV. Mantenha a mesma versão nas RCs seguintes.
3. Execute `./Publish.ps1 -RC`: registra o código, envia para `dev` e cria a próxima tag `vX.Y.Z-rc.N`, sem compilar nem criar GitHub Release.
4. Para documentação ou manutenção sem RC, execute `./Publish.ps1 -Message 'Descrição da alteração'` na `dev`.

Somente após comando explícito do usuário, entre em `master` limpa e execute `./Publish.ps1 -Stable`. O script incorpora todas as alterações de `origin/dev`, compila e publica a versão estável. `-Stable -BuildOnly` incorpora e compila sem publicar. Volte à `dev` depois. Não execute o compilador diretamente para contornar essa autorização.

Exceção de bootstrap: quando `master` ainda não contém o ferramental atual de release (`Publish.ps1`, `Directory.Build.props`, arquivos de conformidade), primeiro mescle `origin/dev` em `master` limpa com a mesclagem normal sem force (sem reescrever histórico/force push) e depois execute `./Publish.ps1 -Stable`; a mesclagem posterior de `origin/dev` pelo script já estará satisfeita. Isso se aplica à primeira promoção 2.8.0 porque o `master` anterior era a árvore 2.7.0. Nunca copie scripts não rastreados para um `master` sujo nem contorne as verificações de conformidade/release.

## Preparação e conteúdo da release estável

- Use o SDK definido em `global.json`, restauração NuGet travada e GitHub CLI autenticado. Os artefatos ficam em `versions/X.Y.Z/`: ZIP portátil `DiscForge-CHD-X.Y.Z-win-x64.zip`, manifesto de arquivos `DiscForge-CHD-X.Y.Z-manifest.txt`, `SHA256.txt` e `RELEASE.md`. O `Publish.ps1 -Stable` também gera o ZIP de código-fonte `DiscForge-CHD-X.Y.Z-source.zip` e o pacote separado de código-fonte correspondente `DiscForge-CHD-X.Y.Z-corresponding-source.zip` a partir do bundle MAME mantido localmente.
- O ZIP executável contém somente o aplicativo compilado, runtime, documentação de usuário (inglês/português brasileiro) e licenças/avisos. Não pode conter código-fonte do DiscForge, ferramentas de desenvolvimento, testes/fixtures, preferências DEV, perfis personalizados, histórico, logs, índice técnico, capas armazenadas, caminhos pessoais de origem/destino ou dados de jogos.
- O pacote de código-fonte correspondente é sempre separado do ZIP executável e publicado como asset próprio com checksums e instruções de compilação, cobrindo o código-fonte exato e os scripts reproduzíveis do MAME/CHD.
- A validação da release deve testar extração limpa e primeira execução isolada (janela maximizada, origem/destino vazios, configurações padrão, seis perfis predefinidos, seleção automática do CHDman, ausência de dados herdados da DEV e independência da árvore de desenvolvimento), versão estável, consistência de manifesto/SHA-256, links/páginas e ausência de dados privados. Evidências ficam em `versions/DEV/p20/`, ignorado pelo Git.

## Bloqueio de publicação e conformidade

O `Publish.ps1` aplica a política de conformidade objetiva: a publicação estável exige `complianceStatus` `cleared` e executa verificações concretas de textos de licença, avisos, pacote e pacote separado de código-fonte correspondente (`BuildTools/Tests/verify_compliance.py`). Builds DEV não dependem de gates de publicação; componentes previamente verificados não exigem nova auditoria enquanto versão, licença e distribuição permanecerem inalteradas, e atualizações exigem apenas revisão incremental. A publicação é bloqueada somente por requisito obrigatório concreto ausente ou divergente. Veja [THIRD-PARTY.md](../../THIRD-PARTY.md) e `fontes/licenses/MAME-NOTICE.txt`.

Releases anteriores permanecem em suas tags e GitHub Releases; nunca sobrescreva tags nem use force push. Após a publicação, volte à `dev`, avance-a para `master` (`git merge --ff-only master`) e envie `dev` sem force para que o desenvolvimento continue a partir do commit da release mantendo `master` e a tag inalterados. Se o envio falhar, retome o mesmo commit/tag; se apenas a criação da release falhar, retome somente o envio dos anexos. Não inclua jogos, caches, credenciais ou dados pessoais no Git. O histórico no aplicativo lista apenas recursos e correções desde 1.2.0; manutenção interna pertence aos commits do repositório.

## GitHub Pages

O site público é estático e sem dependências em `docs/` (`index.html`, `features.html`, `download.html`, `documentation.html`, `changelog.html`, `about.html`, CSS compartilhado e capturas reais da versão 2.8.0 em `docs/assets/`). É servido da branch `master`, diretório `/docs`, sem etapa de build nem workflow de publicação. A verificação local de links, ativos, checksum e renderização headless faz parte das evidências de validação.

## Regra de checkpoint DEV

Toda fase de desenvolvimento também deve cumprir a regra de checkpoint DEV do `AGENTS.md`: compilar e testar o build DEV, validar antes de substituir `versions/DEV/application`, preservar `versions/DEV/data`, manter um único atalho `DiscForge CHD DEV` na área de trabalho e deixar a produção atual `versions/2.8.0` e a anterior `versions/2.7.0` byte-idênticas. Artefatos de produção não são alterados durante a validação DEV.
