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
    @('ThirdPartyNotices.txt','OnnxNotices.txt','D8696258AFCF9DF7827A5E01D6B6D55EE9B461B4E82020F5F48242DEB9CC2270')
)){
    $local=".work/1.32.0-$($notice[1])"
    if(!(Test-Path $local)){Invoke-WebRequest "https://raw.githubusercontent.com/microsoft/onnxruntime/v1.32.0/$($notice[0])" -OutFile $local}
    if((Get-FileHash $local).Hash -ne $notice[2]){throw 'Invalid runtime notices'}
    Copy-Item $local $assets -Force
}
# Google MediaPipe float16 model bundles. Load only when a corresponding effect is active.
foreach($entry in @(
    @('face_landmarker','64184E229B263107BC2B804C6625DB1341FF2BB731874B0BCC2FE6544E0BC9FF'),
    @('hand_landmarker','FBC2A30080C3C557093B5DDFC334698132EB341044CCEE322CCF8BCF3607CDE1')
)){
    $name=$entry[0]
    $file=".work/$name.task"
    if(!(Test-Path $file)){
        Invoke-WebRequest "https://storage.googleapis.com/mediapipe-models/$name/$name/float16/1/$name.task" -OutFile $file
    }
    if((Get-FileHash $file).Hash -ne $entry[1]){throw "Invalid model $name"}
    Copy-Item $file $assets -Force
}
