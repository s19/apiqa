-- Схема БД по ТЗ §7 (+ quality_gate_configs, §2.4).
CREATE EXTENSION IF NOT EXISTS pgcrypto;

CREATE TABLE IF NOT EXISTS projects (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    name VARCHAR(255) NOT NULL UNIQUE,
    description TEXT,
    created_at TIMESTAMP NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMP NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_projects_name ON projects(name);

CREATE TABLE IF NOT EXISTS api_endpoints (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    project_id UUID NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
    name VARCHAR(255) NOT NULL,
    url VARCHAR(1024) NOT NULL,
    method VARCHAR(10) NOT NULL,
    description TEXT,
    is_active BOOLEAN NOT NULL DEFAULT true,
    created_at TIMESTAMP NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS idx_api_endpoints_project_id ON api_endpoints(project_id);
CREATE INDEX IF NOT EXISTS idx_api_endpoints_url ON api_endpoints(url);
CREATE INDEX IF NOT EXISTS idx_api_endpoints_is_active ON api_endpoints(is_active);

CREATE TABLE IF NOT EXISTS quality_results (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    api_endpoint_id UUID NOT NULL REFERENCES api_endpoints(id) ON DELETE CASCADE,
    timestamp TIMESTAMP NOT NULL DEFAULT NOW(),
    overall_score DECIMAL(5,2) NOT NULL CHECK (overall_score >= 0 AND overall_score <= 100),
    performance_score DECIMAL(5,2) NOT NULL CHECK (performance_score >= 0 AND performance_score <= 100),
    reliability_score DECIMAL(5,2) NOT NULL CHECK (reliability_score >= 0 AND reliability_score <= 100),
    scalability_score DECIMAL(5,2) NOT NULL CHECK (scalability_score >= 0 AND scalability_score <= 100),
    functionality_score DECIMAL(5,2) NOT NULL CHECK (functionality_score >= 0 AND functionality_score <= 100),
    security_score DECIMAL(5,2) NOT NULL CHECK (security_score >= 0 AND security_score <= 100),
    compatibility_score DECIMAL(5,2) NOT NULL CHECK (compatibility_score >= 0 AND compatibility_score <= 100),
    documentation_score DECIMAL(5,2) NOT NULL CHECK (documentation_score >= 0 AND documentation_score <= 100),
    portability_score DECIMAL(5,2) NOT NULL CHECK (portability_score >= 0 AND portability_score <= 100),
    status VARCHAR(10) NOT NULL CHECK (status IN ('PASS', 'WARN', 'FAIL')),
    metrics JSONB,
    notes TEXT
);
CREATE INDEX IF NOT EXISTS idx_quality_results_endpoint_id ON quality_results(api_endpoint_id);
CREATE INDEX IF NOT EXISTS idx_quality_results_timestamp ON quality_results(timestamp DESC);
CREATE INDEX IF NOT EXISTS idx_quality_results_status ON quality_results(status);

CREATE TABLE IF NOT EXISTS security_scan_results (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    api_endpoint_id UUID NOT NULL REFERENCES api_endpoints(id) ON DELETE CASCADE,
    scan_date TIMESTAMP NOT NULL DEFAULT NOW(),
    security_score DECIMAL(5,2) NOT NULL CHECK (security_score >= 0 AND security_score <= 100),
    high_risk_count INT NOT NULL DEFAULT 0,
    medium_risk_count INT NOT NULL DEFAULT 0,
    low_risk_count INT NOT NULL DEFAULT 0,
    informational_count INT NOT NULL DEFAULT 0,
    scan_duration_ms BIGINT NOT NULL DEFAULT 0,
    zap_version VARCHAR(50),
    report_object_key TEXT
);
CREATE INDEX IF NOT EXISTS idx_security_scan_results_endpoint_id ON security_scan_results(api_endpoint_id);
CREATE INDEX IF NOT EXISTS idx_security_scan_results_scan_date ON security_scan_results(scan_date DESC);

CREATE TABLE IF NOT EXISTS zap_alerts (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    security_scan_result_id UUID NOT NULL REFERENCES security_scan_results(id) ON DELETE CASCADE,
    alert_id VARCHAR(50) NOT NULL,
    name VARCHAR(255) NOT NULL,
    url VARCHAR(2048),
    risk_level VARCHAR(20) NOT NULL CHECK (risk_level IN ('High', 'Medium', 'Low', 'Informational')),
    confidence VARCHAR(20) NOT NULL CHECK (confidence IN ('High', 'Medium', 'Low')),
    description TEXT,
    solution TEXT,
    reference TEXT,
    cwe_id INT,
    wasc_id INT
);
CREATE INDEX IF NOT EXISTS idx_zap_alerts_scan_result_id ON zap_alerts(security_scan_result_id);
CREATE INDEX IF NOT EXISTS idx_zap_alerts_risk_level ON zap_alerts(risk_level);

CREATE TABLE IF NOT EXISTS quality_gate_configs (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    project_id UUID NOT NULL UNIQUE REFERENCES projects(id) ON DELETE CASCADE,
    pass_threshold DECIMAL(5,2) NOT NULL DEFAULT 85.00 CHECK (pass_threshold BETWEEN 70.00 AND 100.00),
    warn_threshold DECIMAL(5,2) NOT NULL DEFAULT 70.00 CHECK (warn_threshold BETWEEN 50.00 AND 100.00),
    min_security_score DECIMAL(5,2) NOT NULL DEFAULT 85.00 CHECK (min_security_score >= 50.00),
    sla_p95_ms INT NOT NULL DEFAULT 500 CHECK (sla_p95_ms BETWEEN 50 AND 30000),
    sla_p50_ms INT NOT NULL DEFAULT 200 CHECK (sla_p50_ms BETWEEN 20 AND 30000),
    target_rps INT NOT NULL DEFAULT 100 CHECK (target_rps BETWEEN 1 AND 100000),
    updated_at TIMESTAMP NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_warn_lt_pass CHECK (warn_threshold < pass_threshold),
    CONSTRAINT chk_sla_p50_lt_p95 CHECK (sla_p50_ms < sla_p95_ms)
);
