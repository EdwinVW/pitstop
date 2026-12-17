#!/bin/bash

# Update dependencies to prevent security vulnerabilities in (transient) dependencies

cd ..

dotnet package update --vulnerable
