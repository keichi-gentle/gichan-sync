import * as C from './calc.js';
import { ALLERGY_STATUS, buildAllergySummary, escapeHtml } from './allergy.js';
import { saveAllergens } from './event-entry.js';
import { showSaveToast } from './settings.js';
import { canWrite } from './roles.js';

const FEED_SOLID = '<span class="cat-feed">수유</span>/<span class="cat-solid">이유식</span>';

let charts = [];
let allEvents = [];
let currentPeriod = '7일';

/** keepView: 화면을 보는 중에 데이터만 바뀐 경우 — 선택한 기간과 스크롤 위치를 유지한다 */
export function renderReport(events, container, keepView = false) {
  allEvents = events;
  if (keepView && events.length && document.getElementById('rpt-charts')) {
    const scroller = container.closest('.tab-content');
    const top = scroller.scrollTop;
    refreshReport(currentPeriod);
    scroller.scrollTop = top;
    return;
  }
  destroyCharts();

  if (!events.length) {
    container.innerHTML = '<div class="empty-state">데이터가 없습니다.<br>설정 탭에서 Excel 파일을 가져와 주세요.</div>';
    return;
  }

  container.innerHTML = buildPeriodButtons() + '<div id="rpt-summary"></div><div id="rpt-allergy"></div><div id="rpt-charts"></div>';
  bindPeriodButtons(container);
  container.querySelector('#rpt-allergy').addEventListener('click', onAllergyClick);
  refreshReport('7일');
}

function buildPeriodButtons() {
  return `<div class="period-buttons">
    ${['1일','3일','7일','14일','30일','전체'].map(p =>
      `<button class="period-btn${p === '7일' ? ' active' : ''}" data-period="${p}">${p}</button>`
    ).join('')}
  </div>`;
}

function bindPeriodButtons(container) {
  container.querySelector('.period-buttons').addEventListener('click', e => {
    const btn = e.target.closest('.period-btn');
    if (!btn) return;
    container.querySelectorAll('.period-btn').forEach(b => b.classList.remove('active'));
    btn.classList.add('active');
    refreshReport(btn.dataset.period);
  });
}

function refreshReport(period) {
  currentPeriod = period;
  destroyCharts();
  const filtered = filterByPeriod(allEvents, period);
  renderSummary(filtered, period);
  renderAllergyList();
  renderCharts(filtered, period);
}

function filterByPeriod(events, period) {
  if (period === '전체') return events;
  const days = parseInt(period);
  const cutoff = new Date(); cutoff.setDate(cutoff.getDate() - days + 1); cutoff.setHours(0,0,0,0);
  return events.filter(e => e.date >= cutoff);
}

// ── 알러지 확인 목록 (기간과 상관없이 전체 기록) ──
function renderAllergyList() {
  const all = buildAllergySummary(allEvents);
  const writable = canWrite();
  const by = status => all.filter(a => a.status === status);
  const groups = [['ok', '가능'], ['wait', '확인 중'], ['no', '불가능']];
  const name = a => `<i class="alg-${a.status}">${ALLERGY_STATUS[a.status].icon}</i><b>${escapeHtml(a.name)}</b>`;
  const line = (a, rest) => `<div class="alg-line">${name(a)}${rest}</div>`;

  document.getElementById('rpt-allergy').innerHTML = `<div class="chart-card">
    <h3>알러지 확인 목록 <span class="alg-hint">전체 기간 기준</span></h3>
    <div class="alg-counts">${groups.map(([status, title]) => {
      const count = by(status).length;
      return `<span class="alg-count alg-${status}${count ? ' on' : ''}">${ALLERGY_STATUS[status].icon} ${title} ${count}</span>`;
    }).join('')}</div>
    <div class="alg-grid">${by('ok').map(a => line(a, `<span>${a.count}회 · ${fmtDay(a.lastDate)}</span>${a.pastReactionDate
      ? `<span class="alg-past">과거 반응 있음 (${fmtDay(a.pastReactionDate)})</span>` : ''}`)).join('')}</div>
    ${by('wait').map(a => line(a, `<span>${fmtDay(a.lastDate)}</span>${writable && a.waitingEvent?.id
      ? `<button data-set="ok" data-name="${escapeHtml(a.name)}">✓ 통과</button><button data-set="no" data-name="${escapeHtml(a.name)}">✕ 불가</button>` : ''}`)).join('')}
    ${by('no').map(a => line(a, `<span>${escapeHtml(a.memo)}</span><span>${fmtDay(a.lastDate)}</span>`)).join('')}
    ${all.length ? '' : '<div class="alg-hint">이유식을 기록할 때 알러지 항목을 추가하면 여기에 모입니다.</div>'}
  </div>`;
}

