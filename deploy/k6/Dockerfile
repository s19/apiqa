FROM grafana/k6:0.57.0 AS k6
FROM python:3.12-alpine
COPY --from=k6 /usr/bin/k6 /usr/local/bin/k6
WORKDIR /app
COPY perf.js server.py ./
EXPOSE 6565
CMD ["python", "server.py"]
