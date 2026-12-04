// PreToolUse (Bash/PowerShell): bloqueia comandos que o projeto proibe.
// - gradle/gradlew: o app Android nunca e buildado aqui.
// - git add de marketing/ ou .mp4 (inclusive "git add -A/." com .mp4 nao rastreado).
// - scp/rsync/systemctl contra o servidor de producao fora do deploy.ps1.
//   Leituras por "ssh ... psql -c" continuam liberadas (tarefa de posts diarios).
const { execSync } = require("child_process");

let raw = "";
process.stdin.on("data", (c) => (raw += c));
process.stdin.on("end", () => {
  let input;
  try { input = JSON.parse(raw); } catch { process.exit(0); }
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
  process.exit(0);
});

function verificar(cmd, cwd) {
  // Cada trecho separado por ; && || | ou quebra de linha.
  const partes = cmd.split(/&&|\|\||[;|\n]/).map((p) => p.trim()).filter(Boolean);

  for (const p of partes) {
    if (/(^|[\s&\/\\.'"])gradlew?(\.bat)?(\s|$|['"])/i.test(p) && !/^\s*(git|grep|rg|cat|ls|echo|Select-String|Get-Content)\b/i.test(p)) {
      return "Bloqueado pelo projeto: nunca rodar gradle/gradlew (o app Android nao e buildado aqui; so editar o Kotlin).";
    }
  }

  for (const p of partes) {
    const m = p.match(/(^|\s)git\s+(?:-C\s+\S+\s+)?add\b(.*)$/i);
    if (!m) continue;
    const args = m[2];
    if (/marketing[\/\\]?/i.test(args) || /\.mp4\b/i.test(args)) {
      return "Bloqueado pelo projeto: a pasta marketing/ e os videos .mp4 nunca vao para o git.";
    }
    if (/(^|\s)(-A|--all|\.|:\/|-u|--update)(\s|$)/.test(args)) {
      try {
        const st = execSync("git status --porcelain --untracked-files=all", { cwd, encoding: "utf8" });
        const ruins = st.split("\n").filter((l) => /\.mp4"?\s*$/i.test(l) || /^\S*\s+"?marketing\//i.test(l));
        if (ruins.length && !/(^|\s)(-u|--update)(\s|$)/.test(args)) {
          return "Bloqueado pelo projeto: o 'git add' amplo pegaria arquivos proibidos (" +
            ruins.map((l) => l.slice(3)).join(", ") + "). Adicione os arquivos pelo nome.";
        }
      } catch { /* sem git: deixa passar */ }
    }
  }

  if (!/deploy\.ps1/i.test(cmd)) {
    const prod = /76\.13\.160\.202/;
    for (const p of partes) {
      if (!prod.test(p) && !/(^|\s)(scp|rsync)\b/i.test(p)) continue;
      if (/(^|\s)(scp|rsync)\b/i.test(p) && (prod.test(p) || prod.test(cmd))) {
        return "Bloqueado pelo projeto: copiar arquivos para o servidor de producao so pelo deploy.ps1.";
      }
      if (/(^|\s)ssh\b/i.test(p) && prod.test(p) && /\bsystemctl\b/i.test(p)) {
        return "Bloqueado pelo projeto: parar/subir o servico de producao so pelo deploy.ps1.";
      }
    }
  }
  return null;
}
