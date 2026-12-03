$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$baseUrl = 'http://127.0.0.1:5080'
$logs = Join-Path $env:RUNNER_TEMP 'sprint-auto-logs'
New-Item -ItemType Directory -Path $logs -Force | Out-Null
Remove-Item Env:ConnectionStrings__Banco, Env:Jwt__Secret -ErrorAction SilentlyContinue
$env:SprintDemo__DataPath = Join-Path $env:RUNNER_TEMP 'sprint-banco-novo'
$api = Start-Process -FilePath 'dotnet' -ArgumentList @('run','--project','.\SistemaBancario.Api','--configuration','Release','--no-build','--no-launch-profile') -WorkingDirectory $root -RedirectStandardOutput (Join-Path $logs 'api.log') -RedirectStandardError (Join-Path $logs 'erro.log') -PassThru
try {
    $pronto = $false
    for ($i = 0; $i -lt 240; $i++) {
        $api.Refresh()
        if ($api.HasExited) { throw "A API encerrou na inicializacao (codigo $($api.ExitCode))." }
        try {
            $health = Invoke-RestMethod "$baseUrl/api/health" -TimeoutSec 2
            if ($health.status -eq 'ok') { $pronto = $true; break }
        } catch { Start-Sleep -Seconds 2 }
    }
    if (-not $pronto) { throw 'A API nao ficou pronta no tempo previsto.' }

    $ui = Invoke-WebRequest "$baseUrl/"
    if ($ui.Content -notmatch 'data-app="sistema-bancario"') { throw 'O frontend nao foi servido.' }
    $swagger = Invoke-WebRequest "$baseUrl/swagger/index.html"
    if ($swagger.Content -notmatch 'swagger-assets/console.js') { throw 'O painel de autorizacao nao foi carregado.' }
    $spec = Invoke-RestMethod "$baseUrl/swagger/v1/swagger.json"
    if ($spec.components.securitySchemes.Bearer.scheme -ne 'bearer') { throw 'O Swagger nao declarou o JWT.' }
    $semToken = Invoke-WebRequest "$baseUrl/api/contas" -Method POST -ContentType 'application/json' -Body '{"tipo":"CORRENTE"}' -SkipHttpErrorCheck
    if ($semToken.StatusCode -ne 401) { throw 'Endpoint de contas respondeu sem token.' }

    $reg = Invoke-RestMethod "$baseUrl/api/auth/registrar" -Method POST -ContentType 'application/json' -Body '{"nome":"Cliente teste Windows","cpf":"00000000001","senha":"TesteFicticio12"}'
    if (-not $reg.token) { throw 'O JWT automatico nao foi emitido.' }
    $login = Invoke-RestMethod "$baseUrl/api/auth/login" -Method POST -ContentType 'application/json' -Body '{"cpf":"00000000001","senha":"TesteFicticio12"}'
    if (-not $login.token) { throw 'O login para o Swagger nao retornou o JWT.' }
    $auth = @{ Authorization = "Bearer $($login.token)" }
    $conta = Invoke-RestMethod "$baseUrl/api/contas" -Method POST -Headers $auth -ContentType 'application/json' -Body '{"tipo":"CORRENTE"}'
    $rota = "$baseUrl/api/contas/$($conta.numeroConta)"
    Invoke-RestMethod "$rota/depositos" -Method POST -Headers $auth -ContentType 'application/json' -Body '{"valor":100}' | Out-Null
    $saque = Invoke-RestMethod "$rota/saques" -Method POST -Headers $auth -ContentType 'application/json' -Body '{"valor":10}'
    if ($saque.saldo -ne 87.50) { throw 'Saldo incorreto apos saque de teste.' }
    $historico = Invoke-RestMethod "$rota/transacoes" -Headers $auth
    if ($historico.Count -ne 2) { throw 'As duas transacoes nao foram persistidas.' }
    Write-Host 'Windows: MySQL portatil, migrations, JWT, interface, deposito e saque validados.'
}
finally {
    $api.Refresh()
    if (-not $api.HasExited) { & taskkill.exe /PID $api.Id /T /F | Out-Null }
    Get-Content (Join-Path $logs 'api.log'), (Join-Path $logs 'erro.log') -ErrorAction SilentlyContinue
    Get-Content (Join-Path $env:SprintDemo__DataPath 'mysql.log') -Tail 25 -ErrorAction SilentlyContinue
}
