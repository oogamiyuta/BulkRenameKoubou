# インストーラー(MSI)ビルド手順
# 前提: Visual Studio 2026 (VS18) + Microsoft Visual Studio Installer Projects 拡張機能
# vdproj は dotnet CLI ではビルドできないため、devenv.com でビルドする。
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent

# 1. アプリを publish (vdproj が参照する場所へ)
dotnet publish "$root\BulkRenameKoubou.vbproj" -c Release -r win-x64 --self-contained false
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

# 2. vdproj を devenv でビルド
$devenv = Get-ChildItem "C:\Program Files\Microsoft Visual Studio" -Recurse -Filter devenv.com -ErrorAction SilentlyContinue |
    Select-Object -First 1 -ExpandProperty FullName
if (-not $devenv) { throw "devenv.com が見つかりません。Visual Studio を確認してください。" }
& $devenv "$root\BulkRenameKoubouSetup.sln" /build "Release|Any CPU"
if ($LASTEXITCODE -ne 0) { throw "vdproj build failed" }
if (-not (Test-Path "$PSScriptRoot\Release\BulkRenameKoubouSetup.msi")) {
    throw "MSIが生成されませんでした。Visual Studio Installer Projects 拡張機能が入っているか確認してください。"
}
Write-Host "MSI: $PSScriptRoot\Release\BulkRenameKoubouSetup.msi"