/** '확인 중'으로 적은 가장 최근 기록의 상태를 바꿔 저장 */
async function onAllergyClick(e) {
  const btn = e.target.closest('button[data-set]');
  if (!btn) return;
  const { name, set: status } = btn.dataset;
  const evt = buildAllergySummary(allEvents).find(a => a.name === name)?.waitingEvent;
  if (!evt) return;

  const before = evt.allergens;
  evt.allergens = before.map(a => a.name === name ? { ...a, status } : a);
  renderAllergyList();
  try {
    await saveAllergens(evt.id, evt.allergens);
    showSaveToast(`✓ ${name} → ${ALLERGY_STATUS[status].text}`);
  } catch (err) {
    evt.allergens = before;
    if (document.getElementById('rpt-allergy')) renderAllergyList();
    showSaveToast(`변경 실패: ${err.message}`, true);
  }
}

function renderSummary(events, period) {
  const now = new Date();
  const todayCount = C.getDailyFeedCount(events, now);
  const todayTotal = C.getDailyFeedTotal(events, now);
  const summary = C.getDailySummary(events, now);
  const avgInterval = C.formatInterval(C.getAvgFeedingInterval(events, null));

  // 기록이 있는 날의 하루 합계 평균 — 로컬(KST) 날짜 기준 그룹화
  const dailyAverage = (filterFn, amountFn) => {
    const totals = groupByDate(events.filter(filterFn)).map(g => sumBy(g.events, amountFn));
    return totals.length > 0 ? Math.round(totals.reduce((a, b) => a + b, 0) / totals.length) : 0;
  };

  // 신체 최신 데이터 (전체 기간에서 각각의 최신)
  const bodyEvts = allEvents.filter(e => e.category === '신체측정' && C.getFullDateTime(e))
    .sort((a, b) => C.getFullDateTime(b) - C.getFullDateTime(a));
  const findBody = (kw, pat) => {
    const evt = bodyEvts.find(e => e.detail && e.detail.includes(kw));
    if (!evt) return '-';
    const m = evt.detail.match(pat);
    return m ? m[1] : '-';
  };
  const lastH = findBody('키', /키\s*([\d.]+cm)/);
  const lastW = findBody('몸무게', /몸무게\s*([\d.]+kg)/);

  document.getElementById('rpt-summary').innerHTML = `
    <div class="summary-wrap summary-2row">
      <div class="summary-card"><div class="label">오늘 수유</div><div class="value bowel-stack cat-feed"><div>${todayTotal}ml</div><div>${todayCount}회</div></div></div>
      <div class="summary-card"><div class="label">오늘 이유식</div><div class="value bowel-stack cat-solid"><div>${C.getDailySolidTotal(events, now)}g</div><div>${C.getDailySolidCount(events, now)}회</div></div></div>
      <div class="summary-card"><div class="label">일평균</div><div class="value bowel-stack"><div class="cat-feed">${dailyAverage(C.isFeeding, C.getTotalFeedAmount)}ml</div><div class="cat-solid">${dailyAverage(C.isSolid, e => e.solidAmount || 0)}g</div></div></div>
      <div class="summary-card"><div class="label">평균 식사텀</div><div class="value">${avgInterval}</div></div>
      <div class="summary-card"><div class="label">오늘 배변</div><div class="value bowel-stack"><div style="color:var(--cat-urine)">소변 ${summary.urineCount}회</div><div style="color:var(--cat-stool)">대변 ${summary.stoolCount}회</div></div></div>
      <div class="summary-card"><div class="label">신체</div><div class="value bowel-stack cat-body"><div>${lastH}</div><div>${lastW}</div></div></div>
    </div>`;
}

