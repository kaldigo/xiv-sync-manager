$ErrorActionPreference = 'Stop'
foreach ($project in @('IndexRetention.Tests', 'ConfigurationSave.Tests', 'Coordinator.Tests')) {
    dotnet run --project "tests/$project" --configuration Release
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
python -m unittest discover -s scripts/tests -v
if ($LASTEXITCODE) { exit $LASTEXITCODE }
python -m unittest discover -s tools/tests -v
if ($LASTEXITCODE) { exit $LASTEXITCODE }

$actual = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $PWD 'src/bin/x64/Release/XivSyncManager.dll')).Version.ToString()
if ($env:EXPECTED_PLUGIN_VERSION) {
    if ($actual -ne $env:EXPECTED_PLUGIN_VERSION) { throw "DLL version $actual differs from release version $env:EXPECTED_PLUGIN_VERSION" }
}
python tools/package_release.py --tag "v$actual"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
