#!/usr/bin/env bash
# The packed builder package must depend on the core version in TriasDev.Templify.csproj (a global -p:Version would
# also version the referenced core project). Usage: check-builder-package.sh <artifacts dir> <builder version>
set -euo pipefail
dir=$1
version=$2
core=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/TriasDev.Templify/TriasDev.Templify.csproj | head -1)
nuspec=$(unzip -p "$dir/TriasDev.Templify.Builder.$version.nupkg" '*.nuspec')
echo "$nuspec" | grep -q "id=\"TriasDev.Templify\" version=\"$core\"" \
  || { echo "::error::TriasDev.Templify.Builder $version does not depend on TriasDev.Templify $core"; echo "$nuspec" | grep -i dependency; exit 1; }
testing=$(unzip -p "$dir/TriasDev.Templify.Builder.Testing.$version.nupkg" '*.nuspec')
echo "$testing" | grep -q "id=\"TriasDev.Templify.Builder\" version=\"$version\"" \
  || { echo "::error::TriasDev.Templify.Builder.Testing $version does not depend on TriasDev.Templify.Builder $version"; exit 1; }
echo "Builder $version depends on core $core; the test kit on builder $version."
