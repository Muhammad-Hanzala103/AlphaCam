$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
New-Item -ItemType Directory -Force .work | Out-Null
$model='.work/person.onnx'
$sha='3241AC4AD8AA35BDAF33946776DB29F7C283A413AA0B0DACB9483594B4531AAD'
if(!(Test-Path $model)){
    Invoke-WebRequest 'https://huggingface.co/onnx-community/mediapipe_selfie_segmentation/resolve/be49485c8e027524be38591817fc5cd31bd9d00e/onnx/model.onnx' -OutFile $model
}
if((Get-FileHash $model).Hash -ne $sha){throw 'Invalid portrait model'}
$assets='android/app/src/main/assets'
Copy-Item $model "$assets/person.onnx" -Force
Copy-Item docs/Apache.txt,docs/NOTICES.txt $assets -Force
foreach($notice in @(
    @('LICENSE','OnnxLicense.txt','2F07C72751AED99790B8A4869CF2311DF85A860B22DED05FA22803587A48922C'),
    @('ThirdPartyNotices.txt','OnnxNotices.txt','0E07B95F3A8D6230037707C5C4A2B554D12C4CB67369669AC255635528FFCEE2')
)){
    $local=".work/$($notice[1])"
    if(!(Test-Path $local)){Invoke-WebRequest "https://raw.githubusercontent.com/microsoft/onnxruntime/v1.24.3/$($notice[0])" -OutFile $local}
    if((Get-FileHash $local).Hash -ne $notice[2]){throw 'Invalid runtime notices'}
    Copy-Item $local $assets -Force
}
