# Configura los secretos de DESARROLLO de la API con dotnet user-secrets (fuera del repositorio).
# - Genera localmente una clave JWT aleatoria de 256 bits (generador criptográfico del sistema).
# - Guarda la cadena de conexión a SQL Server Express con autenticación de Windows (sin contraseña).
# Nunca muestra los valores: al final lista solo los NOMBRES de los secretos.
# Compatible con Windows PowerShell 5.1 y PowerShell 7. Uso: & .\tools\configurar-secretos.ps1
param(
    [string]$Connection = 'Server=.\SQLEXPRESS;Database=CanchaPro;Trusted_Connection=True;TrustServerCertificate=True',
    [switch]$KeepExistingJwtKey
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\src\CanchaPro.Api'

$names = @(dotnet user-secrets --project $project list 2>$null | ForEach-Object { ($_ -split ' = ')[0] })
if ($KeepExistingJwtKey -and $names -contains 'Jwt:SigningKey') {
    Write-Host 'Jwt:SigningKey ya existe: se conserva.'
} else {
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    $bytes = New-Object byte[] 32
    $rng.GetBytes($bytes); $rng.Dispose()
    $key = [Convert]::ToBase64String($bytes)
    [Array]::Clear($bytes, 0, $bytes.Length)
    dotnet user-secrets --project $project set 'Jwt:SigningKey' $key | Out-Null
    Remove-Variable key, bytes
    Write-Host 'Jwt:SigningKey configurada (256 bits).'
}

dotnet user-secrets --project $project set 'ConnectionStrings:CanchaPro' $Connection | Out-Null
Write-Host 'ConnectionStrings:CanchaPro configurada.'

Write-Host 'Secretos configurados (solo nombres):'
dotnet user-secrets --project $project list | ForEach-Object { '  - ' + ($_ -split ' = ')[0] }
