// Casos do guard-comandos.js. Rodar: node .claude/hooks/guard-comandos.test.js
// Só passa o texto dos comandos para o hook; nenhum deles é executado.
const { spawnSync } = require("child_process");
const path = require("path");

const hook = path.join(__dirname, "guard-comandos.js");
const srv = "root@76.13.160.202";

const casos = [
  ["deny", `scp a.sql ${srv}:/tmp`],
  ["deny", `scp -r publish \\\n  ${srv}:/var/www`],
  ["deny", `rsync -a publish/ ${srv}:/var/www`],
  ["deny", `pscp -r publish ${srv}:/var/www`],
  ["deny", `& pscp.exe -r publish ${srv}:/var/www`],
  ["deny", `ssh ${srv} "systemctl stop analisedecraque"`],
  ["deny", `ssh ${srv} "cd /var/www && systemctl restart analisedecraque"`],
  ["deny", `plink -batch ${srv} "systemctl stop analisedecraque"`],
  // Citar o deploy.ps1 no mesmo comando não libera a cópia manual.
  ["deny", `cat deploy.ps1; scp -r publish ${srv}:/var/www`],
  ["deny", `scp -r publish ${srv}:/var/www # deploy.ps1`],
  ["deny", `ssh ${srv} <<'E'\nsystemctl restart analisedecraque\nE`],
  ["ok", `./deploy.ps1`],
  ["ok", `pwsh -File ./deploy.ps1`],
  ["ok", `ssh ${srv} "sudo -u postgres psql -d projectcomentarista -c 'select 1; select 2'"`],
  ["ok", `ssh ${srv} "journalctl -u analisedecraque -n 50"`],
  ["ok", `ssh ${srv} "systemctl status analisedecraque"`],

  ["deny", `./gradlew assembleDebug`],
  ["deny", `cd AndroidApp && gradle build`],
  ["deny", `cmd /c gradlew.bat build`],
  ["deny", `.\\gradlew.bat build`],
  ["ok", `grep -rn gradle AndroidApp`],
  // Texto de commit ou de heredoc que só cita o gradle.
  ["ok", `git commit -m "Android:\nnunca rodar gradle aqui"`],
  ["ok", `git commit -m @'\nAndroid: sem gradle no CI\n'@`],
  ["ok", `cat > nota.md <<'E'\nnunca rodar gradle build\nE`],
  ["deny", `cat > nota.md <<'E'\ntexto\nE\n./gradlew build`],
  ["deny", `bash <<'E'\n./gradlew build\nE`],
  ["deny", `bash -c "cd AndroidApp && ./gradlew build"`],

  ["deny", `git add marketing/x.png`],
  ["deny", `git add -f "marketing/video/a.mp4"`],
  ["deny", `git add clip.mp4`],
  ["deny", `git -C . add marketing`],
  // marketing/ existe aqui e só o .gitignore a segura; -f passaria por cima.
  ["deny", `git add -f .`],
  ["ok", `git add ControleFutebolWeb/Views/Home/marketing-info.cshtml`],
  ["ok", `git log -- marketing`],
  ["ok", `dotnet build ControleFutebolWeb`],
];

let falhas = 0;
for (const [esperado, command] of casos) {
  const r = spawnSync(process.execPath, [hook], {
    input: JSON.stringify({ tool_input: { command }, cwd: process.cwd() }),
    encoding: "utf8",
  });
  const obtido = r.status === 0 && !r.stdout ? "ok" : /"deny"/.test(r.stdout) ? "deny" : `exit ${r.status}`;
  if (obtido !== esperado) {
    falhas++;
    console.log(`FALHOU: esperado ${esperado}, veio ${obtido}: ${JSON.stringify(command)}`);
  }
}

// Entrada ilegível tem de falhar (o settings usa onFailure: block), não liberar.
const lixo = spawnSync(process.execPath, [hook], { input: "lixo", encoding: "utf8" });
if (lixo.status === 0) {
  falhas++;
  console.log("FALHOU: entrada inválida foi liberada");
}

console.log(falhas ? `${falhas} falha(s)` : `${casos.length + 1} casos ok`);
process.exit(falhas ? 1 : 0);
