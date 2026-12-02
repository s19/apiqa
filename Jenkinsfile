// Jenkinsfile — оценка качества и безопасности REST API (8 групп ТЗ).
// Короткий сценарий (логин+пароль, балл vs рекомендуемый 85): scripts/pipeline_evaluate.py
//
// Что делает пайплайн:
//   1. получает активные эндпоинты проекта из backend (GET /api/projects/{id}/endpoints);
//   2. статический анализ: Spectral (OpenAPI lint), oasdiff (обратная совместимость),
//      semgrep (секреты), матричная сборка Docker, проверка docker compose;
//   3. для каждого эндпоинта запускает k6 (tests/load_test.js) → k6_summary.json;
//   4. (опционально) запускает ZAP-скан через backend: POST /api/security/scan/{id};
//   5. scripts/collect_metrics.py собирает метрики 8 групп и POST /api/quality/assess/{id};
//   6. Quality Gate: GET /api/quality/latest/{id} → FAIL (и WARN при FAIL_ON_WARN) валит сборку.
//
// Требования к агенту: docker, python3 (+ PyYAML, если OpenAPI в YAML), curl, bash.
// Credentials Jenkins:
//   QUALITY_API_KEY_CI        (Secret text) — ключ роли ci для backend (заголовок X-Api-Key);
//   параметр TARGET_AUTH_CRED_ID (необязательно) — id Secret text c ЗАГОЛОВКОМ авторизации
//   тестируемого API в формате "Authorization: Bearer ..." (передаётся только в k6).

