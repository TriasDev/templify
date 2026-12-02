#!/usr/bin/env bash
# The builder package depends on the core version in TriasDev.Templify.csproj. That version must be on nuget.org, and
# the core source must not have changed since its tag: otherwise the builder would rely on core features no published
# core has (release core first). Runs on the builder release PR (ci.yml) and before publishing (release-please.yml).
set -euo pipefail
core=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/TriasDev.Templify/TriasDev.Templify.csproj | head -1)
echo "Core version: $core"
if ! curl -fsS https://api.nuget.org/v3-flatcontainer/triasdev.templify/index.json | grep -q "\"$core\""; then
  echo "::error::TriasDev.Templify $core is not on nuget.org. Release core first."
  exit 1
fi
if ! git diff --quiet "v$core" HEAD -- 'src/TriasDev.Templify/*.cs'; then
  echo "::error::The core source changed since v$core. Release core first, then the builder."
  git diff --stat "v$core" HEAD -- 'src/TriasDev.Templify/*.cs'
  exit 1
fi
