# ProjectComentarista / Análise de Craque

Plataforma de análise de futebol (analisedecraque.cloud). Responder sempre em português do Brasil.

## O que não dá para ver só lendo o código

- As migrações do EF são aplicadas sozinhas no start (`Database.Migrate()` no `Program.cs`), inclusive em produção no deploy. Por isso, antes do commit de uma migração, revisar o risco de perda de dados (drop/rename, `NOT NULL` sem default).
- O banco dev é o `ProjectComentarista` na porta 5433, configurado em user-secrets. A 5432 do `appsettings.json` é a configuração de produção, e o app cai nela quando roda sem o perfil padrão (`ControleFutebolWeb`), porque é ele que liga o ambiente Development. Não passar `--launch-profile https`: esse perfil não existe.
- `AndroidApp/` (Kotlin) consome a API JWT em `/api/v1`. Mudar rota ou formato de resposta ali quebra o app já instalado.
- `AtualizadorTransfermarkt/` é um programa local separado: lê o banco de produção por túnel SSH e gera o SQL de atualização. Roda nesta máquina porque a busca a partir do servidor falha. Uso no `LEIA-ME.md` dele.
- Falhas de fonte externa (ESPN, Ogol, FotMob etc.) vão para `LogFonteExterna`, e nomes de time entre fontes passam pelo `TimeNomeMatcher`, para não criar times duplicados.
- `marketing/` guarda o material das redes e fica fora do git.

## Comandos

```powershell
dotnet build ControleFutebolWeb -v q --nologo
dotnet test ControleFutebolWeb.Tests
dotnet run --project ControleFutebolWeb --urls https://localhost:5057 --no-build
```

Para testar um pedaço: `dotnet test ControleFutebolWeb.Tests --filter FullyQualifiedName~NomeDaClasse`. Para verificar de ponta a ponta (login web, API JWT), usar a skill `verify`.

## Testes e escopo

- Rodar uma vez os testes do que mudou e, no fim, a suíte completa uma vez. Não repetir teste que já passou nem fazer comparação de desempenho sem pedido.
- Em migração, importação de fonte externa ou bug difícil de reproduzir, conferir o quanto for preciso: o erro ali grava dado errado em produção.
- Fazer o que foi pedido e listar no final o que mais valeria a pena, sem mexer.

## Regras

- O deploy é só pelo `deploy.ps1` da raiz, que valida o publish e o `/health`, e só quando o dono pedir.
- Não buildar o app Android (gradle, emulador): o dono não quer e a máquina não tem JDK. Editar o Kotlin pode; ao entregar, dizer que essa parte não foi compilada.
- Não versionar `marketing/` nem vídeos `.mp4`, nem com LFS: os arquivos passam do limite do GitHub.
- Nome de jogador na tela é sempre `Jogador.Nome`, igual ao campinho da tela Analisar.
- Números de temporada e carreira de jogador vêm da api-football (`ApiFootballPerfilService`, pelo `IdApi`), porque a base local só tem parte dos jogos.
- O FotMob está desligado desde dez/2026 (a API passou a responder 403). A chave é `FotMob:Ativo` no `appsettings.json`; código novo não deve depender dele, e botão ou busca que use o FotMob confere `FotMobService.Ativo`. As fotos e escudos do FotMob (`MediaProxy`) continuam no ar.
- Segredos ficam em user-secrets e variáveis de ambiente, nunca em arquivo versionado: o repositório é público.
- Processo travado que atrapalhe o build (ex.: `dotnet run` antigo segurando a DLL) pode ser derrubado sem perguntar.

O hook `.claude/hooks/guard-comandos.js` barra gradle, `git add` de `marketing/` ou `.mp4` e cópia ou reinício do serviço em produção fora do `deploy.ps1`. Se ele barrar algo legítimo, avisar o dono em vez de contornar. Ao mudar o hook, rodar `node .claude/hooks/guard-comandos.test.js`.