pipeline {
    agent any

    options {
        timestamps()
        timeout(time: 60, unit: 'MINUTES')
        buildDiscarder(logRotator(numToKeepStr: '30'))
    }

    parameters {
        string(name: 'BACKEND_URL', defaultValue: 'http://gateway:8080', description: 'URL Gateway или API оценки качества')
        string(name: 'PROJECT_ID', defaultValue: '', description: 'ID проекта в backend (обязательно)')
        choice(name: 'RUN_MODE', choices: ['ALL_ENDPOINTS', 'SINGLE_ENDPOINT'], description: 'Все активные эндпоинты или один')
        string(name: 'ENDPOINT_ID', defaultValue: '', description: 'ID эндпоинта (для SINGLE_ENDPOINT)')
        booleanParam(name: 'FAIL_ON_WARN', defaultValue: true, description: 'Считать статус WARN ошибкой сборки')
        string(name: 'QUALITY_CRED_ID', defaultValue: 'QUALITY_API_KEY_CI', description: 'ID Jenkins Credentials (Secret text) с ключом роли ci')

        string(name: 'OPENAPI_FILE', defaultValue: 'openapi.yaml', description: 'OpenAPI-спецификация в репозитории (json/yaml)')
        string(name: 'BASELINE_SPEC', defaultValue: 'baseline/openapi.yaml', description: 'Предыдущая версия спецификации для oasdiff')
        string(name: 'SPECTRAL_RULESET', defaultValue: '', description: 'Файл правил Spectral (пусто — spectral:oas)')
        string(name: 'MATRIX_VALUES', defaultValue: '10.0,10.0-bookworm-slim,10.0-noble', description: 'Значения build-аргумента для матричной сборки')
        string(name: 'BUILD_ARG_NAME', defaultValue: 'DOTNET_TAG', description: 'Имя build-аргумента Dockerfile')

        choice(name: 'K6_RUNNER', choices: ['docker', 'local'], description: 'Как запускать k6')
        string(name: 'K6_DOCKER_IMAGE', defaultValue: 'grafana/k6:0.54.0', description: 'Образ k6')
        string(name: 'EXPECTED_STATUSES', defaultValue: '200', description: 'Ожидаемые коды успеха эндпоинта')
        string(name: 'REQUEST_BODY', defaultValue: '', description: 'Тело запроса (POST/PUT) в JSON')
        string(name: 'REQUIRED_FIELDS', defaultValue: '', description: 'Обязательные поля ответа через запятую (или SCHEMA_FILE)')
        string(name: 'SCHEMA_FILE', defaultValue: '', description: 'JSON Schema ответа (файл в репозитории)')
        string(name: 'SLA_P95_MS', defaultValue: '500', description: 'p95-порог для thresholds k6, мс')
        string(name: 'STAGE_SEC', defaultValue: '20', description: 'Длительность каждой ступени нагрузки, с')
        string(name: 'TARGET_AUTH_CRED_ID', defaultValue: '', description: 'Credentials ID с заголовком авторизации тестируемого API')

        string(name: 'TARGET_CONTAINER', defaultValue: '', description: 'Имя контейнера тестируемого сервиса (docker stats → CPU/память)')
        string(name: 'CPU_MEM_FALLBACK', defaultValue: '', description: 'Явное значение 0..1, если замер CPU/памяти невозможен (будет предупреждение)')
        string(name: 'MTTR_MINUTES', defaultValue: '', description: 'MTTR в минутах (из системы инцидентов); пусто — штраф не применяется, предупреждение')
        string(name: 'COMPOSE_DRYRUN_ENV', defaultValue: 'API_KEY_CI=dryrun API_KEY_VIEWER=dryrun ZAP_API_KEY=dryrun', description: 'Фиктивные переменные для docker compose config (только проверка структуры)')
        booleanParam(name: 'USE_ZAP', defaultValue: true, description: 'Запускать ZAP-скан через backend')
        booleanParam(name: 'RUN_MATRIX', defaultValue: true, description: 'Матричная сборка Docker (port.adaptability)')
    }

    environment {
        API_BASE = "${params.BACKEND_URL}/api"
        OUT_DIR  = "quality-out"
    }

    stages {

        stage('Init') {
            steps {
                script {
                    if (!params.PROJECT_ID?.trim()) { error('PROJECT_ID обязателен') }
                    if (params.RUN_MODE == 'SINGLE_ENDPOINT' && !params.ENDPOINT_ID?.trim()) {
                        error('Для RUN_MODE=SINGLE_ENDPOINT укажите ENDPOINT_ID')
                    }
                    if (!params.REQUIRED_FIELDS?.trim() && !params.SCHEMA_FILE?.trim()) {
                        error('Укажите REQUIRED_FIELDS или SCHEMA_FILE: без них k6 не оценит полноту/корректность ответа')
                    }
                }
                sh 'rm -rf "$OUT_DIR" && mkdir -p "$OUT_DIR"'
            }
        }

        stage('Resolve endpoints') {
            steps {
                withCredentials([string(credentialsId: params.QUALITY_CRED_ID, variable: 'QKEY')]) {
                    script {
                        def only = params.RUN_MODE == 'SINGLE_ENDPOINT' ? params.ENDPOINT_ID.trim() : ''
                        def tsv = ''
                        withEnv(["ONLY=${only}"]) {
                            tsv = sh(returnStdout: true, script: '''
                                set -e
                                curl -sf -H "X-Api-Key: $QKEY" "$API_BASE/projects/$PROJECT_ID/endpoints" \
                                  | python3 scripts/list_endpoints.py --only "$ONLY"
                            ''').trim()
                        }
                        def list = []
                        tsv.split('\n').each { line ->
                            def p = line.split('\t')
                            list << [id: p[0], method: p[1], url: p[2]]
                        }
                        env.ENDPOINTS = list.collect { "${it.id}|${it.method}|${it.url}" }.join('\n')
                        echo "Эндпоинтов к проверке: ${list.size()}"
                    }
                }
            }
        }

        stage('Static analysis') {
            parallel {
                stage('Spectral (OpenAPI lint)') {
                    steps {
                        sh '''
                            RULES=""
                            [ -n "$SPECTRAL_RULESET" ] && RULES="--ruleset /work/$SPECTRAL_RULESET"
                            # код выхода spectral != 0 при ошибках — это данные для метрики, а не отказ шага
                            docker run --rm -v "$PWD:/work" -w /work stoplight/spectral:6 \
                              lint "$OPENAPI_FILE" $RULES -f json -o "$OUT_DIR/spectral.json" || true
                            [ -s "$OUT_DIR/spectral.json" ] || echo '[]' > "$OUT_DIR/spectral.json"
                        '''
                    }
                }
                stage('oasdiff (backward compatibility)') {
                    steps {
                        sh '''
                            if [ -f "$BASELINE_SPEC" ]; then
                              docker run --rm -v "$PWD:/work" -w /work tufin/oasdiff:v1.10.23 \
                                breaking "$BASELINE_SPEC" "$OPENAPI_FILE" -f json > "$OUT_DIR/oasdiff.json" || true
                              [ -s "$OUT_DIR/oasdiff.json" ] || echo '[]' > "$OUT_DIR/oasdiff.json"
                            else
                              echo "BASELINE_SPEC ($BASELINE_SPEC) не найден — backwardCompatibility не будет вычислена"
                            fi
                        '''
                    }
                }
                stage('semgrep (secrets)') {
                    steps {
                        sh '''
                            docker run --rm -v "$PWD:/src" -w /src returntocorp/semgrep:1.90.0 \
                              semgrep scan --config p/secrets --json --quiet -o "$OUT_DIR/semgrep.json" . || true
                            [ -s "$OUT_DIR/semgrep.json" ] || echo '{"results":[]}' > "$OUT_DIR/semgrep.json"
                        '''
                    }
                }
                stage('Docker compose dry-run') {
                    steps {
                        sh '''
                            # фиктивные значения нужны только для проверки структуры compose (переменные с :? )
                            if env $COMPOSE_DRYRUN_ENV docker compose config -q 2>"$OUT_DIR/compose.err"; then echo 1 > "$OUT_DIR/compose_ok"; else echo 0 > "$OUT_DIR/compose_ok"; fi
                        '''
                    }
                }
                stage('Matrix build') {
                    when { expression { params.RUN_MATRIX } }
                    steps {
                        sh 'MATRIX_VALUES="$MATRIX_VALUES" BUILD_ARG_NAME="$BUILD_ARG_NAME" MATRIX_OUT="$OUT_DIR/matrix_results.json" bash scripts/matrix_check.sh'
                    }
                }
            }
        }

        stage('Per-endpoint evaluation') {
            steps {
                script {
                    def rows = env.ENDPOINTS.split('\n').collect { it.split('\\|') }
                    def failed = []
                    def warned = []
                    for (r in rows) {
                        def id = r[0]; def method = r[1]; def url = r[2]
                        stage("Endpoint ${id} ${method}") {
                            runK6(id, method, url)
                            if (params.USE_ZAP) { zapScan(id) }
                            assess(id)
                            def rc = gate(id)
                            if (rc == 10) { warned << id }
                            else if (rc != 0) { failed << id }
                        }
                    }
                    if (failed) { error("Quality Gate: FAIL для эндпоинтов ${failed}") }
                    if (warned) { unstable("Quality Gate: WARN для эндпоинтов ${warned}") }
                }
            }
        }
    }

    post {
        always {
            archiveArtifacts artifacts: 'quality-out/**', allowEmptyArchive: true
        }
    }
}

