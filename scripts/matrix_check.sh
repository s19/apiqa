#!/usr/bin/env bash
# Матричная проверка переносимости (ТЗ 2.3.8, port.adaptability):
# собирает образ с каждым значением build-аргумента и считает долю успешных сборок.
# Результат: matrix_results.json {"passed":N,"total":M,"results":{"<value>":true|false}}
#
# Переменные (все необязательные):
#   MATRIX_VALUES   список значений через запятую (10.0,10.0-bookworm-slim,10.0-noble)
#   BUILD_ARG_NAME  имя build-аргумента Dockerfile (DOTNET_TAG)
#   DOCKERFILE      путь к Dockerfile (Dockerfile)
#   CONTEXT         контекст сборки (.)
#   MATRIX_OUT      файл результата (matrix_results.json)
set -u
VALUES="${MATRIX_VALUES:-10.0,10.0-bookworm-slim,10.0-noble}"
ARG_NAME="${BUILD_ARG_NAME:-DOTNET_TAG}"
DOCKERFILE="${DOCKERFILE:-Dockerfile}"
CONTEXT="${CONTEXT:-.}"
OUT="${MATRIX_OUT:-matrix_results.json}"

passed=0; total=0; items=""
IFS=',' read -ra ARR <<< "$VALUES"
for v in "${ARR[@]}"; do
  v="$(echo "$v" | xargs)"; [ -z "$v" ] && continue
  total=$((total+1))
  tag="apiq-matrix:$(echo "$v" | tr -c 'A-Za-z0-9_.-' '_')"
  if docker build -q --build-arg "${ARG_NAME}=${v}" -f "$DOCKERFILE" -t "$tag" "$CONTEXT" >/dev/null 2>matrix_build.err; then
    ok=true; passed=$((passed+1))
  else
    ok=false; echo "matrix: сборка с ${ARG_NAME}=${v} не удалась:" >&2; tail -n 5 matrix_build.err >&2
  fi
  docker rmi -f "$tag" >/dev/null 2>&1 || true
  items="${items}${items:+,}\"${v}\":${ok}"
  echo "matrix: ${ARG_NAME}=${v} → ${ok}"
done
printf '{"passed":%d,"total":%d,"results":{%s}}\n' "$passed" "$total" "$items" > "$OUT"
[ "$total" -gt 0 ] || { echo "matrix: пустой MATRIX_VALUES" >&2; exit 2; }
exit 0
