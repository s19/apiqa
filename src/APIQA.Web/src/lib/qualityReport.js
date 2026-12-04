import { jsPDF } from 'jspdf';
import autoTable from 'jspdf-autotable';
import { projectsApi } from '../services/apiClient';
import { fmt, withProjectWeights } from './quality';
import { asPct, num } from './criterion';

const TTFB_MS = 500;

let fontPromise;

function loadFont() {
  if (!fontPromise) {
    fontPromise = fetch('/fonts/DejaVuSans.ttf')
      .then((response) => {
        if (!response.ok) throw new Error('font');
        return response.arrayBuffer();
      })
      .then((buffer) => {
        const bytes = new Uint8Array(buffer);
        let binary = '';
        for (let i = 0; i < bytes.length; i += 0x8000) {
          binary += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
        }
        return btoa(binary);
      });
  }
  return fontPromise;
}

function clamp01(value) {
  const n = num(value);
  if (n == null) return null;
  return Math.min(1, Math.max(0, n));
}

function textOf(value, digits, suffix) {
  if (value == null || Number.isNaN(Number(value))) return null;
  return `${fmt(value, digits)}${suffix || ''}`;
}

function points(parentWeight, part) {
  if (parentWeight == null || part == null) return null;
  return parentWeight * part;
}

function signed(value, digits = 1) {
  if (value == null || Number.isNaN(Number(value))) return '—';
  const n = Number(value);
  const body = fmt(Math.abs(n), digits);
  if (Math.abs(n) < 0.05) return '0';
  return `${n > 0 ? '+' : '−'}${body}`;
}

function outcome(delta, lowerBetter, t) {
  if (delta == null || Number.isNaN(Number(delta))) return t('report.noData');
  if (Math.abs(delta) < 0.05) return t('report.same');
  const better = lowerBetter ? delta < 0 : delta > 0;
  return better ? t('report.improved') : t('report.worse');
}

function gateLine(gate, t) {
  const pass = gate?.passThreshold ?? 85;
  const warn = gate?.warnThreshold ?? 70;
  return `${t('report.passLine', { n: pass })}, ${t('report.warnLine', { n: warn })}, ${t('report.blockLine', { n: warn })}`;
}

function row(name, raw, text, goal, weight, contribution, lowerBetter = false) {
  return { name, raw, text: text ?? '—', goal: goal || '—', weight: weight || '', contribution: contribution ?? '—', lowerBetter };
}

function metricBlock(key, title, score, weight, contribution, threshold, children) {
  return { key, title, score, weight, contribution, threshold, children };
}