// ───────────────────────── вспомогательные функции ─────────────────────────

def runK6(String id, String method, String url) {
    def body = {
        withEnv([
            "EP_ID=${id}", "EP_METHOD=${method}", "EP_URL=${url}",
            "K6_SUMMARY=${env.OUT_DIR}/k6_summary_${id}.json"
        ]) {
            // k6 завершается кодом 99 при нарушении thresholds — это информация, а не отказ шага
            sh '''
                set +e
                if [ "$K6_RUNNER" = "docker" ]; then
                  docker run --rm --network host -v "$PWD:/work" -w /work \
                    -e TARGET_URL="$EP_URL" -e METHOD="$EP_METHOD" -e REQUEST_BODY \
                    -e EXPECTED_STATUSES -e REQUIRED_FIELDS -e SCHEMA_FILE -e SLA_P95_MS -e STAGE_SEC \
                    -e TARGET_AUTH_HEADER -e SUMMARY_FILE="$K6_SUMMARY" \
                    "$K6_DOCKER_IMAGE" run tests/load_test.js
                else
                  TARGET_URL="$EP_URL" METHOD="$EP_METHOD" SUMMARY_FILE="$K6_SUMMARY" k6 run tests/load_test.js
                fi
                rc=$?
                [ $rc -eq 0 ] || [ $rc -eq 99 ] || { echo "k6 завершился с кодом $rc"; exit $rc; }
                [ -s "$K6_SUMMARY" ] || { echo "k6 не создал $K6_SUMMARY"; exit 1; }
                echo "k6: код выхода $rc (99 = нарушены thresholds, оценку выставит backend)"
            '''
        }
    }
    withEnv([
        "K6_RUNNER=${params.K6_RUNNER}", "K6_DOCKER_IMAGE=${params.K6_DOCKER_IMAGE}",
        "REQUEST_BODY=${params.REQUEST_BODY}", "EXPECTED_STATUSES=${params.EXPECTED_STATUSES}",
        "REQUIRED_FIELDS=${params.REQUIRED_FIELDS}", "SCHEMA_FILE=${params.SCHEMA_FILE}",
        "SLA_P95_MS=${params.SLA_P95_MS}", "STAGE_SEC=${params.STAGE_SEC}"
    ]) {
        if (params.TARGET_AUTH_CRED_ID?.trim()) {
            withCredentials([string(credentialsId: params.TARGET_AUTH_CRED_ID, variable: 'TARGET_AUTH_HEADER')]) { body() }
        } else {
            withEnv(['TARGET_AUTH_HEADER=']) { body() }
        }
    }
}

