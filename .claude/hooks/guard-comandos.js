// PreToolUse (Bash/PowerShell): bloqueia comandos que o projeto proibe.
// - gradle/gradlew: o app Android nunca e buildado aqui.
// - git add de marketing/ ou .mp4 (inclusive "git add -A/." que pegaria algum).
// - copia (scp/rsync/pscp/sftp) e start/stop do servico em producao fora do deploy.ps1.
//   Leituras por ssh (psql -c, journalctl, systemctl status) continuam liberadas.
// Olha o texto do comando, entao evita engano, nao e barreira de seguranca.
// Casos cobertos: guard-comandos.test.js (rodar apos qualquer mudanca aqui).
// Se o hook falhar, o settings.json (onFailure: block) barra o comando.
const { execSync } = require("child_process");

const PROD = /76\.13\.160\.202/;
const SO_LEITURA = /^(git|grep|rg|cat|ls|echo|printf|head|tail|Select-String|Get-Content|Write-Output|Write-Host)\b/i;
const SHELL = /(^|[\s\/\\])(bash|sh|zsh|cmd|pwsh|powershell)(\.exe)?(\s|$)/i;
const SSH = /(^|[\s"'\/\\])(ssh|plink)(\.exe)?["']?\s/i;
const COPIA = /(^|[\s"'\/\\])(scp|rsync|pscp|sftp|psftp)(\.exe)?["']?\s/i;
const SERVICO = /\b(systemctl\s+(-\S+\s+)*(start|stop|restart|try-restart|reload|kill|enable|disable|mask)|service\s+\S+\s+(start|stop|restart|reload))\b/i;

let raw = "";
process.stdin.on("data", (c) => (raw += c));
process.stdin.on("end", () => {
  let input;
  try {
    input = JSON.parse(raw);
  } catch {
    process.stderr.write("guard-comandos: entrada invalida, comando bloqueado por precaucao.");
    process.exit(2);
  }
  const cmd = String((input.tool_input && input.tool_input.command) || "");
  const cwd = input.cwd || process.env.CLAUDE_PROJECT_DIR || process.cwd();
  const motivo = verificar(cmd, cwd);
  if (motivo) {
    process.stdout.write(JSON.stringify({
      hookSpecificOutput: {
        hookEventName: "PreToolUse",
        permissionDecision: "deny",
        permissionDecisionReason: motivo,
      },
    }));
  }
  process.exitCode = 0;
});

function verificar(cmd, cwd) {
  const { texto, embutidos } = separarHeredocs(cmd.replace(/\r/g, "").replace(/[\\`]\n/g, " "));
  const paraProd = PROD.test(cmd);

  for (const p of partir(texto)) {
    // Texto citado com espacos e argumento (mensagem de commit etc.), nao comando.
    const nu = p.replace(/@?(["'])[\s\S]*?\1@?/g, (s) => (/\s/.test(s) ? '""' : s));

    // "bash -c '...'" e parecidos: o texto citado e comando.
    if (SHELL.test(nu)) {
      for (const [, , dentro] of p.matchAll(/(["'])([\s\S]*?)\1/g)) {
        const motivo = /\s/.test(dentro) && verificar(dentro, cwd);
        if (motivo) return motivo;
      }
    }

    const motivoAdd = verificarGitAdd(p, cwd);
    if (motivoAdd) return motivoAdd;
    if (SO_LEITURA.test(p)) continue;

    if (/(^|[\s&(\/\\.'"])gradlew?(\.bat)?(\s|$|['")])/i.test(nu)) {
      return "Bloqueado pelo projeto: nunca rodar gradle/gradlew (o app Android nao e buildado aqui; so editar o Kotlin).";
    }
    if (paraProd && COPIA.test(nu)) {
      return "Bloqueado pelo projeto: copiar arquivos para o servidor de producao so pelo deploy.ps1.";
    }
    if (paraProd && SSH.test(nu) && [p, ...embutidos].some((t) => SERVICO.test(t))) {
      return "Bloqueado pelo projeto: parar/subir o servico de producao so pelo deploy.ps1.";
    }
  }

  return null;
}

function verificarGitAdd(p, cwd) {
  const m = p.match(/^[&(\s]*git(?:\.exe)?\s+(?:-[Cc]\s+\S+\s+)*(?:add|stage)\b([\s\S]*)$/i);
  if (!m) return null;
  const args = m[1];
  if (/(^|[\s"'\/\\])marketing([\/\\\s"']|$)/i.test(args) || /\.mp4\b/i.test(args)) {
    return "Bloqueado pelo projeto: a pasta marketing/ e os videos .mp4 nunca vao para o git.";
  }
  if (!/(^|\s)(-[a-z]*A[a-z]*|--all|\.\/?|:\/|\*)(\s|$)/.test(args)) return null;

  // Com -f, o add amplo leva tambem o que o .gitignore segura.
  const forcado = /(^|\s)(-[a-zA-Z]*f[a-zA-Z]*|--force)(\s|$)/.test(args);
  let st;
  try {
    st = execSync("git status --porcelain --untracked-files=all" + (forcado ? " --ignored" : ""), {
      cwd, encoding: "utf8", maxBuffer: 64 * 1024 * 1024, stdio: ["ignore", "pipe", "ignore"],
    });
  } catch {
    return null; // fora de um repositorio git
  }
  const ruins = st.split("\n").filter((l) => /\.mp4"?\s*$/i.test(l) || /^..\s+"?marketing\//i.test(l));
  if (!ruins.length) return null;
  return "Bloqueado pelo projeto: o 'git add' amplo pegaria arquivos proibidos (" +
    ruins.slice(0, 5).map((l) => l.slice(3)).join(", ") + (ruins.length > 5 ? "..." : "") +
    "). Adicione os arquivos pelo nome.";
}

// Tira do texto o corpo dos heredocs. Corpo que vai para um shell volta como
// comando; corpo que vai para o ssh fica em "embutidos"; o resto e so texto.
function separarHeredocs(cmd) {
  const embutidos = [];
  const texto = cmd.replace(
    /^([^\n]*?)<<-?\s*(["']?)(\w+)\2([^\n]*)\n([\s\S]*?)(?:\n[ \t]*\3[ \t]*(?=\n|$)|$)/gm,
    (_, antes, _aspas, _marca, depois, corpo) => {
      if (SSH.test(antes + " ")) embutidos.push(corpo);
      const executa = SHELL.test(antes + " ") || SHELL.test(depois + " ");
      return antes + depois + (executa ? "\n" + corpo : "");
    },
  );
  return { texto, embutidos };
}

// Divide em ; & && | || e quebra de linha, sem cortar dentro de aspas.
function partir(cmd) {
  const partes = [];
  let atual = "";
  let aspas = null;
  for (const c of cmd) {
    if (aspas) {
      if (c === aspas) aspas = null;
      atual += c;
    } else if (/["']/.test(c)) {
      aspas = c;
      atual += c;
    } else if (/[;&|\n]/.test(c)) {
      partes.push(atual);
      atual = "";
    } else {
      atual += c;
    }
  }
  partes.push(atual);
  // Aspas sem par: a divisao acima nao vale; volta ao corte simples.
  if (aspas) return cmd.split(/[;&|\n]/).map((p) => p.trim()).filter(Boolean);
  return partes.map((p) => p.trim()).filter(Boolean);
}