function renderCharts(events, period) {
  const el = document.getElementById('rpt-charts');
  const shortPeriod = ['1일','3일','7일','14일'].includes(period);
  const s = getComputedStyle(document.documentElement);
  const feedColor = s.getPropertyValue('--cat-feed').trim();
  const solidColor = s.getPropertyValue('--cat-solid').trim();
  const bowelColor = s.getPropertyValue('--cat-bowel').trim();
  const mealColor = s.getPropertyValue('--cat-system').trim(); // 식사텀(분유+이유식 통합)
  const urineColor = s.getPropertyValue('--cat-urine').trim();
  const stoolColor = s.getPropertyValue('--cat-stool').trim();
  const gridColor = s.getPropertyValue('--border').trim();
  const textColor = s.getPropertyValue('--text-mid').trim();

  const defaultScales = {
    x: { ticks: { color: textColor, font: { size: 11 } }, grid: { color: gridColor } },
    y: { ticks: { color: textColor, font: { size: 11 } }, grid: { color: gridColor }, beginAtZero: true },
  };

  // 자동 스케일 (0부터 시작하지 않음, 음수로는 내려가지 않음)
  const flatTicks = { color: textColor, font: { size: 11 }, maxRotation: 0, autoSkipPadding: 12 }; // 날짜를 눕혀 차트 높이를 확보
  function autoScales(values) {
    const min = Math.min(...values);
    const max = Math.max(...values);
    const margin = (max - min) * 0.2 || 1;
    return {
      x: { ticks: flatTicks, grid: { color: gridColor } },
      y: { ticks: { color: textColor, font: { size: 11 } }, grid: { color: gridColor }, suggestedMin: Math.max(0, Math.floor(min - margin)), suggestedMax: Math.ceil(max + margin) },
    };
  }

  const foods = events.filter(e => (C.isFeeding(e) || C.isSolid(e)) && C.getFullDateTime(e)).sort((a,b) => C.getFullDateTime(a)-C.getFullDateTime(b));

  // 수유/이유식 두 선을 함께 그리는 차트. 기록이 있는 쪽만 그리고, 빈 칸은 이어서 그린다
  function drawFoodChart(canvasId, labels, feedVals, solidVals, pointRadius) {
    const line = (label, data, color) => ({ label, data, borderColor: color, backgroundColor: color, borderWidth: 2, tension: 0, fill: false, spanGaps: true, pointRadius });
    const datasets = [line('수유 (ml)', feedVals, feedColor), line('이유식 (g)', solidVals, solidColor)]
      .filter(d => d.data.some(v => v != null));
    if (!datasets.length) { markEmpty(canvasId); return; }
    charts.push(new Chart(el.querySelector(`#${canvasId}`), {
      type: 'line',
      data: { labels, datasets },
      options: {
        responsive: true,
        interaction: { mode: 'nearest', axis: 'x', intersect: false },
        plugins: {
          legend: { labels: { color: textColor, boxWidth: 14, boxHeight: 2 } },
          tooltip: { callbacks: { label: ctx => {
            const [, name, unit] = ctx.dataset.label.match(/(.+) \((.+)\)/);
            return `${name}: ${ctx.parsed.y}${unit}`;
          }}},
        },
        scales: autoScales(datasets.flatMap(d => d.data).filter(v => v != null)),
      },
    }));
  }


  const bodySuffix = shortPeriod ? ' <span class="alg-hint">최근 10개 고정 (14일 이하 선택)</span>' : '';
  el.innerHTML = chartCard(`1회 ${FEED_SOLID} 변화 추이`, 'chart1')
    + chartCard(`일별 ${FEED_SOLID} 추이`, 'chart2')
    + chartCard('최근 식사텀 추이', 'chart-interval-trend')
    + chartCard('식사텀 분포', 'chart3')
    + chartCard('키/몸무게 변화량' + bodySuffix, 'chart-body')
    + chartCard('일별 배변 횟수', 'chart4')
    + chartCard('카테고리별 이벤트 비율', 'chart5')
    + chartCard('일별 이벤트 현황', 'chart6');

  // Chart 1: 1회 수유/이유식 추이
  drawFoodChart('chart1', foods.map(e => fmtShort(C.getFullDateTime(e))),
    foods.map(e => C.isFeeding(e) ? C.getTotalFeedAmount(e) : null),
    foods.map(e => C.isSolid(e) ? e.solidAmount : null), 2);

  // Chart: 최근 식사텀 추이 (Line, 직선, Y축 유동) — _feedingIntervalMs 활용
  const intervalPoints = foods
    .filter(e => e._feedingIntervalMs != null && e._feedingIntervalMs > 0)
    .map(e => ({ date: C.getFullDateTime(e), hours: e._feedingIntervalMs / 3600000 }));
  if (intervalPoints.length > 0) {
    const vals = intervalPoints.map(x => x.hours);
    charts.push(new Chart(el.querySelector('#chart-interval-trend'), {
      type: 'line',
      data: {
        labels: intervalPoints.map(x => fmtShort(x.date)),
        datasets: [{ label: '식사텀', data: vals, borderColor: mealColor, backgroundColor: mealColor + '33', tension: 0, fill: false, pointRadius: 3 }],
      },
      options: {
        responsive: true,
        plugins: {
          legend: { display: false },
          tooltip: { callbacks: { label: ctx => {
            const h = Math.floor(ctx.parsed.y);
            const m = Math.round((ctx.parsed.y - h) * 60);
            return `식사텀: ${h}시간 ${m}분`;
          }}}
        },
        scales: autoScales(vals),
      },
    }));
  } else { markEmpty('chart-interval-trend'); }

  // Chart 2: 일별 수유/이유식 추이
  const foodDays = groupByDate(foods);
  const dayTotals = (filterFn, amountFn) => foodDays.map(g => {
    const list = g.events.filter(filterFn);
    return list.length ? sumBy(list, amountFn) : null;
  });
  drawFoodChart('chart2', foodDays.map(g => g.label),
    dayTotals(C.isFeeding, C.getTotalFeedAmount), dayTotals(C.isSolid, e => e.solidAmount || 0), 3);

  // Chart 3: 식사텀 분포 (Bar)
  const meals = C.getMeals(events);
  const intervals = meals.slice(1).map((meal, i) => (meal.start - meals[i].start) / 3600000);
  if (intervals.length > 0) {
    const buckets = {};
    intervals.forEach(h => {
      const key = h < 1 ? '~1h' : h < 2 ? '1~2h' : h < 3 ? '2~3h' : h < 4 ? '3~4h' : h < 5 ? '4~5h' : '5h+';
      buckets[key] = (buckets[key] || 0) + 1;
    });
    const labels = ['~1h','1~2h','2~3h','3~4h','4~5h','5h+'];
    charts.push(new Chart(el.querySelector('#chart3'), {
      type: 'bar',
      data: {
        labels,
        datasets: [{ label: '횟수', data: labels.map(l => buckets[l] || 0), backgroundColor: mealColor + 'AA' }],
      },
      options: { responsive: true, plugins: { legend: { display: false } }, scales: defaultScales },
    }));
  } else { markEmpty('chart3'); }

  // Chart 7: 키/몸무게 변화량 (왼쪽 cm, 오른쪽 kg) — 14일 이하 기간은 allEvents에서 최근 10개
  const measure = (e, pattern) => { const m = (e.detail || '').match(pattern); return m && parseFloat(m[1]) > 0 ? parseFloat(m[1]) : null; };
  let bodyData = groupByDate((shortPeriod ? allEvents : events).filter(e => e.category === '신체측정')).map(g => {
    const lastOf = pattern => g.events.map(e => measure(e, pattern)).filter(v => v != null).pop() ?? null;
    return { label: fmtDay(g.date), height: lastOf(/키\s*([\d.]+)/), weight: lastOf(/몸무게\s*([\d.]+)/) };
  }).filter(x => x.height != null || x.weight != null);
  if (shortPeriod) bodyData = bodyData.slice(-10);
  if (bodyData.length > 0) {
    const heightColor = s.getPropertyValue('--body-height').trim();
    const weightColor = mealColor;
    // 한 번만 측정한 기간은 두 점이 겹치지 않도록 키는 위쪽, 몸무게는 아래쪽에 놓는다
    const axis = (values, color, unit, single) => {
      const vals = values.filter(v => v != null);
      const min = Math.min(...vals), max = Math.max(...vals);
      const margin = (max - min) * 0.2 || 1;
      return {
        ticks: { color, font: { size: 11 } }, title: { display: true, text: unit, color },
        suggestedMin: single === 'top' ? min - 3 : Math.floor(min - margin),
        suggestedMax: single === 'bottom' ? max + 3 : Math.ceil(max + margin),
      };
    };
    const single = bodyData.length === 1;
    const heights = bodyData.map(x => x.height), weights = bodyData.map(x => x.weight);
    charts.push(new Chart(el.querySelector('#chart-body'), {
      type: 'line',
      data: {
        labels: bodyData.map(x => x.label),
        datasets: [
          { label: '키 (cm)', data: heights, borderColor: heightColor, backgroundColor: heightColor, borderWidth: 2, tension: 0, spanGaps: true, pointRadius: 5, yAxisID: 'y' },
          { label: '몸무게 (kg)', data: weights, borderColor: weightColor, backgroundColor: weightColor, borderWidth: 2, borderDash: [6, 4], tension: 0, spanGaps: true, pointRadius: 5, pointStyle: 'rectRot', yAxisID: 'y2' },
        ].filter(d => d.data.some(v => v != null)),
      },
      options: {
        responsive: true,
        interaction: { mode: 'index', intersect: false },
        plugins: {
          legend: { onClick: (e, item, legend) => {
            // 범례를 눌러 선을 숨기면 그 선의 축도 함께 숨긴다
            const { chart } = legend;
            const show = !chart.isDatasetVisible(item.datasetIndex);
            chart.setDatasetVisibility(item.datasetIndex, show);
            chart.options.scales[chart.data.datasets[item.datasetIndex].yAxisID].display = show;
            chart.update();
          }, labels: { color: textColor, usePointStyle: true, boxWidth: 8, boxHeight: 8 } },
          tooltip: { callbacks: { label: ctx => ctx.dataset.yAxisID === 'y' ? `키: ${ctx.parsed.y.toFixed(1)} cm` : `몸무게: ${ctx.parsed.y.toFixed(2)} kg` } },
        },
        scales: {
          x: { ticks: flatTicks, grid: { color: gridColor } },
          ...(heights.some(v => v != null) ? { y: { ...axis(heights, heightColor, 'cm', single && 'top'), grid: { color: gridColor } } } : {}),
          ...(weights.some(v => v != null) ? { y2: { ...axis(weights, weightColor, 'kg', single && 'bottom'), position: 'right', grid: { drawOnChartArea: false } } } : {}),
        },
      },
    }));
  } else { markEmpty('chart-body'); }

  // Chart 4: Daily bowel count (Grouped Bar)
  const bowelGroups = groupByDate(events.filter(e => e.category === '배변'));
  if (bowelGroups.length > 0) {
    charts.push(new Chart(el.querySelector('#chart4'), {
      type: 'bar',
      data: {
        labels: bowelGroups.map(g => g.label),
        datasets: [
          { label: '소변', data: bowelGroups.map(g => g.events.filter(e => e.hasUrine).length), backgroundColor: urineColor + 'AA' },
          { label: '대변', data: bowelGroups.map(g => g.events.filter(e => e.hasStool).length), backgroundColor: stoolColor + 'AA' },
        ],
      },
      options: { responsive: true, plugins: { legend: { labels: { color: textColor } } }, scales: defaultScales },
    }));
  } else { markEmpty('chart4'); }

  // Chart 5: Category pie
  const catCounts = {};
  events.forEach(e => { catCounts[e.category] = (catCounts[e.category] || 0) + 1; });
  const catLabels = Object.keys(catCounts);
  if (catLabels.length > 0) {
    const catColors = catLabels.map(c => C.getCategoryColor(c));
    charts.push(new Chart(el.querySelector('#chart5'), {
      type: 'doughnut',
      data: {
        labels: catLabels,
        datasets: [{ data: catLabels.map(c => catCounts[c]), backgroundColor: catColors }],
      },
      options: { responsive: true, plugins: { legend: { position: 'bottom', labels: { color: textColor } } } },
    }));
  } else { markEmpty('chart5'); }

  // Chart 6: Daily event status (Grouped Bar)
  const allDays = groupByDate(events);
  if (allDays.length > 0) {
    const cats = ['수유','이유식','배변','위생관리','신체측정','건강관리','기타'];
    const catColorMap = cats.map(c => C.getCategoryColor(c));
    charts.push(new Chart(el.querySelector('#chart6'), {
      type: 'bar',
      data: {
        labels: allDays.map(g => g.label),
        datasets: cats.map((c, i) => ({
          label: c,
          data: allDays.map(g => g.events.filter(e => e.category === c).length),
          backgroundColor: catColorMap[i] + 'AA',
        })),
      },
      options: { responsive: true, plugins: { legend: { labels: { color: textColor, font: { size: 11 } } } }, scales: defaultScales },
    }));
  } else { markEmpty('chart6'); }
}

