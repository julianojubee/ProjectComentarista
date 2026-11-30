$ErrorActionPreference = "Stop"

Write-Host "==> Compilando..." -ForegroundColor Cyan
Set-Location "C:\GitHub\ProjectComentarista\ControleFutebolWeb"

# Limpa o publish anterior: dotnet publish NAO remove arquivos antigos, e uma
# pasta suja ja mandou binarios de janeiro (incl. a DLL falsa NpgsqlVault) pra
# producao em 11/07/2026.
if (Test-Path ./publish) { Remove-Item -Recurse -Force ./publish }

dotnet publish -c Release -o ./publish
# $ErrorActionPreference nao cobre exe nativo: sem esta checagem, um publish
# falho (ex.: arquivo travado pelo app rodando) seguia para o scp com o
# publish velho. Foi exatamente o que aconteceu em 11/07/2026.
if ($LASTEXITCODE -ne 0) {
    Write-Host "==> FALHA no dotnet publish - deploy abortado (nada foi enviado)." -ForegroundColor Red
    exit 1
}

# Para o servico ANTES de copiar: trocar as DLLs com o app rodando derrubava
# o processo antigo com BadImageFormatException ("Index not found") no
# shutdown (visto nos deploys de 29/11/2026). O site fica fora do ar so
# durante a copia.
Write-Host "==> Parando servico..." -ForegroundColor Cyan
ssh root@76.13.160.202 "systemctl stop analisedecraque"
if ($LASTEXITCODE -ne 0) {
    Write-Host "==> FALHA ao parar o servico - deploy abortado (nada foi enviado)." -ForegroundColor Red
    exit 1
}

Write-Host "==> Enviando arquivos para o servidor..." -ForegroundColor Cyan
scp -r "C:/GitHub/ProjectComentarista/ControleFutebolWeb/publish/*" root@76.13.160.202:/var/www/analisedecraque/
$scpFalhou = $LASTEXITCODE -ne 0

# Sobe o servico mesmo se o scp falhou: o site nao pode ficar parado
# esperando alguem perceber. O /health abaixo diz se a versao no ar subiu.
Write-Host "==> Iniciando servico..." -ForegroundColor Cyan
ssh root@76.13.160.202 "systemctl start analisedecraque"

if ($scpFalhou) {
    Write-Host "==> FALHA no scp: a copia pode ter ficado pela metade. Servico religado; rode o deploy de novo." -ForegroundColor Red
    exit 1
}

# Verificação pós-deploy: consulta /health (que também checa a conexão com o
# Postgres) até responder 200. Se não subir em ~60s, o deploy FALHOU — o
# serviço provavelmente está caindo em loop; ver: ssh root@76.13.160.202
# "journalctl -u analisedecraque -n 50 --no-pager"
Write-Host "==> Verificando saude da aplicacao..." -ForegroundColor Cyan
$healthUrl = "https://analisedecraque.cloud/health"
$ok = $false
foreach ($tentativa in 1..12) {
    Start-Sleep -Seconds 5
    try {
        $resp = Invoke-WebRequest -Uri $healthUrl -UseBasicParsing -TimeoutSec 5
        if ($resp.StatusCode -eq 200) { $ok = $true; break }
    } catch {
        Write-Host "    tentativa $tentativa/12: aplicacao ainda nao respondeu..." -ForegroundColor DarkGray
    }
}

if ($ok) {
    Write-Host "==> Deploy concluido! ($healthUrl respondeu 200)" -ForegroundColor Green
} else {
    Write-Host "==> DEPLOY COM PROBLEMA: $healthUrl nao respondeu 200 em 60s." -ForegroundColor Red
    Write-Host "    Diagnostico: ssh root@76.13.160.202 'journalctl -u analisedecraque -n 50 --no-pager'" -ForegroundColor Yellow
    exit 1
}
