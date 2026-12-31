$ErrorActionPreference="Stop"
Set-Location (Split-Path $PSScriptRoot)
Copy-Item android/app/src/main/assets/fonts/heading-font-license.txt,android/app/src/main/assets/fonts/latin-font-license.txt dist/Windows/ -Force
Copy-Item scripts/Register.ps1 dist/Windows/ -Force
Copy-Item scripts/*.cmd dist/Windows/ -Force
Copy-Item docs/QUICKSTART.md,docs/NOTICES.txt dist/ -Force
Copy-Item docs/LLVM.txt,docs/Apache.txt dist/ -Force
'{"version":"0.11.1","android":"debug","windows":"x64","runtime":".NET Desktop 11","signing":"Windows unsigned"}' | Set-Content dist/version.json -Encoding ascii
Get-ChildItem -File -Recurse dist | Where-Object Name -NE 'SHA256SUMS.txt' | Sort-Object FullName | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash $_.FullName).Hash,$_.FullName.Substring((Resolve-Path dist).Path.Length+1)
} | Set-Content dist/SHA256SUMS.txt -Encoding ascii
Compress-Archive -Path dist/* -DestinationPath 'AlphaCam.zip' -Force
