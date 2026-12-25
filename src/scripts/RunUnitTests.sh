#!/bin/bash

# Run all unit tests in the solution. The UI tests (test category "UI") are skipped: they need the
# complete running system and empty all Pitstop databases. To run those, see "Running the tests" in the README.
# Extra arguments are passed on to dotnet test, for example: ./RunUnitTests.sh --no-build

# Resolve the src folder from the location of this script, so it works from any directory.
cd "$(dirname "$0")/.." || exit 1

dotnet test pitstop.sln --filter "TestCategory!=UI" "$@"
