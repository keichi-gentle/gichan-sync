import * as C from './calc.js';
import { buildAllergySummary, escapeHtml } from './allergy.js';

export function renderDashboard(events, container) {
  const now = new Date();
  container.innerHTML = buildFeedCard(events, now)
    + buildBowelCard(events, now)
    + buildHygieneCard(events, now)
    + buildBodyCard(events)
    + buildHealthCard(events)
    + buildEtcCard(events);
}

function buildFeedCard(events, now) {
  const milk = C.getLatest(events, C.isFeeding);
  const solid = C.getLatest(events, C.isSolid);
  const nextMeal = C.getNextMeal(C.getMeals(events).pop(), now);
  const avgInterval = C.formatInterval(C.getAvgFeedingInterval(events, 10));
  const waiting = buildAllergySummary(events).filter(a => a.status === 'wait').map(a => escapeHtml(a.name));

  const half = (title, colorClass, evt, count, today) => {
    const time = evt ? C.getFullDateTime(evt) : null;
    return `<div class="card-split-half">
        <div class="food-title ${colorClass}">${title}</div>
        ${row('최근', time ? time.toTimeString().slice(0, 5) : '-')}
        ${row('경과', time ? C.formatElapsed(now - time) : '-')}
        ${row('1회', evt ? evt.amount + (count > 1 ? ` (${count}회)` : '') : '-')}
        ${row('오늘', today)}
      </div>`;
  };

  return `<div class="card">
    <div class="card-title"><span><span class="cat-feed">수유</span> / <span class="cat-solid">이유식</span></span></div>
    <div class="card-split">
      ${half('분유', 'cat-feed', milk, milk?.feedingCount, `${C.getDailyFeedTotal(events, now)}ml / ${C.getDailyFeedCount(events, now)}회`)}
      <div class="card-split-divider"></div>
      ${half('이유식', 'cat-solid', solid, solid?.solidCount, `${C.getDailySolidTotal(events, now)}g / ${C.getDailySolidCount(events, now)}회`)}
    </div>
    <div class="food-footer">
      ${row('다음 식사', nextMeal ? `${nextMeal.time.toTimeString().slice(0, 5)} (${nextMeal.remainText})` : '-')}
      ${row('평균 식사텀', avgInterval)}
      ${solid?.note ? row('이유식 메모', escapeHtml(solid.note)) : ''}
      ${waiting.length ? row('알러지', `<span class="alg-wait">확인 중: ${waiting.join(', ')}</span>`) : ''}
    </div>
  </div>`;
}

function buildBowelCard(events, now) {
  const summary = C.getDailySummary(events, now);
  const urineEl = C.formatElapsed(C.getLastUrineElapsed(events));
  const stoolEl = C.formatElapsed(C.getLastStoolElapsed(events));

  const lastUrine = events.filter(e => e.category === '배변' && e.hasUrine && C.getFullDateTime(e))
    .sort((a, b) => C.getFullDateTime(b) - C.getFullDateTime(a))[0];
  const lastStool = events.filter(e => e.category === '배변' && e.hasStool && C.getFullDateTime(e))
    .sort((a, b) => C.getFullDateTime(b) - C.getFullDateTime(a))[0];
  const urineTime = lastUrine ? C.getFullDateTime(lastUrine).toTimeString().slice(0,5) : '-';
  const stoolTime = lastStool ? C.getFullDateTime(lastStool).toTimeString().slice(0,5) : '-';

  return `<div class="card">
    <div class="card-title cat-bowel">배변</div>
    <div class="bowel-split">
      <div class="bowel-half">
        <div class="bowel-inner">
          <div class="bowel-left">
            <div class="bowel-label" style="color:var(--cat-urine)">소변</div>
            <div class="bowel-time">${urineTime}</div>
          </div>
          <div class="bowel-right">
            <div class="bowel-elapsed" style="color:var(--cat-urine)">${urineEl}</div>
            <div class="bowel-count">오늘 ${summary.urineCount}회</div>
          </div>
        </div>
      </div>
      <div class="bowel-divider"></div>
      <div class="bowel-half">
        <div class="bowel-inner">
          <div class="bowel-left">
            <div class="bowel-label" style="color:var(--cat-stool)">대변</div>
            <div class="bowel-time">${stoolTime}</div>
          </div>
          <div class="bowel-right">
            <div class="bowel-elapsed" style="color:var(--cat-stool)">${stoolEl}</div>
            <div class="bowel-count">오늘 ${summary.stoolCount}회</div>
          </div>
        </div>
      </div>
    </div>
  </div>`;
}