def zapScan(String id) {
    withCredentials([string(credentialsId: params.QUALITY_CRED_ID, variable: 'QKEY')]) {
        withEnv(["EP_ID=${id}"]) {
            // backend вернёт 4xx/5xx, если ZAP недоступен — шаг падает (молчаливых подстановок нет)
            sh '''
                curl -sf -X POST -H "X-Api-Key: $QKEY" -H "Content-Type: application/json" \
                  -d '{"scanType":"full"}' "$API_BASE/security/scan/$EP_ID" \
                  -o "$OUT_DIR/zap_scan_$EP_ID.json"
            '''
        }
    }
}

def assess(String id) {
    withCredentials([string(credentialsId: params.QUALITY_CRED_ID, variable: 'QKEY')]) {
        withEnv([
            "EP_ID=${id}", "BASELINE=${params.BASELINE_SPEC}", "OPENAPI=${params.OPENAPI_FILE}",
            "TARGET_CONTAINER=${params.TARGET_CONTAINER}", "CPU_MEM_FALLBACK=${params.CPU_MEM_FALLBACK}",
            "MTTR_MINUTES=${params.MTTR_MINUTES}"
        ]) {
            sh '''
                set -e
                ARGS="--k6 $OUT_DIR/k6_summary_$EP_ID.json --openapi $OPENAPI --repo . \
                      --spectral $OUT_DIR/spectral.json --semgrep $OUT_DIR/semgrep.json \
                      --compose-ok $(cat $OUT_DIR/compose_ok) \
                      --out $OUT_DIR/metrics_$EP_ID.json --warnings-out $OUT_DIR/warnings_$EP_ID.json \
                      --assess-body-out $OUT_DIR/assess_request_$EP_ID.json"
                [ -f "$OUT_DIR/oasdiff.json" ] && ARGS="$ARGS --baseline-openapi $BASELINE --oasdiff $OUT_DIR/oasdiff.json"
                [ -f "$OUT_DIR/matrix_results.json" ] && ARGS="$ARGS --matrix $OUT_DIR/matrix_results.json"
                [ -n "$TARGET_CONTAINER" ] && ARGS="$ARGS --container $TARGET_CONTAINER"
                [ -n "$CPU_MEM_FALLBACK" ] && ARGS="$ARGS --resource-fallback $CPU_MEM_FALLBACK"
                [ -n "$MTTR_MINUTES" ] && ARGS="$ARGS --mttr-minutes $MTTR_MINUTES"
                python3 scripts/collect_metrics.py $ARGS

                # sec: если ZAP-скан выполнен в этом прогоне, backend возьмёт его последний результат
                curl -sf -X POST -H "X-Api-Key: $QKEY" -H "Content-Type: application/json" \
                  --data @"$OUT_DIR/assess_request_$EP_ID.json" \
                  "$API_BASE/quality/assess/$EP_ID" -o "$OUT_DIR/assess_$EP_ID.json"
            '''
        }
    }
}

def gate(String id) {
    withCredentials([string(credentialsId: params.QUALITY_CRED_ID, variable: 'QKEY')]) {
        withEnv(["EP_ID=${id}", "FAIL_ON_WARN=${params.FAIL_ON_WARN}"]) {
            return sh(returnStatus: true, script: '''
                curl -sf -H "X-Api-Key: $QKEY" "$API_BASE/quality/latest/$EP_ID" -o "$OUT_DIR/latest_$EP_ID.json" || exit 2
                FLAG=""; [ "$FAIL_ON_WARN" = "true" ] && FLAG="--fail-on-warn"
                python3 scripts/gate_check.py "$OUT_DIR/latest_$EP_ID.json" $FLAG
            ''')
        }
    }
}
