param([ValidateSet('drive','test','calibrate','acceleration-check','oval-check','longitudinal-check','effects-check')][string]$Mode='drive',
      [string]$Profile)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$tunerPython=Join-Path $PSScriptRoot '.venv\Scripts\python.exe'
if (-not (Test-Path -LiteralPath $tunerPython)) {
    & python -m venv (Join-Path $PSScriptRoot '.venv')
    if ($LASTEXITCODE -ne 0) { throw 'Failed to create Python environment.' }
    & $tunerPython -m pip install -e '.[test]'
    if ($LASTEXITCODE -ne 0) { throw 'Failed to install dependencies.' }
}
$tunerArguments=@('-m','kart_tuner')
if ($Profile) { $tunerArguments+=@('--profile',$Profile) }
$tunerArguments+=$Mode
& $tunerPython @tunerArguments
exit $LASTEXITCODE
