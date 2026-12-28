import { jsPDF } from 'jspdf';
import autoTable from 'jspdf-autotable';
import { projectsApi } from '../services/apiClient';
import { fmt, formatDateTime, verdictText, withProjectWeights } from './quality';
import { asPct, num } from './criterion';

const TTFB_MS = 500;

let fontPromise;

function encodeFont(buffer) {
  const bytes = new Uint8Array(buffer);
  let binary = '';
  for (let i = 0; i < bytes.length; i += 0x8000) {
    binary += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
  }
  return btoa(binary);
}

function loadFontFile(url) {
  return fetch(url).then((response) => {
    if (!response.ok) throw new Error('font');
    return response.arrayBuffer();
  }).then(encodeFont);
}

function loadFont() {
  if (!fontPromise) {
    fontPromise = Promise.all([
      loadFontFile('/fonts/DejaVuSans.ttf'),
      loadFontFile('/fonts/DejaVuSans-Bold.ttf')
    ]).then(([regular, bold]) => ({ regular, bold }));
  }
  return fontPromise;
}

function useReportFont(doc, font) {
  doc.addFileToVFS('DejaVuSans.ttf', font.regular);
  doc.addFileToVFS('DejaVuSans-Bold.ttf', font.bold);
  doc.addFont('DejaVuSans.ttf', 'DejaVu', 'normal');
  doc.addFont('DejaVuSans-Bold.ttf', 'DejaVu', 'bold');
  doc.setFont('DejaVu');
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

function row(name, raw, text, goal, weight, contribution, lowerBetter = false, settled = false) {
  return { name, raw, text: text ?? '—', goal: goal || '—', weight: weight || '', contribution: contribution ?? '—', lowerBetter, settled };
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
  const none = t('report.notMeasured');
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
  const p99 = num(perf.p99Ms ?? d.p99Ms);
  const p95 = num(perf.p95Ms ?? d.p95Ms);
  const p50 = num(perf.p50Ms ?? d.p50Ms);
  const rps = num(perf.actualRps ?? d.rps);
  const ttfb = num(perf.ttfbMs ?? d.ttfbMs);
  const p99Unit = p99 == null || slaP95 <= 0 ? null : 1 - clamp01(p99 / slaP95);
  const p95Unit = p95 == null || slaP95 <= 0 ? null : 1 - clamp01(p95 / slaP95);
  const p50Unit = p50 == null || slaP50 <= 0 ? null : 1 - clamp01(p50 / slaP50);
  const rpsUnit = rps == null || targetRps <= 0 ? null : clamp01(rps / targetRps);
  const ttfbUnit = ttfb == null ? null : 1 - clamp01(ttfb / TTFB_MS);
  const perfMissing = [perf.errorRate, perf.p99Ms, perf.p95Ms, perf.p50Ms, perf.actualRps, perf.ttfbMs].every((value) => value == null);

  const avail = asPct(rel.availability ?? d.availability);
  const runRel = asPct(rel.runReliability ?? d.runReliability);
  const relErr = asPct(rel.errorRate ?? d.errorRate);
  const fault = asPct(rel.faultTolerance);
  const integ = asPct(rel.dataIntegrity);
  const mttr = num(rel.mttrMinutes);
  const relMissing = [rel.availability, rel.runReliability, rel.errorRate, rel.faultTolerance, rel.dataIntegrity].every((value) => value == null);

  const cpu = asPct(scal.cpuUsage);
  const mem = asPct(scal.memoryUsage);

  const perfParent = parent('performance');
  const relParent = parent('reliability');
  const scalParent = parent('scalability');
  const stages = snapshot?.extras?.stages;
  const testServer = snapshot?.extras?.testServer === true;
  const stageNames = [null, 'low', 'mid', 'high'];
  const saturationText = !stages ? null : stages.saturation ? (stageNames[stages.saturation] || String(stages.saturation)) : t('report.noSaturation');
  const scalMissing = [scal.throughputScaling, scal.latencyDegradation, scal.cpuUsage, scal.memoryUsage].every((value) => value == null);
  const docMissing = [doc.openApiCoverage, doc.schemaCompleteness, doc.errorCodesCoverage, doc.changelogPresence, doc.readmePresence].every((value) => value == null);
  const portMissing = [port.adaptability, port.installability, port.replaceability].every((value) => value == null);
  const secretCount = num(sec.hardcodedSecretsCount ?? port.hardcodedSecretsCount);
  const secretTotal = num(sec.totalChecks ?? port.totalChecks);
  const toolFailed = t('report.toolFailed');
  const secretPenalty = sec.secretsCheckFailed
    ? 20
    : secretCount == null && secretTotal == null
    ? null
    : ((secretCount || 0) > 0 ? 20 : 0);
  const shown = (rowParent, missing) => missing ? { ...rowParent, score: none, contribution: none } : rowParent;

  const blocks = [
    metricBlock('performance', perfParent.title, shown(perfParent, perfMissing).score, perfParent.weight, shown(perfParent, perfMissing).contribution, perfParent.threshold, [
      row('errorRate', errorRate, textOf(errorRate, 2, '%'), t('card.nearZero'), '25%', part('performance', 0.25, errorRate == null ? null : 1 - clamp01(errorRate / 100)), true),
      row('p99', p99, textOf(p99, 0, ` ${t('card.ms')}`), `≤ ${slaP95} ${t('card.ms')}`, '15%', part('performance', 0.15, p99Unit), true),
      row('p95', p95, textOf(p95, 0, ` ${t('card.ms')}`), `≤ ${slaP95} ${t('card.ms')}`, '20%', part('performance', 0.2, p95Unit), true),
      row('p50', p50, textOf(p50, 0, ` ${t('card.ms')}`), `≤ ${slaP50} ${t('card.ms')}`, '15%', part('performance', 0.15, p50Unit), true),
      row('actualRps', rps, textOf(rps, 1, ''), `≥ ${targetRps} RPS`, '15%', part('performance', 0.15, rpsUnit), false),
      row('TTFB', ttfb, textOf(ttfb, 0, ` ${t('card.ms')}`), `≤ ${TTFB_MS} ${t('card.ms')}`, '10%', part('performance', 0.1, ttfbUnit), true)
    ]),
    metricBlock('reliability', relParent.title, shown(relParent, relMissing).score, relParent.weight, shown(relParent, relMissing).contribution, relParent.threshold, [
      row('availability', avail, textOf(avail, 1, '%'), '≥ 99.5%', '25%', part('reliability', 0.25, avail == null ? null : clamp01(avail / 100)), false),
      row('R', runRel, textOf(runRel, 1, '%'), 'S/10', '20%', part('reliability', 0.2, runRel == null ? null : clamp01(runRel / 100)), false),
      row('errorRate', relErr, textOf(relErr, 2, '%'), t('card.lowerBetter'), '15%', part('reliability', 0.15, relErr == null ? null : 1 - clamp01(relErr / 100)), true),
      row('faultTolerance', fault, textOf(fault, 1, '%'), t('card.client4xx'), '20%', part('reliability', 0.2, fault == null ? null : clamp01(fault / 100)), false),
      row('dataIntegrity', integ, textOf(integ, 1, '%'), t('card.nearHundred'), '20%', part('reliability', 0.2, integ == null ? null : clamp01(integ / 100)), false),
      row('MTTR', mttr == null ? 0 : mttr, mttr == null ? t('report.byRegulation') : textOf(mttr, 0, ` ${t('card.min')}`), `≤ 30 ${t('card.min')}`, t('report.penalty'), mttr == null || mttr <= 30 ? '0' : fmt(-10 * weightOf('reliability'), 1), true, mttr == null)
    ]),
    metricBlock('scalability', testServer ? `${scalParent.title} · ${t('report.testServer')}` : scalParent.title, shown(scalParent, scalMissing).score, scalParent.weight, shown(scalParent, scalMissing).contribution, scalParent.threshold, [
      row('throughputScaling', asPct(scal.throughputScaling), [textOf(asPct(scal.throughputScaling), 1, '%'), testServer ? t('report.testServer') : null].filter(Boolean).join(' · ') || null, t('card.linearScale'), '35%', part('scalability', 0.35, clamp01(scal.throughputScaling)), false),
      row('latencyDegradation', asPct(scal.latencyDegradation), [textOf(asPct(scal.latencyDegradation), 1, '%'), testServer ? t('report.testServer') : null].filter(Boolean).join(' · ') || null, t('card.noDegrade'), '25%', part('scalability', 0.25, scal.latencyDegradation == null ? null : 1 - clamp01(scal.latencyDegradation)), true),
      row('saturation', stages ? 1 : null, saturationText || none, 'p95 / RPS', '—', '—', false),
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
      row('countHigh', sec.zapFailed ? null : num(sec.countHigh), sec.zapFailed ? toolFailed : textOf(num(sec.countHigh), 0, ''), '0', '−30', sec.countHigh == null ? none : fmt(-30 * num(sec.countHigh) * weightOf('security'), 1), true),
      row('countMedium', sec.zapFailed ? null : num(sec.countMedium), sec.zapFailed ? toolFailed : textOf(num(sec.countMedium), 0, ''), '0', '−10', sec.countMedium == null ? none : fmt(-10 * num(sec.countMedium) * weightOf('security'), 1), true),
      row('countLow', sec.zapFailed ? null : num(sec.countLow), sec.zapFailed ? toolFailed : textOf(num(sec.countLow), 0, ''), '0', '−3', sec.countLow == null ? none : fmt(-3 * num(sec.countLow) * weightOf('security'), 1), true),
      row('countInfo', sec.zapFailed ? null : num(sec.countInfo), sec.zapFailed ? toolFailed : textOf(num(sec.countInfo), 0, ''), '0', '−0.5', sec.countInfo == null ? none : fmt(-0.5 * num(sec.countInfo) * weightOf('security'), 1), true),
      row('authEnforcement', sec.authEnforcementFailed == null ? null : (sec.authEnforcementFailed ? 1 : 0), sec.authEnforcementFailed == null ? none : (sec.authDeclared === false ? t('card.authOpen') : sec.authEnforcementFailed ? t('card.authFail') : t('card.authOk')), t('card.authOk'), '−25', sec.authEnforcementFailed == null ? none : sec.authEnforcementFailed ? fmt(-25 * weightOf('security'), 1) : '0', true),
      row('tls', testServer ? 0 : (sec.tlsDisabled == null ? null : (sec.tlsDisabled ? 1 : 0)), testServer ? t('report.testServer') : (sec.tlsDisabled == null ? none : (sec.tlsDisabled ? t('card.tlsOff') : t('card.tlsOn'))), t('card.tlsOn'), '−30', testServer ? '0' : (sec.tlsDisabled == null ? none : sec.tlsDisabled ? fmt(-30 * weightOf('security'), 1) : '0'), true),
      row('sensitiveData', sec.sensitiveDataExposed == null ? null : (sec.sensitiveDataExposed ? 1 : 0), sec.sensitiveDataExposed == null ? none : (sec.sensitiveDataExposed ? t('card.dataLeak') : t('card.dataOk')), t('card.dataOk'), '−20', sec.sensitiveDataExposed == null ? none : sec.sensitiveDataExposed ? fmt(-20 * weightOf('security'), 1) : '0', true),
      row('hardcodedSecretsCount', secretCount, sec.secretsCheckFailed ? toolFailed : textOf(secretCount, 0, ''), '0', '−20', secretPenalty == null ? none : fmt(-secretPenalty * weightOf('security'), 1), true)
    ]),
    metricBlock('compatibility', parent('compatibility').title, parent('compatibility').score, parent('compatibility').weight, parent('compatibility').contribution, parent('compatibility').threshold, [
      row('interoperability', asPct(comp.interoperability), textOf(asPct(comp.interoperability), 1, '%'), 'Accept / Content-Type', '30%', part('compatibility', 0.3, clamp01(comp.interoperability)), false),
      row('backwardCompatibility', asPct(comp.backwardCompatibility), textOf(asPct(comp.backwardCompatibility), 1, '%'), t('card.noBreaking'), '25%', part('compatibility', 0.25, clamp01(comp.backwardCompatibility)), false),
      row('openApiCompliance', asPct(comp.openApiCompliance), textOf(asPct(comp.openApiCompliance), 1, '%'), 'Spectral', '25%', part('compatibility', 0.25, clamp01(comp.openApiCompliance)), false),
      row('contentNegotiation', asPct(comp.contentNegotiation), textOf(asPct(comp.contentNegotiation), 1, '%'), '406 / 415', '20%', part('compatibility', 0.2, clamp01(comp.contentNegotiation)), false)
    ]),
    metricBlock('documentation', parent('documentation').title, shown(parent('documentation'), docMissing).score, parent('documentation').weight, shown(parent('documentation'), docMissing).contribution, parent('documentation').threshold, [
      row('openApiCoverage', asPct(doc.openApiCoverage), textOf(asPct(doc.openApiCoverage), 1, '%'), '≥ 95%', '40%', part('documentation', 0.4, clamp01(doc.openApiCoverage)), false),
      row('schemaCompleteness', asPct(doc.schemaCompleteness), textOf(asPct(doc.schemaCompleteness), 1, '%'), '≥ 95%', '30%', part('documentation', 0.3, clamp01(doc.schemaCompleteness)), false),
      row('errorCodesCoverage', asPct(doc.errorCodesCoverage), textOf(asPct(doc.errorCodesCoverage), 1, '%'), '≥ 95%', '20%', part('documentation', 0.2, clamp01(doc.errorCodesCoverage)), false),
      row('changelogPresence', asPct(doc.changelogPresence), textOf(asPct(doc.changelogPresence), 0, '%'), t('report.present'), '5%', part('documentation', 0.05, clamp01(doc.changelogPresence)), false),
      row('readmePresence', asPct(doc.readmePresence), textOf(asPct(doc.readmePresence), 0, '%'), t('report.present'), '5%', part('documentation', 0.05, clamp01(doc.readmePresence)), false)
    ]),
    metricBlock('portability', parent('portability').title, shown(parent('portability'), portMissing).score, parent('portability').weight, shown(parent('portability'), portMissing).contribution, parent('portability').threshold, [
      row('installability', asPct(port.installability), textOf(asPct(port.installability), 1, '%'), t('report.composeFile'), '37.5%', part('portability', 0.375, clamp01(port.installability)), false),
      row('adaptability', asPct(port.adaptability), textOf(asPct(port.adaptability), 1, '%'), t('card.noLatest'), '37.5%', part('portability', 0.375, clamp01(port.adaptability)), false),
      row('replaceability', asPct(port.replaceability), textOf(asPct(port.replaceability), 1, '%'), t('report.externalConfig'), '25%', part('portability', 0.25, clamp01(port.replaceability)), false)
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
  const latest = ctx.latest || {};
  const gate = ctx.gate || {};
  const env = project.environment === 'internal'
    ? t('projects.envInternal')
    : project.environment === 'external'
      ? t('projects.envExternal')
      : (project.environment || '—');
  const q = num(run?.score ?? (ctx.summary?.scoredEndpoints ? ctx.summary.averageScore : latest.overallScore));
  const threshold = num(ctx.summary?.recommendedScore) ?? num(gate.passThreshold) ?? 85;
  const startedAt = run?.createdAt || latest.measuredAt;
  const finishedAt = run?.finishedAt;
  const stamp = formatDateTime;
  return [
    [t('report.project'), project.name || '—'],
    [t('report.description'), project.description || '—'],
    [t('report.environment'), env],
    [t('projects.allowHttp'), project.allowHttp || latest?.extras?.testServer ? t('report.testServer') : '—'],
    [t('report.baseUrl'), project.baseUrl || '—'],
    [t('report.server'), project.targetServer || '—'],
    [t('report.memory'), project.serverMemory || '—'],
    [t('report.ram'), project.serverRam || '—'],
    [t('report.os'), project.serverOs || '—'],
    [t('report.openApi'), project.openApiUrl || '—'],
    [t('report.apiCount'), String(ctx.summary?.scoredEndpoints || ctx.endpoints?.length || 0)],
    [t('report.testNumber'), run?.testNumber ? String(run.testNumber) : '—'],
    [t('report.startedAt'), stamp(startedAt)],
    [t('report.finishedAt'), stamp(finishedAt)],
    [t('report.tester'), testerName(run, locale)],
    [t('report.score'), q == null ? '—' : fmt(q, 1)],
    [t('report.threshold'), `${fmt(threshold, 0)} · ${gateLine(gate, t)}`],
    [t('report.sla'), `p95 ≤ ${gate.slaP95Ms ?? 500} ${t('card.ms')}, p50 ≤ ${gate.slaP50Ms ?? 200} ${t('card.ms')}, RPS ≥ ${gate.targetRps ?? 100}`],
    [t('report.verdict'), verdictText(ctx.summary?.verdict || latest.status) || '—']
  ];
}

function previousSnapshot(ctx) {
  const history = ctx.history || [];
  const current = ctx.latest;
  const newerFirst = [...history].reverse();
  return newerFirst.find((item) => item && item !== current && item.id !== current?.id && item.measuredAt !== current?.measuredAt) || null;
}

function shift(now, was, lowerBetter, t, hasPrevious, wasText, digits) {
  if (!hasPrevious) return ['—', '—', '—'];
  const shown = wasText || '—';
  if (now == null || was == null || Number.isNaN(Number(now)) || Number.isNaN(Number(was))) {
    return [shown, '—', t('report.noData')];
  }
  const delta = Number(now) - Number(was);
  const places = digits ?? (Math.abs(delta) < 10 ? 2 : 1);
  return [shown, signed(delta, places), outcome(delta, lowerBetter, t)];
}

export async function downloadQualityReport(ctx, t, locale) {
  const [font, run] = await Promise.all([loadFont(), loadTest(ctx)]);
  const doc = new jsPDF({ unit: 'pt', format: 'a4' });
  useReportFont(doc, font);

  const margin = 22;
  const contentWidth = doc.internal.pageSize.getWidth() - margin * 2;
  doc.setFontSize(13);
  doc.text(t('report.title'), margin, 26);

  const facts = projectFacts(ctx, t, locale, run);
  const paired = [];
  for (let i = 0; i < facts.length; i += 2) {
    paired.push([facts[i][0], facts[i][1], facts[i + 1]?.[0] || '', facts[i + 1]?.[1] || '']);
  }
  const labelWidth = 102;
  const valueWidth = contentWidth / 2 - labelWidth;

  autoTable(doc, {
    startY: 36,
    margin: { left: margin, right: margin, top: 16, bottom: 14 },
    theme: 'plain',
    styles: { font: 'DejaVu', fontSize: 8, cellPadding: 1.4, textColor: [20, 32, 48], overflow: 'linebreak' },
    columnStyles: {
      0: { cellWidth: labelWidth, fontStyle: 'bold', textColor: [20, 32, 48] },
      1: { cellWidth: valueWidth },
      2: { cellWidth: labelWidth, fontStyle: 'bold', textColor: [20, 32, 48] },
      3: { cellWidth: valueWidth }
    },
    body: paired
  });

  const previous = previousSnapshot(ctx);
  const beforeAt = previous?.measuredAt ? formatDateTime(previous.measuredAt) : '';
  const currentAt = ctx.latest?.measuredAt ? formatDateTime(ctx.latest.measuredAt) : '—';
  const when = previous?.measuredAt
    ? `${t('report.improvements')}: ${t('report.was')} ${beforeAt} → ${t('report.current')} ${currentAt}`
    : t('report.noPrev');
  const noteY = doc.lastAutoTable.finalY + 10;
  doc.setFont('DejaVu');
  doc.setFontSize(8);
  doc.setTextColor(80);
  const noteLines = doc.splitTextToSize(when, contentWidth);
  doc.text(noteLines, margin, noteY);
  doc.setTextColor(20);

  const wasBlocks = previous ? buildMetrics(previous, ctx.gate, t) : null;
  const current = run?.subScores
    ? { ...ctx.latest, scores: run.subScores, overallScore: run.score ?? ctx.latest?.overallScore }
    : ctx.latest;
  const group = (text) => ({ content: text, styles: { fillColor: [22, 63, 115], textColor: 255, fontStyle: 'bold' } });
  const body = [];
  buildMetrics(current, ctx.gate, t).forEach((block, index) => {
    const was = wasBlocks?.[index];
    const nowScore = num(current?.scores?.[block.key]);
    const wasScore = previous ? num(previous.scores?.[block.key]) : null;
    const [wasCell, deltaCell, resultCell] = shift(nowScore, wasScore, false, t, Boolean(previous), was?.score, 1);
    body.push([
      group(block.title),
      group(block.score),
      group(block.weight),
      group(block.contribution),
      group(''),
      group(wasCell),
      group(deltaCell),
      group(resultCell)
    ]);
    block.children.forEach((child, childIndex) => {
      const before = was?.children?.[childIndex];
      const compared = child.settled
        ? [before?.text || '—', '0', t('report.same')]
        : shift(child.raw, before?.raw, child.lowerBetter, t, Boolean(previous), before?.text);
      body.push([`  ${child.name}`, child.text, child.weight, child.contribution, child.goal, ...compared]);
    });
  });

  const metricWidth = 122;
  const valueCol = 56;
  const weightCol = 34;
  const contributionCol = 56;
  const goalCol = 78;
  const wasCol = 56;
  const deltaCol = 46;
  autoTable(doc, {
    startY: noteY + noteLines.length * 10,
    margin: { left: margin, right: margin, bottom: 14 },
    tableWidth: contentWidth,
    styles: { font: 'DejaVu', fontSize: 8, cellPadding: 1.5, overflow: 'linebreak', valign: 'middle', textColor: [20, 32, 48] },
    headStyles: { font: 'DejaVu', fontStyle: 'bold', fillColor: [15, 40, 72], textColor: 255, fontSize: 7, overflow: 'linebreak', cellPadding: 1.6, halign: 'center' },
    head: [[t('report.metric'), t('report.value'), t('report.weight'), t('report.contribution'), t('report.goal'), t('report.was'), t('report.delta'), t('report.result')]],
    body,
    columnStyles: {
      0: { cellWidth: metricWidth, overflow: 'linebreak', halign: 'left' },
      1: { cellWidth: valueCol, halign: 'center' },
      2: { cellWidth: weightCol, halign: 'center' },
      3: { cellWidth: contributionCol, halign: 'center' },
      4: { cellWidth: goalCol, halign: 'center' },
      5: { cellWidth: wasCol, halign: 'center' },
      6: { cellWidth: deltaCol, halign: 'center' },
      7: { cellWidth: contentWidth - metricWidth - valueCol - weightCol - contributionCol - goalCol - wasCol - deltaCol, halign: 'center' }
    }
  });

  const safe = String(ctx.selectedProject?.name || 'apiqa').replace(/[^\w\u0400-\u04FF.-]+/g, '_');
  doc.save(`${safe}-report.pdf`);
}

export async function downloadRunReport(run, project, gate, t, locale) {
  const font = await loadFont();
  const doc = new jsPDF({ unit: 'pt', format: 'a4' });
  useReportFont(doc, font);

  const margin = 22;
  const contentWidth = doc.internal.pageSize.getWidth() - margin * 2;
  const stamp = formatDateTime;
  const kazakh = String(locale || '').toLowerCase().startsWith('kk');
  const author = (kazakh ? (run.testerShortKz || run.testerShortRu) : (run.testerShortRu || run.testerShortKz))
    || run.startedBy
    || '—';
  const scores = run.subScores || {};
  const chars = withProjectWeights(gate);

  doc.setFontSize(13);
  doc.text(t('report.title'), margin, 26);
  doc.setFontSize(8);
  doc.setTextColor(80);
  doc.text(project?.name || '', margin, 38);
  doc.setTextColor(20);

  const facts = [
    [t('report.project'), project?.name || '—'],
    [t('history.test'), run.testNumber ? String(run.testNumber) : '—'],
    [t('report.startedAt'), stamp(run.createdAt)],
    [t('report.finishedAt'), stamp(run.finishedAt)],
    [t('report.tester'), author],
    [t('report.score'), run.score == null ? '—' : fmt(run.score, 1)],
    [t('report.threshold'), run.threshold == null ? '—' : fmt(run.threshold, 0)],
    [t('report.verdict'), verdictText(run.verdict || run.status) || '—']
  ];
  const paired = [];
  for (let i = 0; i < facts.length; i += 2) {
    paired.push([facts[i][0], facts[i][1], facts[i + 1]?.[0] || '', facts[i + 1]?.[1] || '']);
  }
  const labelWidth = 102;
  const valueWidth = contentWidth / 2 - labelWidth;
  autoTable(doc, {
    startY: 44,
    margin: { left: margin, right: margin, top: 16, bottom: 14 },
    theme: 'plain',
    styles: { font: 'DejaVu', fontSize: 8, cellPadding: 1.4, textColor: [20, 32, 48], overflow: 'linebreak' },
    columnStyles: {
      0: { cellWidth: labelWidth, textColor: [80, 90, 105] },
      1: { cellWidth: valueWidth },
      2: { cellWidth: labelWidth, textColor: [80, 90, 105] },
      3: { cellWidth: valueWidth }
    },
    body: paired
  });

  const body = chars.map((item) => {
    const score = num(scores[item.key]);
    const contribution = score == null ? null : item.weight * score;
    return [
      t(`char.${item.key}`),
      score == null ? '—' : fmt(score, 1),
      `${(item.weight * 100).toFixed(0)}%`,
      contribution == null ? '—' : fmt(contribution, 1)
    ];
  });
  autoTable(doc, {
    startY: doc.lastAutoTable.finalY + 12,
    margin: { left: margin, right: margin, bottom: 14 },
    tableWidth: contentWidth,
    styles: { font: 'DejaVu', fontSize: 8, cellPadding: 1.5, overflow: 'linebreak', valign: 'middle', textColor: [20, 32, 48] },
    headStyles: { font: 'DejaVu', fontStyle: 'bold', fillColor: [15, 40, 72], textColor: 255, fontSize: 7, overflow: 'linebreak', cellPadding: 1.6 },
    head: [[t('report.metric'), t('report.value'), t('report.weight'), t('report.contribution')]],
    body
  });

  const safe = String(project?.name || 'apiqa').replace(/[^\w\u0400-\u04FF.-]+/g, '_');
  const number = run.testNumber || 'run';
  doc.save(`${safe}-test-${number}.pdf`);
}