function buildMetrics(snapshot, gate, t) {
  const chars = withProjectWeights(gate);
  const weightOf = (key) => chars.find((c) => c.key === key)?.weight ?? 0;
  const scoreOf = (key) => num(snapshot?.scores?.[key]);
  const m = snapshot?.metrics || {};
  const perf = m.perf || {};
  const rel = m.rel || {};
  const scal = m.scal || {};
  const func = m.func || {};
  const sec = m.sec || {};
  const comp = m.comp || {};
  const doc = m.doc || {};
  const port = m.port || {};
  const d = snapshot?.details || {};
  const slaP95 = gate?.slaP95Ms ?? 500;
  const slaP50 = gate?.slaP50Ms ?? 200;
  const targetRps = gate?.targetRps ?? 100;
  const none = t('report.noData');
  const band = gateLine(gate, t);

  const parent = (key) => {
    const weight = weightOf(key);
    const score = scoreOf(key);
    const contrib = score == null ? null : weight * score;
    return {
      title: t(`char.${key}`),
      score: score == null ? none : fmt(score, 1),
      weight: `${(weight * 100).toFixed(0)}%`,
      contribution: contrib == null ? none : fmt(contrib, 1),
      threshold: band
    };
  };

  const part = (parentKey, subWeight, unit) => {
    const value = points(weightOf(parentKey), unit == null ? null : subWeight * unit * 100);
    return value == null ? none : fmt(value, 1);
  };

  const errorRate = asPct(perf.errorRate ?? d.errorRate);
  const p95 = num(perf.p95Ms ?? d.p95Ms);
  const p50 = num(perf.p50Ms ?? d.p50Ms);
  const rps = num(perf.actualRps ?? d.rps);
  const ttfb = num(perf.ttfbMs ?? d.ttfbMs);
  const p95Unit = p95 == null || slaP95 <= 0 ? null : 1 - clamp01(p95 / slaP95);
  const p50Unit = p50 == null || slaP50 <= 0 ? null : 1 - clamp01(p50 / slaP50);
  const rpsUnit = rps == null || targetRps <= 0 ? null : clamp01(rps / targetRps);
  const ttfbUnit = ttfb == null ? null : 1 - clamp01(ttfb / TTFB_MS);

  const avail = asPct(rel.availability ?? d.availability);
  const relErr = asPct(rel.errorRate ?? d.errorRate);
  const fault = asPct(rel.faultTolerance);
  const integ = asPct(rel.dataIntegrity);
  const mttr = num(rel.mttrMinutes);

  const cpu = asPct(scal.cpuUsage);
  const mem = asPct(scal.memoryUsage);

  const blocks = [
    metricBlock('performance', parent('performance').title, parent('performance').score, parent('performance').weight, parent('performance').contribution, parent('performance').threshold, [
      row('errorRate', errorRate, textOf(errorRate, 2, '%'), t('card.nearZero'), '30%', part('performance', 0.3, errorRate == null ? null : 1 - clamp01(errorRate / 100)), true),
      row('p95', p95, textOf(p95, 0, ` ${t('card.ms')}`), `≤ ${slaP95} ${t('card.ms')}`, '25%', part('performance', 0.25, p95Unit), true),
      row('p50', p50, textOf(p50, 0, ` ${t('card.ms')}`), `≤ ${slaP50} ${t('card.ms')}`, '20%', part('performance', 0.2, p50Unit), true),
      row('actualRps', rps, textOf(rps, 1, ''), `≥ ${targetRps} RPS`, '15%', part('performance', 0.15, rpsUnit), false),
      row('TTFB', ttfb, textOf(ttfb, 0, ` ${t('card.ms')}`), `≤ ${TTFB_MS} ${t('card.ms')}`, '10%', part('performance', 0.1, ttfbUnit), true)
    ]),
    metricBlock('reliability', parent('reliability').title, parent('reliability').score, parent('reliability').weight, parent('reliability').contribution, parent('reliability').threshold, [
      row('availability', avail, textOf(avail, 1, '%'), '≥ 99.5%', '40%', part('reliability', 0.4, avail == null ? null : clamp01(avail / 100)), false),
      row('errorRate', relErr, textOf(relErr, 2, '%'), t('card.lowerBetter'), '20%', part('reliability', 0.2, relErr == null ? null : 1 - clamp01(relErr / 100)), true),
      row('faultTolerance', fault, textOf(fault, 1, '%'), t('card.client4xx'), '20%', part('reliability', 0.2, fault == null ? null : clamp01(fault / 100)), false),
      row('dataIntegrity', integ, textOf(integ, 1, '%'), t('card.nearHundred'), '20%', part('reliability', 0.2, integ == null ? null : clamp01(integ / 100)), false),
      row('MTTR', mttr, textOf(mttr, 0, ` ${t('card.min')}`), `≤ 30 ${t('card.min')}`, t('report.penalty'), mttr != null && mttr > 30 ? fmt(-10 * weightOf('reliability'), 1) : '0', true)
    ]),
    metricBlock('scalability', parent('scalability').title, parent('scalability').score, parent('scalability').weight, parent('scalability').contribution, parent('scalability').threshold, [
      row('throughputScaling', asPct(scal.throughputScaling), textOf(asPct(scal.throughputScaling), 1, '%'), t('card.linearScale'), '35%', part('scalability', 0.35, clamp01(scal.throughputScaling)), false),
      row('latencyDegradation', asPct(scal.latencyDegradation), textOf(asPct(scal.latencyDegradation), 1, '%'), t('card.noDegrade'), '25%', part('scalability', 0.25, scal.latencyDegradation == null ? null : 1 - clamp01(scal.latencyDegradation)), true),
      row('cpuUsage', cpu, textOf(cpu, 1, '%'), t('card.lowerBetter'), '20%', part('scalability', 0.2, cpu == null ? null : 1 - clamp01(cpu / 100)), true),
      row('memoryUsage', mem, textOf(mem, 1, '%'), t('card.lowerBetter'), '20%', part('scalability', 0.2, mem == null ? null : 1 - clamp01(mem / 100)), true)
    ]),
    metricBlock('functional', parent('functional').title, parent('functional').score, parent('functional').weight, parent('functional').contribution, parent('functional').threshold, [
      row('completeness', asPct(func.completeness), textOf(asPct(func.completeness), 1, '%'), t('card.documentedStatus'), '25%', part('functional', 0.25, clamp01(func.completeness)), false),
      row('correctness', asPct(func.correctness), textOf(asPct(func.correctness), 1, '%'), t('card.correct'), '25%', part('functional', 0.25, clamp01(func.correctness)), false),
      row('contractConformance', asPct(func.contractConformance), textOf(asPct(func.contractConformance), 1, '%'), t('card.schema'), '20%', part('functional', 0.2, clamp01(func.contractConformance)), false),
      row('httpCompliance', asPct(func.httpCompliance), textOf(asPct(func.httpCompliance), 1, '%'), '404 / 405 / HEAD', '20%', part('functional', 0.2, clamp01(func.httpCompliance)), false),
      row('idempotency', asPct(func.idempotency), textOf(asPct(func.idempotency), 1, '%'), t('card.sameResult'), '10%', part('functional', 0.1, clamp01(func.idempotency)), false)
    ]),
    metricBlock('security', parent('security').title, parent('security').score, parent('security').weight, parent('security').contribution, parent('security').threshold, [
      row('countHigh', num(sec.countHigh), textOf(num(sec.countHigh), 0, ''), '0', '−30', sec.countHigh == null ? none : fmt(-30 * num(sec.countHigh) * weightOf('security'), 1), true),
      row('countMedium', num(sec.countMedium), textOf(num(sec.countMedium), 0, ''), '0', '−10', sec.countMedium == null ? none : fmt(-10 * num(sec.countMedium) * weightOf('security'), 1), true),
      row('countLow', num(sec.countLow), textOf(num(sec.countLow), 0, ''), '0', '−3', sec.countLow == null ? none : fmt(-3 * num(sec.countLow) * weightOf('security'), 1), true),
      row('countInfo', num(sec.countInfo), textOf(num(sec.countInfo), 0, ''), '0', '−0.5', sec.countInfo == null ? none : fmt(-0.5 * num(sec.countInfo) * weightOf('security'), 1), true),
      row('authEnforcement', sec.authEnforcementFailed == null ? null : (sec.authEnforcementFailed ? 1 : 0), sec.authEnforcementFailed == null ? none : (sec.authEnforcementFailed ? t('card.authFail') : t('card.authOk')), t('card.authOk'), '−25', sec.authEnforcementFailed ? fmt(-25 * weightOf('security'), 1) : '0', true),
      row('tls', sec.tlsDisabled == null ? null : (sec.tlsDisabled ? 1 : 0), sec.tlsDisabled == null ? none : (sec.tlsDisabled ? t('card.tlsOff') : t('card.tlsOn')), t('card.tlsOn'), '−30', sec.tlsDisabled ? fmt(-30 * weightOf('security'), 1) : '0', true),
      row('sensitiveData', sec.sensitiveDataExposed == null ? null : (sec.sensitiveDataExposed ? 1 : 0), sec.sensitiveDataExposed == null ? none : (sec.sensitiveDataExposed ? t('card.dataLeak') : t('card.dataOk')), t('card.dataOk'), '−20', sec.sensitiveDataExposed ? fmt(-20 * weightOf('security'), 1) : '0', true)
    ]),
    metricBlock('compatibility', parent('compatibility').title, parent('compatibility').score, parent('compatibility').weight, parent('compatibility').contribution, parent('compatibility').threshold, [
      row('interoperability', asPct(comp.interoperability), textOf(asPct(comp.interoperability), 1, '%'), 'Accept / Content-Type', '30%', part('compatibility', 0.3, clamp01(comp.interoperability)), false),
      row('backwardCompatibility', asPct(comp.backwardCompatibility), textOf(asPct(comp.backwardCompatibility), 1, '%'), t('card.noBreaking'), '25%', part('compatibility', 0.25, clamp01(comp.backwardCompatibility)), false),
      row('openApiCompliance', asPct(comp.openApiCompliance), textOf(asPct(comp.openApiCompliance), 1, '%'), 'Spectral', '25%', part('compatibility', 0.25, clamp01(comp.openApiCompliance)), false),
      row('contentNegotiation', asPct(comp.contentNegotiation), textOf(asPct(comp.contentNegotiation), 1, '%'), '406 / 415', '20%', part('compatibility', 0.2, clamp01(comp.contentNegotiation)), false)
    ]),
    metricBlock('documentation', parent('documentation').title, parent('documentation').score, parent('documentation').weight, parent('documentation').contribution, parent('documentation').threshold, [
      row('openApiCoverage', asPct(doc.openApiCoverage), textOf(asPct(doc.openApiCoverage), 1, '%'), '≥ 95%', '40%', part('documentation', 0.4, clamp01(doc.openApiCoverage)), false),
      row('schemaCompleteness', asPct(doc.schemaCompleteness), textOf(asPct(doc.schemaCompleteness), 1, '%'), '≥ 95%', '30%', part('documentation', 0.3, clamp01(doc.schemaCompleteness)), false),
      row('errorCodesCoverage', asPct(doc.errorCodesCoverage), textOf(asPct(doc.errorCodesCoverage), 1, '%'), '≥ 95%', '20%', part('documentation', 0.2, clamp01(doc.errorCodesCoverage)), false),
      row('changelogPresence', asPct(doc.changelogPresence), textOf(asPct(doc.changelogPresence), 0, '%'), t('report.present'), '10%', part('documentation', 0.1, clamp01(doc.changelogPresence)), false)
    ]),
    metricBlock('portability', parent('portability').title, parent('portability').score, parent('portability').weight, parent('portability').contribution, parent('portability').threshold, [
      row('installability', asPct(port.installability), textOf(asPct(port.installability), 1, '%'), 'docker compose', '30%', part('portability', 0.3, clamp01(port.installability)), false),
      row('adaptability', asPct(port.adaptability), textOf(asPct(port.adaptability), 1, '%'), t('card.images'), '30%', part('portability', 0.3, clamp01(port.adaptability)), false),
      row('replaceability', asPct(port.replaceability), textOf(asPct(port.replaceability), 1, '%'), '6/6', '20%', part('portability', 0.2, clamp01(port.replaceability)), false),
      row('hardcodedSecretsCount', num(port.hardcodedSecretsCount), textOf(num(port.hardcodedSecretsCount), 0, ''), '0', '20%', part('portability', 0.2, port.hardcodedSecretsCount == null ? null : 1 - clamp01((port.totalChecks > 0 ? port.hardcodedSecretsCount / port.totalChecks : (port.hardcodedSecretsCount > 0 ? 1 : 0)))), true)
    ])
  ];
  return blocks;
}

