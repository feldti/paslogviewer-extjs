#!/usr/bin/env bash
set -euo pipefail

# Absoluter Pfad zum Verzeichnis, in dem dieses Script liegt.
# Wichtig: darauf basieren ab jetzt ALLE Pfade – unabhängig davon,
# aus welchem Working Directory heraus das Script aufgerufen wird.
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

CONFIGURATION="Release"

# Liegt außerhalb jedes Projektverzeichnisses -> wird von den
# SDK-Default-Globs (**/* im Projektordner) nie mit eingesammelt.
OUTPUT_ROOT="${SCRIPT_DIR}/publish"

PROJECTS=(
 "${SCRIPT_DIR}/PgDataViewer.Api.csproj"
)

FRAMEWORKS=(
  "net8.0"
  "net10.0"
)

RIDS=(
  "win-x64"
  "linux-x64"
  "linux-arm64"
)

rm -rf "$OUTPUT_ROOT"

for project in "${PROJECTS[@]}"; do
  project_name=$(basename "$project" .csproj)
  project_dir=$(dirname "$project")

  for framework in "${FRAMEWORKS[@]}"; do
    for rid in "${RIDS[@]}"; do
      out_dir="$OUTPUT_ROOT/$framework/$rid/$project_name"
      echo "==> Publishing $project_name | $framework | $rid"

      rm -rf "$out_dir"

      dotnet publish "$project" \
        -c "$CONFIGURATION" \
        -f "$framework" \
        -r "$rid" \
        --self-contained true \
        -p:PublishSingleFile=true \
        -p:IncludeNativeLibrariesForSelfExtract=true \
        -o "$out_dir"
    done
  done
done

echo "Fertig. Output unter $OUTPUT_ROOT/<framework>/<rid>/<projekt>"
