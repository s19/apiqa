const daysAgo = (n) => {
  const d = new Date();
  d.setDate(d.getDate() - n);
  return d.toISOString();
};

const scoresFor = (variant) => {
  if (variant === 'pass') {
    return {
      performance: 94, reliability: 96, scalability: 88, functional: 92,
      security: 90, compatibility: 91, documentation: 85, portability: 87
    };
  }
  if (variant === 'warn') {
    return {
      performance: 78, reliability: 82, scalability: 74, functional: 80,
      security: 76, compatibility: 79, documentation: 70, portability: 72
    };
  }
  return {
    performance: 58, reliability: 62, scalability: 55, functional: 64,
    security: 48, compatibility: 60, documentation: 52, portability: 50
  };
};

const meta = {
  pass: { score: 91.2, verdict: 'PASS', status: 'PASS' },
  warn: { score: 78.4, verdict: 'WARN', status: 'WARN' },
  block: { score: 61.5, verdict: 'BLOCK', status: 'BLOCK' }
};

const aliases = {
  success: 'pass',
  warning: 'warn',
  failed: 'block',
  fail: 'block'
};

export function normalizeDemoVariant(variant) {
  const raw = String(variant || 'pass').toLowerCase();
  return aliases[raw] || (meta[raw] ? raw : 'pass');
}

export function buildHomeDemo(variant = 'pass') {
  const key = normalizeDemoVariant(variant);
  const { score, verdict, status } = meta[key];
  const scores = scoresFor(key);
  const gate = {
    passThreshold: 85,
    warnThreshold: 70,
    minSecurityScore: 85,
    isDefault: true,
    weights: {
      performance: 0.30, reliability: 0.25, scalability: 0.15, functional: 0.10,
      security: 0.07, compatibility: 0.07, documentation: 0.03, portability: 0.03
    }
  };

  const history = [
    { measuredAt: daysAgo(21), overallScore: key === 'block' ? 54 : key === 'warn' ? 74 : 86, scores: scoresFor(key === 'pass' ? 'warn' : 'block') },
    { measuredAt: daysAgo(14), overallScore: key === 'block' ? 58 : key === 'warn' ? 76 : 88, scores: scoresFor(key === 'block' ? 'block' : 'warn') },
    { measuredAt: daysAgo(7), overallScore: key === 'block' ? 60 : key === 'warn' ? 77 : 90, scores },
    { measuredAt: daysAgo(1), overallScore: score, scores, status }
  ];

  const latest = {
    overallScore: score,
    status,
    scores,
    measuredAt: daysAgo(1),
    metrics: {},
    warnings: key === 'block' ? ['sec: security score below threshold'] : []
  };

  const summary = {
    scoredEndpoints: 4,
    averageScore: score,
    recommendedScore: 85,
    verdict,
    projectGate: status
  };

  const overview = {
    defaultThreshold: 85,
    projects: [
      {
        id: 'demo-e-atazan',
        name: 'e-atazan',
        apiCount: 12,
        score,
        threshold: 85,
        thresholdIsDefault: true,
        verdict,
        lastRunAt: daysAgo(1),
        trigger: 'automatically'
      },
      {
        id: 'demo-orders',
        name: 'orders-api',
        apiCount: 8,
        score: key === 'pass' ? 88.1 : key === 'warn' ? 72.0 : 58.4,
        threshold: 85,
        thresholdIsDefault: true,
        verdict: key === 'pass' ? 'PASS' : key === 'warn' ? 'WARN' : 'BLOCK',
        lastRunAt: daysAgo(2),
        trigger: 'manually'
      },
      {
        id: 'demo-auth',
        name: 'auth-gateway',
        apiCount: 5,
        score: key === 'pass' ? 93.0 : key === 'warn' ? 81.5 : 66.2,
        threshold: 85,
        thresholdIsDefault: false,
        verdict: key === 'pass' ? 'PASS' : key === 'warn' ? 'WARN' : 'BLOCK',
        lastRunAt: daysAgo(3),
        trigger: 'automatically'
      }
    ]
  };

  return {
    variant: key,
    quality: {
      projects: overview.projects.map((p) => ({ id: p.id, name: p.name, endpointCount: p.apiCount })),
      projectId: 'demo-e-atazan',
      selectedProject: { id: 'demo-e-atazan', name: 'e-atazan', endpointCount: 12 },
      endpoints: [{ id: 'demo-ep', name: 'GET /api', method: 'GET' }],
      endpointId: 'demo-ep',
      selectedEndpoint: { id: 'demo-ep', name: 'GET /api', method: 'GET' },
      summary,
      gate,
      latest,
      history,
      error: null,
      loading: false,
      updatedAt: new Date(),
      reload: () => {},
      selectProject: () => {},
      selectEndpoint: () => {}
    },
    overview
  };
}