function testerName(run, locale) {
  if (!run) return '—';
  const kazakh = String(locale || '').toLowerCase().startsWith('kk');
  const short = kazakh ? (run.testerShortKz || run.testerShortRu) : (run.testerShortRu || run.testerShortKz);
  return short || run.startedBy || '—';
}

function pickRun(runs, measuredAt) {
  if (!runs?.length) return null;
  const pool = runs.filter((run) => run.finishedAt || run.score != null);
  const list = pool.length ? pool : runs;
  const target = measuredAt ? new Date(measuredAt).getTime() : null;
  if (target == null || Number.isNaN(target)) return list[0];
  return list.reduce((best, run) => {
    const at = new Date(run.finishedAt || run.createdAt).getTime();
    const bestAt = new Date(best.finishedAt || best.createdAt).getTime();
    return Math.abs(at - target) < Math.abs(bestAt - target) ? run : best;
  });
}

async function loadTest(ctx) {
  const projectId = ctx.projectId || ctx.selectedProject?.id;
  if (!projectId) return null;
  try {
    const { data } = await projectsApi.listRuns(projectId);
    return pickRun(data, ctx.latest?.measuredAt);
  } catch {
    return null;
  }
}

function projectFacts(ctx, t, locale, run) {
  const project = ctx.selectedProject || {};
  const endpoint = ctx.selectedEndpoint;
  const latest = ctx.latest || {};
  const gate = ctx.gate || {};
  const env = project.environment === 'internal'
    ? t('projects.envInternal')
    : project.environment === 'external'
      ? t('projects.envExternal')
      : (project.environment || '—');
  const q = num(ctx.summary?.scoredEndpoints ? ctx.summary.averageScore : latest.overallScore);
  const threshold = num(ctx.summary?.recommendedScore) ?? num(gate.passThreshold) ?? 85;
  const startedAt = run?.createdAt || latest.measuredAt;
  const finishedAt = run?.finishedAt;
  const stamp = (value) => (value ? new Date(value).toLocaleString(locale) : '—');
  return [
    [t('report.project'), project.name || '—'],
    [t('report.description'), project.description || '—'],
    [t('report.environment'), env],
    [t('report.baseUrl'), project.baseUrl || '—'],
    [t('report.openApi'), project.openApiUrl || '—'],
    [t('report.endpoint'), endpoint ? `${endpoint.method || ''} ${endpoint.name || endpoint.url || ''}`.trim() : '—'],
    [t('report.testNumber'), run?.testNumber ? String(run.testNumber) : '—'],
    [t('report.startedAt'), stamp(startedAt)],
    [t('report.finishedAt'), stamp(finishedAt)],
    [t('report.tester'), testerName(run, locale)],
    [t('report.score'), q == null ? '—' : fmt(q, 1)],
    [t('report.threshold'), `${fmt(threshold, 0)} · ${gateLine(gate, t)}`],
    [t('report.sla'), `p95 ≤ ${gate.slaP95Ms ?? 500} ${t('card.ms')}, p50 ≤ ${gate.slaP50Ms ?? 200} ${t('card.ms')}, RPS ≥ ${gate.targetRps ?? 100}`],
    [t('report.verdict'), ctx.summary?.verdict || latest.status || '—']
  ];
}

