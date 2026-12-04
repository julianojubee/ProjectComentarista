# ProjectComentarista / Análise de Craque

Plataforma de análise de futebol (analisedecraque.cloud). Responder sempre em **português do Brasil**.

## Estrutura

- `ControleFutebolWeb/`: ASP.NET Core 9 (MVC + Razor), EF Core + Npgsql (Postgres), Identity, API JWT (`/api/v1/...`) usada pelo app Android, SDK `Anthropic`, Playwright.
  - `Services/`: integrações com fontes externas (FotMob, ESPN, Ogol, Flashscore, FIFA, API-Football, Futnatv, Transfermarkt, CBF). Falhas de fonte vão para `LogFonteExterna`. Nomes de time entre fontes passam pelo `TimeNomeMatcher`.
  - `Migrations/`: migrações do EF. **São aplicadas sozinhas no start** (`Database.Migrate()` no `Program.cs`), inclusive em produção no deploy.
  - Hosted services em `Program.cs`: jogos ao vivo, transmissões, cartões oficiais etc.
- `ControleFutebolWeb.Tests/`: xUnit. Parsers de fontes externas são testados com fixtures (ex.: `FotMobEventosServiceTests`, `OgolParsersTests`).
- `AndroidApp/`: app Kotlin que consome a API JWT.
- `scripts/`: SQL de carga de competições, sync agendado (Python) e `backup-postgres.sh`.
- `marketing/`: material das redes e vídeos. **Fica fora do git** (está no `.gitignore`), assim como `*.mp4`.
- `REFATORACAO.md`: plano de refatoração em fases (controllers inchados, ViewBag → ViewModels).

## Comandos

```powershell
dotnet build ControleFutebolWeb -v q --nologo
dotnet test ControleFutebolWeb.Tests
dotnet run --project ControleFutebolWeb --urls https://localhost:5057 --no-build
```

- Para verificar de ponta a ponta (login web, API JWT), siga a skill `verify` (`.claude/skills/verify/SKILL.md`).
- O deploy é **só** pelo `deploy.ps1`, e só quando o dono pedir. Ele faz publish limpo, para o serviço, copia por scp, sobe o serviço e checa o `/health`.

## Regras

- **Banco dev na porta 5433** (banco `ProjectComentarista`), não na 5432 do `appsettings.json`. Rodar sem o perfil padrão (ex.: `--launch-profile https`) cai no Postgres de **produção**.
- **Nunca buildar o app Android** (gradle, gradlew, emulador). Editar o Kotlin pode.
- **Nunca versionar `marketing/` nem vídeos `.mp4`**, nem com LFS.
- Nome de jogador na tela: sempre `Jogador.Nome`, igual ao campinho da tela Analisar.
- Números de temporada/carreira de jogador vêm do `playerData` do FotMob, não só da base local.
- Migração nova: revisar risco de perda de dados (drop/rename, `NOT NULL` sem default) antes do commit, porque ela roda em produção no deploy.
- Segredos ficam em user-secrets e variáveis de ambiente. Nunca em `appsettings*.json` versionado.
- Processos travados (ex.: `dotnet run` antigo segurando a DLL) podem ser derrubados sem perguntar.

## Hooks

`.claude/hooks/guard-comandos.js` (PreToolUse em Bash/PowerShell) bloqueia gradle, `git add` de `marketing/` ou `.mp4`, e scp/rsync/systemctl contra o servidor de produção fora do `deploy.ps1`.
