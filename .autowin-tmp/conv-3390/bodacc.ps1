# La seule section BODACC d'EchangesCheck, construite hors de bin\ comme le fait tests.ps1.
$s = Join-Path $pwd 'tests\EchangesCheck\binverif\Debug\net10.0-windows\'
& dotnet build tests\EchangesCheck\EchangesCheck.csproj --nologo -v:q "-p:OutputPath=$s"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& (Join-Path $s 'EchangesCheck.exe') --bodacc
exit $LASTEXITCODE