function previousSnapshot(ctx) {
  const history = ctx.history || [];
  const current = ctx.latest;
  const newerFirst = [...history].reverse();
  return newerFirst.find((item) => item && item !== current && item.id !== current?.id && item.measuredAt !== current?.measuredAt) || null;
}

function improvementRows(ctx, t) {
  const current = ctx.latest;
  const previous = previousSnapshot(ctx);
  if (!current || !previous) return [];
  const nowBlocks = buildMetrics(current, ctx.gate, t);
  const wasBlocks = buildMetrics(previous, ctx.gate, t);
  const rows = [];
  const qNow = num(current.overallScore);
  const qWas = num(previous.overallScore);
  rows.push({
    name: 'Q',
    was: qWas == null ? '—' : fmt(qWas, 1),
    now: qNow == null ? '—' : fmt(qNow, 1),
    delta: qNow == null || qWas == null ? '—' : signed(qNow - qWas),
    outcome: outcome(qNow == null || qWas == null ? null : qNow - qWas, false, t)
  });
  nowBlocks.forEach((block, index) => {
    const was = wasBlocks[index];
    const nowScore = num(current.scores?.[block.key]);
    const wasScore = num(previous.scores?.[block.key]);
    rows.push({
      name: block.title,
      was: was?.score || '—',
      now: block.score,
      delta: nowScore == null || wasScore == null ? '—' : signed(nowScore - wasScore),
      outcome: outcome(nowScore == null || wasScore == null ? null : nowScore - wasScore, false, t)
    });
    block.children.forEach((child, childIndex) => {
      const before = was?.children?.[childIndex];
      if (child.raw == null && before?.raw == null) return;
      const delta = child.raw == null || before?.raw == null ? null : child.raw - before.raw;
      rows.push({
        name: `    ${child.name}`,
        was: before?.text || '—',
        now: child.text,
        delta: delta == null ? '—' : signed(delta, Math.abs(delta) < 10 ? 2 : 1),
        outcome: outcome(delta, child.lowerBetter, t)
      });
    });
  });
  return rows;
}

