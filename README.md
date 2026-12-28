# APIQA

Система автоматизированной оценки качества REST API по ISO/IEC 25010 и СТ РК ISO 25001-2016 (ТЗ v2.3).

Основа: рабочий контур `api-quality-security-v2` (формулы 8 групп, k6, collect_metrics, Jenkins, ZAP). Здесь это разложено по Clean Architecture, с PostgreSQL, API Gateway, FileService/MinIO и React-дашбордом.

```
React :3000 ──▶ Ocelot Gateway :8080 ─┬─▶ APIQA.API :8081
                                     └─▶ FileService :8082 ──▶ MinIO
Jenkinsfile.gate ─▶ POST /api/pipeline/assess (роль ci)
Jenkins ─ k6 / Spectral / oasdiff / semgrep ─▶ POST /api/quality/assess/{id}
        └ POST /api/security/scan/{id} ─▶ OWASP ZAP
```

## Состав

| Путь | Назначение |
|---|---|
| `src/APIQA.Domain` | Сущности, инварианты, исключения |
| `src/APIQA.Application` | Use cases, Quality Score, DTO |
| `src/APIQA.Infrastructure` | EF Core / PostgreSQL, ZAP, Prometheus, OTel |
| `src/APIQA.API` | REST API, JWT + `X-Api-Key` |
| `src/APIQA.Gateway` | Ocelot, rate limiting |
| `src/APIQA.FileService` | Отчёты в MinIO (`quality-reports`, `security-reports`, `k6-reports`) |
| `src/APIQA.Web` | React 18, Tailwind, Recharts, Redux Toolkit |
| `tests/load_test.js`, `scripts/` | k6 и сбор метрик для CI |
| `Jenkinsfile` | Пайплайн оценки и Quality Gate |

## Запуск

```bash
cp .env.example .env          # ключи: openssl rand -hex 24; JWT_KEY ≥ 32 символов
docker compose up -d --build
# с ZAP:
docker compose -f docker-compose.yml -f docker-compose.zap.yml up -d --build
```

| Сервис | URL |
|---|---|
| Дашборд | http://localhost:3000 |
| Gateway / API | http://localhost:8080 (`/swagger` на API :8081) |
| Grafana | http://localhost:3001 (admin / `GRAFANA_PASSWORD`) |
| MinIO Console | http://localhost:9001 |
| Jaeger | http://localhost:16686 |

Вход в UI (JWT):

| Логин | Короткое имя | Роль | Пароль |
|---|---|---|---|
| `muzhikpayev.sh@udp-rk.kz` | Мужикпаев Ш.А. | admin | `Admin123!` |
| `asankhan.aa@udp-rk.kz` | Асанхан А.А. | admin | `Admin123!` |
| `user1` | user1 | viewer | `User123!` |
| `operator1` | operator1 | operator | `Operator123!` |

Jenkins использует заголовок `X-Api-Key` с ролью `ci` (`API_KEY_CI`). Локально: `dev-ci-key` в `appsettings.Development.json`.

Локально без Docker: PostgreSQL + `dotnet run --project src/APIQA.API` (порт 8081), `npm run dev` в `src/APIQA.Web` (прокси на gateway :8080).

## Формула и Quality Gate

Q метода — взвешенная сумма восьми групп, Q проекта — среднее Q измеренных методов. Веса задаёт профиль сети:

| Профиль | Func | Rel | Perf | Comp | Scal | Sec | Doc | Port | PASS / WARN |
|---|---|---|---|---|---|---|---|---|---|
| Внутренняя сеть | 0.29 | 0.25 | 0.14 | 0.08 | 0.07 | 0.07 | 0.05 | 0.05 | 90 / 85 |
| Внешняя сеть | 0.17 | 0.24 | 0.12 | 0.05 | 0.09 | 0.25 | 0.04 | 0.04 | 85 / 70 |

Quality Gate (§2.5.3): Q ≥ порога → PASS (равенство — PASS); WarnThreshold ≤ Q < порога → WARN; ниже → FAIL.  
Sec < WarnThreshold или < 50 → FAIL; Sec < MinSecurityScore понижает PASS до WARN (`security_floor`).  
WarnThreshold по умолчанию = min(70, PassThreshold − 1). Пороги проекта: `GET/PUT/DELETE /api/projects/{id}/gate-config` (пустое значение PASS в UI снимает свою настройку).  
`buildResult`: PASS → SUCCESS; WARN → FAILURE при `failOnWarn=true` (иначе UNSTABLE); FAIL → FAILURE.

Пропуски (правило одно для сайта и пайплайна):
- необязательных данных нет (SSH, Prometheus, MTTR, предыдущая спецификация) → доля не входит в балл;
- группа целиком не измерена → не выше WARN (`not_measured`);
- инструмент не включён или не завершился (Spectral, oasdiff, semgrep, source-tools) → его проверка получает 0; для ZAP 0 получает вся группа Security; прогон — INCOMPLETE (`tool_not_started`), `buildResult` = FAILURE при любом Q и при `failOnWarn=false`;
- k6 не ответил → прогон INCOMPLETE, Q считается по уже измеренным методам.

Проверку с сайта и `POST /api/pipeline/assess` выполняет сервер: он вызывает контейнер k6. В `POST /api/quality/assess/{endpointId}` метрики передаёт пайплайн, неполная группа → `400`.

## Маршруты (ТЗ §6)

- `/api/auth/login` — JWT
- `/api/projects`, `/api/projects/{id}/gate-config`, `/api/projects/{id}/quality`
- `/api/projects/{id}/scan` — импорт OpenAPI (ci, operator)
- `/api/projects/{id}/target-auth` — GET/PUT/DELETE, секреты не возвращаются
- `/api/projects/{id}/runs` — POST 202 (409 если уже идёт), GET история
- `/api/runs/{id}`, `/api/overview`
- `/api/pipeline/assess` — только ci; `scripts/pipeline_assess.py`, `Jenkinsfile.gate`
- `/api/projects/{projectId}/endpoints`, `/api/endpoints/{id}`
- `/api/quality/assess/{endpointId}`, `.../results/{endpointId}`, `.../result/{resultId}`, `.../latest/{endpointId}`
- `/api/security/scan/{endpointId}` — admin/ci
- `/api/metrics/prometheus/{endpointId}`, `/api/metrics/opentelemetry/{endpointId}`
- `/api/files/upload`, `/api/files`, `/api/files/{bucket}/{objectKey}`, `/api/files/{bucket}/{objectKey}/url`

История и один результат разведены (`results` / `result`), как в исходном проекте: в ТЗ шаблон `results/{id}` неоднозначен.

## CI

Короткий сценарий (§2.5.1): `Jenkinsfile.gate` + `scripts/pipeline_assess.py`. Полный конвейер (k6, ZAP, Spectral): `Jenkinsfile`. Secret `QUALITY_API_KEY_CI`. Параметры: `BACKEND_URL`, `PROJECT_ID` / `PROJECT_NAME`, `BASE_URL`, `FAIL_ON_WARN` (по умолчанию true).

`dotnet test tests/APIQA.Application.Tests`

## Примечания к ТЗ

- Стек ТЗ §12 указывает ASP.NET Core 6.0 LTS; реализация на **.NET 10**.
- k6 выполняется в отдельном контейнере или в Jenkins, а не внутри API-процесса.
- Идентификаторы — UUID (§7), а не SERIAL из прототипа.
