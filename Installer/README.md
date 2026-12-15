# インストーラー

`BulkRenameKoubouSetup.vdproj` は Visual Studio Installer Projects 形式のセットアッププロジェクトです。

## ビルド手順

1. Visual Studio 2026 (VS18) と拡張機能「Microsoft Visual Studio Installer Projects」を用意する
2. PowerShell で `Installer\build.ps1` を実行する
   - `dotnet publish -c Release -r win-x64` で実行ファイルを用意し、vdproj が参照する
   - `devenv.com` でセットアップ用ソリューションを Release ビルドする
   - 拡張機能が入っていない環境ではプロジェクトが読み込まれず、MSIは生成されません
3. `Installer\Release\BulkRenameKoubouSetup.msi` が生成される

前提条件として .NET デスクトップランタイム 10.0 (x64) を確認します。