export async function downloadQualityReport(ctx, t, locale) {
  const [font, run] = await Promise.all([loadFont(), loadTest(ctx)]);
  const doc = new jsPDF({ unit: 'pt', format: 'a4' });
  doc.addFileToVFS('DejaVuSans.ttf', font);
  doc.addFont('DejaVuSans.ttf', 'DejaVu', 'normal');
  doc.addFont('DejaVuSans.ttf', 'DejaVu', 'bold');
  doc.setFont('DejaVu');

  const margin = 36;
  doc.setFontSize(16);
  doc.text(t('report.title'), margin, 42);
  doc.setFontSize(9);
  doc.setTextColor(80);
  doc.text(ctx.selectedProject?.name || '', margin, 58);
  doc.setTextColor(20);

  autoTable(doc, {
    startY: 70,
    margin: { left: margin, right: margin },
    theme: 'plain',
    styles: { font: 'DejaVu', fontSize: 9, cellPadding: 3, textColor: [20, 32, 48] },
    columnStyles: { 0: { cellWidth: 130, textColor: [80, 90, 105] }, 1: { cellWidth: 390 } },
    body: projectFacts(ctx, t, locale, run)
  });

  const body = [];
  buildMetrics(ctx.latest, ctx.gate, t).forEach((block) => {
    body.push([
      { content: block.title, styles: { fillColor: [22, 63, 115], textColor: 255 } },
      { content: block.score, styles: { fillColor: [22, 63, 115], textColor: 255 } },
      { content: block.weight, styles: { fillColor: [22, 63, 115], textColor: 255 } },
      { content: block.contribution, styles: { fillColor: [22, 63, 115], textColor: 255 } },
      { content: block.threshold, styles: { fillColor: [22, 63, 115], textColor: 255 } }
    ]);
    block.children.forEach((child) => {
      body.push([`    ${child.name}`, child.text, child.weight, child.contribution, child.goal]);
    });
  });

  autoTable(doc, {
    startY: doc.lastAutoTable.finalY + 16,
    margin: { left: margin, right: margin },
    styles: { font: 'DejaVu', fontSize: 8, cellPadding: 3, overflow: 'linebreak' },
    headStyles: { font: 'DejaVu', fontStyle: 'bold', fillColor: [15, 40, 72], textColor: 255 },
    head: [[t('report.metric'), t('report.value'), t('report.weight'), t('report.contribution'), t('report.goal')]],
    body,
    columnStyles: { 0: { cellWidth: 150 }, 1: { cellWidth: 80 }, 2: { cellWidth: 50 }, 3: { cellWidth: 60 }, 4: { cellWidth: 180 } }
  });

  const previous = previousSnapshot(ctx);
  const changes = improvementRows(ctx, t);
  let y = doc.lastAutoTable.finalY + 22;
  if (y > 760) {
    doc.addPage();
    y = 42;
  }
  doc.setFont('DejaVu');
  doc.setFontSize(13);
  doc.setTextColor(20);
  doc.text(t('report.improvements'), margin, y);
  doc.setFontSize(8);
  doc.setTextColor(80);
  const when = previous?.measuredAt
    ? `${new Date(previous.measuredAt).toLocaleString(locale)} → ${ctx.latest?.measuredAt ? new Date(ctx.latest.measuredAt).toLocaleString(locale) : ''}`
    : t('report.noPrev');
  doc.text(when, margin, y + 14);

  autoTable(doc, {
    startY: y + 22,
    margin: { left: margin, right: margin },
    styles: { font: 'DejaVu', fontSize: 8, cellPadding: 3 },
    headStyles: { font: 'DejaVu', fontStyle: 'bold', fillColor: [15, 40, 72], textColor: 255 },
    head: [[t('report.indicator'), t('report.was'), t('report.now'), t('report.delta'), t('report.result')]],
    body: changes.length
      ? changes.map((item) => [item.name, item.was, item.now, item.delta, item.outcome])
      : [[{ content: t('report.noPrev'), colSpan: 5 }]]
  });

  const safe = String(ctx.selectedProject?.name || 'apiqa').replace(/[^\w\u0400-\u04FF.-]+/g, '_');
  doc.save(`${safe}-report.pdf`);
}