function buildHygieneCard(events, now) {
  const hEvents = events.filter(e => e.category === '위생관리' && C.getFullDateTime(e))
    .sort((a, b) => C.getFullDateTime(b) - C.getFullDateTime(a));

  const find = (group) => hEvents.find(e => C.splitHygiene(e.detail).some(i => C.getHygieneGroup(i) === group));
  const fmt = (evt) => {
    if (!evt) return { time: '-', elapsed: '' };
    const dt = C.getFullDateTime(evt);
    const t = `${String(dt.getMonth()+1).padStart(2,'0')}/${String(dt.getDate()).padStart(2,'0')} ${dt.toTimeString().slice(0,5)}`;
    return { time: t, elapsed: C.formatElapsed(now - dt) };
  };

  return `<div class="card">
    <div class="card-title cat-hygiene">위생 관리</div>
    <div class="hygiene-grid">${['일반', '샤워', '머리감기', '손발톱'].map(group => {
      const { time, elapsed } = fmt(find(group));
      return `<div class="hygiene-cell">
        <span class="hygiene-label">${group}</span>
        <div><div class="hygiene-time">${time}</div><div class="hygiene-elapsed">${elapsed}</div></div>
      </div>`;
    }).join('')}</div>
  </div>`;
}

function buildBodyCard(events) {
  const body = events.filter(e => e.category === '신체측정' && C.getFullDateTime(e))
    .sort((a, b) => C.getFullDateTime(b) - C.getFullDateTime(a));
  const find = (kw) => body.find(e => e.detail && e.detail.includes(kw));
  // 신체측정 데이터는 detail에 "키 60.5cm, 몸무게 3.2kg" 형태로 저장됨
  const extract = (evt, pattern) => {
    if (!evt || !evt.detail) return '-';
    const m = evt.detail.match(pattern);
    return m ? `${fmtDate(C.getFullDateTime(evt))} ${m[1]}` : '-';
  };

  return `<div class="card">
    <div class="card-title cat-body">신체 측정</div>
    <div class="card-split">
      <div class="card-split-half">
        ${row('키', extract(find('키'), /키\s*([\d.]+cm)/))}
      </div>
      <div class="card-split-divider"></div>
      <div class="card-split-half">
        ${row('몸무게', extract(find('몸무게'), /몸무게\s*([\d.]+kg)/))}
      </div>
    </div>
  </div>`;
}

function buildHealthCard(events) {
  const last = events.filter(e => e.category === '건강관리' && C.getFullDateTime(e))
    .sort((a, b) => C.getFullDateTime(b) - C.getFullDateTime(a))[0];
  const info = last ? `${fmtDate(C.getFullDateTime(last))} ${last.detail} ${last.note}` : '-';
  return card('건강 관리', 'cat-health', [row('최근', info)]);
}

function buildEtcCard(events) {
  const last = events.filter(e => e.category === '기타' && C.getFullDateTime(e))
    .sort((a, b) => C.getFullDateTime(b) - C.getFullDateTime(a))[0];
  const info = last ? `${fmtDate(C.getFullDateTime(last))} ${last.detail} ${last.note}` : '-';
  return card('기타', 'cat-etc', [row('최근', info)]);
}

// HTML helpers
function card(title, colorClass, rows) {
  return `<div class="card"><div class="card-title ${colorClass}">${title}</div>${rows.join('')}</div>`;
}

function colorRow(label, value, colorVar) {
  return `<div class="card-row"><span class="label" style="color:var(${colorVar})">${label}</span><span class="value" style="color:var(${colorVar})">${value}</span></div>`;
}

function row(label, value) {
  return `<div class="card-row"><span class="label">${label}</span><span class="value">${value}</span></div>`;
}

function fmtDate(d) {
  if (!d) return '';
  return `${String(d.getMonth()+1).padStart(2,'0')}/${String(d.getDate()).padStart(2,'0')}`;
}
