@echo off
rem Copinha masculina: sincronizacao diaria pelo ogol (placar, lances, escalacao, numeros).
rem Chamado pela tarefa "Copinha masculina - sync ogol" do Agendador de Tarefas do
rem Windows, todos os dias as 0h30, depois do ultimo jogo. Roda nesta maquina porque o ogol barra o IP do VPS.
rem
rem O SQL vai para o banco pelo ssh com chave (sem senha). Se o Python falhar no
rem meio, o psql recebe um "begin" sem "commit" e nada e gravado.
rem
rem Log: %LOCALAPPDATA%\ProjectComentarista\copinha-masculina-sync.log
setlocal
set "PASTA_LOG=%LOCALAPPDATA%\ProjectComentarista"
set "LOG=%PASTA_LOG%\copinha-masculina-sync.log"
set "PYTHON=%LOCALAPPDATA%\Programs\Python\Python312\python.exe"
set "SSH=%WINDIR%\System32\OpenSSH\ssh.exe"
set PYTHONIOENCODING=utf-8

if not exist "%PASTA_LOG%" mkdir "%PASTA_LOG%"
cd /d "%~dp0.."

rem Python e ssh rodam ao mesmo tempo (pipe) e o Windows nao deixa os dois
rem escreverem no mesmo arquivo: cada um tem o seu, e o log junta no fim.
set "TMP_PY=%PASTA_LOG%\copinha-masculina-sync-python.tmp"
set "TMP_SQL=%PASTA_LOG%\copinha-masculina-sync-psql.tmp"

echo.>> "%LOG%"
echo ===== %date% %time% =====>> "%LOG%"
"%PYTHON%" -I scripts\copinha-masculina-ogol-sync.py 2> "%TMP_PY%" | "%SSH%" -o BatchMode=yes -o ConnectTimeout=30 -o ServerAliveInterval=30 root@76.13.160.202 "sudo -u postgres psql -d projectcomentarista -v ON_ERROR_STOP=1 -f -" > "%TMP_SQL%" 2>&1
set "SAIDA=%errorlevel%"
type "%TMP_PY%" >> "%LOG%"
type "%TMP_SQL%" >> "%LOG%"
del "%TMP_PY%" "%TMP_SQL%" 2> nul
echo ===== fim (codigo %SAIDA%) =====>> "%LOG%"
exit /b %SAIDA%
