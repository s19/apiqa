# Changelog

## Unreleased
- INCOMPLETE всегда останавливает сборку: `buildResult` = FAILURE при любом Q.
- Проверка, инструмент которой не завершился, получает 0 (раньше исключалась из балла). Сбой oasdiff тоже даёт INCOMPLETE.
- Доля ошибок k6 читается из ключа `value`; раньше она всегда была 0.

## 1.0.0
- Проект назван **APIQA**.
- Целевой фреймворк обновлён до **.NET 10**.
- Реализация ТЗ v2.2: Clean Architecture, PostgreSQL, Ocelot, MinIO FileService, React (Vite/Tailwind/Recharts/Redux Toolkit).
- Формулы Quality Score и пайплайн k6/Spectral/oasdiff/semgrep перенесены из api-quality-security-v2.
- JWT + X-Api-Key (роли admin/ci/viewer), Quality Gate по проекту, Prometheus/Jaeger.