function chartCard(title, canvasId) {
  return `<div class="chart-card"><h3 id="${canvasId}-title">${title}</h3><canvas id="${canvasId}"></canvas></div>`;
}

// 렌더 후 데이터가 없는 차트 제목에 ' 데이터 없음' 접미사
function markEmpty(canvasId) {
  const h = document.getElementById(canvasId + '-title');
  if (h && !h.textContent.includes('데이터 없음')) h.append(' 데이터 없음'); // 제목 안의 색 표시 유지
}

function groupByDate(events) {
  const map = {};
  events.forEach(e => {
    if (!e.date) return;
    // 로컬(KST) 기준 YYYY-MM-DD — toISOString은 UTC라 KST 새벽 데이터를 어제로 분류하는 버그 유발
    const key = C.toDateStr(e.date);
    if (!map[key]) map[key] = { label: key.slice(5).replace('-','/'), date: e.date, events: [] };
    map[key].events.push(e);
  });
  return Object.values(map).sort((a, b) => a.date - b.date);
}

function sumBy(events, amountFn) {
  return events.reduce((sum, e) => sum + amountFn(e), 0);
}

function fmtDay(d) {
  return `${d.getMonth() + 1}/${d.getDate()}`;
}

function fmtShort(d) {
  if (!d) return '';
  return `${String(d.getMonth()+1)}/${String(d.getDate())} ${d.toTimeString().slice(0,5)}`;
}

function destroyCharts() {
  charts.forEach(c => c.destroy());
  charts = [];
}
