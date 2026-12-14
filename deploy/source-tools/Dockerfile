FROM node:20-bookworm-slim
RUN apt-get update && apt-get install -y --no-install-recommends \
        git curl ca-certificates python3 python3-pip \
    && rm -rf /var/lib/apt/lists/* \
    && npm install -g @stoplight/spectral-cli@6 \
    && pip3 install --break-system-packages semgrep \
    && curl -fsSL -o /tmp/oasdiff.tgz \
        https://github.com/oasdiff/oasdiff/releases/download/v1.13.1/oasdiff_1.13.1_linux_amd64.tar.gz \
    && tar -xzf /tmp/oasdiff.tgz -C /usr/local/bin oasdiff \
    && chmod +x /usr/local/bin/oasdiff \
    && rm /tmp/oasdiff.tgz
WORKDIR /app
COPY server.py .spectral.yaml ./
EXPOSE 6570
CMD ["python3", "server.py"]
