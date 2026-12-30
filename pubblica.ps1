# Crea pubblicato\Strofa.exe, un solo file che comprende il runtime. Serve l'SDK di .NET 10.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Invoke-Step { & dotnet @args; if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) non riuscito" } }

# Prima gli shader, che viaggiano compilati dentro il programma.
Invoke-Step run --project prove -c Release -- shader app\Render\Shaders.bin
Invoke-Step publish app\Strofa.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:PublishTrimmed=true -p:TrimMode=partial -p:DebugType=none -p:TreatWarningsAsErrors=false -o pubblicato
Get-Item pubblicato\Strofa.exe | Select-Object FullName, Length
