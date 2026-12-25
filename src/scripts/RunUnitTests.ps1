# Run all unit tests in the solution. The UI tests (test category "UI") are skipped: they need the
# complete running system and empty all Pitstop databases. To run those, see "Running the tests" in the README.
# Extra arguments are passed on to dotnet test, for example: ./RunUnitTests.ps1 --no-build

# Resolve the src folder from the location of this script, so it works from any directory.
# Push-Location/Pop-Location return the caller to their own folder afterwards.
Push-Location (Join-Path $PSScriptRoot '..')
try {
    dotnet test pitstop.sln --filter "TestCategory!=UI" @args
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
