import * as C from './calc.js';
import { getSetting, setSetting } from './storage.js';

let timerInterval = null;
let cachedEvents = [];
let syncOnline = false;
let lastSyncTime = null;
let built = false; // DOM 구조 생성 여부
let expanded = false;

export function setSyncStatus(online, time = null) {
  syncOnline = online;
  if (time) lastSyncTime = time;
}

export function initScoreboard(events, container) {
  cachedEvents = events;
  expanded = getSetting('scoreboardExpanded', false);
  built = false;
  if (timerInterval) clearInterval(timerInterval);
  render(container);
  timerInterval = setInterval(() => render(container), 1000);

  container.addEventListener('click', () => {
    expanded = !expanded;
    setSetting('scoreboardExpanded', expanded);
    const sb = container.querySelector('.scoreboard');
    if (sb) sb.className = expanded ? 'scoreboard sb-expanded' : 'scoreboard';
  });
}

export function updateScoreboardEvents(events) {
  cachedEvents = events;
}

export function stopScoreboard() {
  if (timerInterval) { clearInterval(timerInterval); timerInterval = null; }
}

// 최초 1회 HTML 구조 생성
function buildHTML(container) {
  container.innerHTML = `
    <div class="scoreboard${expanded ? ' sb-expanded' : ''}">
      <div class="sb-clock">
        <div class="sb-time" id="sb-time"></div>
        <div class="sb-date" id="sb-date"></div>
      </div>

      <div class="sb-sections">
        <div class="sb-section">
          <div class="sb-label">최근 식사 <span class="sb-tag" id="sb-meal-tag"></span></div>
          <div class="sb-value" id="sb-meal-time"></div>
          <div class="sb-sub" id="sb-meal-elapsed"></div>
        </div>

        <div class="sb-divider"></div>

        <div class="sb-section">
          <div class="sb-label">다음 식사</div>
          <div class="sb-value" id="sb-next-time"></div>
          <div class="sb-sub" id="sb-next-remain"></div>
          <div class="sb-progress"><div class="sb-progress-fill" id="sb-progress"></div></div>
        </div>

        <div class="sb-divider"></div>

        <div class="sb-section">
          <div class="sb-label">평균 식사텀</div>
          <div class="sb-value" id="sb-avg-interval"></div>
          <div class="sb-sub">최근 10회</div>
        </div>
      </div>

      <div class="sb-bowel sb-food">
        <div class="sb-bowel-half">
          <div class="sb-bowel-col">
            <div class="sb-label" style="color:var(--cat-feed)">분유</div>
            <div class="sb-value" id="sb-milk-time"></div>
          </div>
          <div class="sb-bowel-col">
            <div class="sb-sub" style="color:var(--cat-feed)" id="sb-milk-elapsed"></div>
            <div class="sb-sub" id="sb-milk-today"></div>
          </div>
        </div>
        <div class="sb-bowel-divider"></div>
        <div class="sb-bowel-half">
          <div class="sb-bowel-col">
            <div class="sb-label" style="color:var(--cat-solid)">이유식</div>
            <div class="sb-value" id="sb-solid-time"></div>
          </div>
          <div class="sb-bowel-col">
            <div class="sb-sub" style="color:var(--cat-solid)" id="sb-solid-elapsed"></div>
            <div class="sb-sub" id="sb-solid-today"></div>
          </div>
        </div>
      </div>

      <div class="sb-bowel">
        <div class="sb-bowel-half">
          <div class="sb-bowel-col">
            <div class="sb-label" style="color:var(--cat-urine)">소변</div>
            <div class="sb-value" id="sb-urine-time"></div>
          </div>
          <div class="sb-bowel-col">
            <div class="sb-sub" style="color:var(--cat-urine)" id="sb-urine-elapsed"></div>
            <div class="sb-sub" id="sb-urine-count"></div>
          </div>
        </div>
        <div class="sb-bowel-divider"></div>
        <div class="sb-bowel-half">
          <div class="sb-bowel-col">
            <div class="sb-label" style="color:var(--cat-stool)">대변</div>
            <div class="sb-value" id="sb-stool-time"></div>
          </div>
          <div class="sb-bowel-col">
            <div class="sb-sub" style="color:var(--cat-stool)" id="sb-stool-elapsed"></div>
            <div class="sb-sub" id="sb-stool-count"></div>
          </div>
        </div>
      </div>
    </div>`;
  built = true;
}

// 매초 텍스트만 갱신 (DOM 유지 → CSS 애니메이션 지속)
function render(container) {
  if (!built) buildHTML(container);

  const events = cachedEvents;
  const now = new Date();

  // Time / Date / Day
  const timeStr = now.toTimeString().slice(0, 8).replace(/:/g, ' : ');
  const dateStr = `${now.getFullYear()}/${String(now.getMonth()+1).padStart(2,'0')}/${String(now.getDate()).padStart(2,'0')}`;
  const dayNames = ['일','월','화','수','목','금','토'];
  const dayOfWeek = dayNames[now.getDay()];

  let dayNumberStr = '';
  const birthDateStr = getSetting('babyBirthDate');
  if (birthDateStr) {
    const birth = new Date(birthDateStr);
    if (!isNaN(birth)) {
      const dayNum = Math.floor((now - birth) / 86400000) + 1;
      dayNumberStr = ` · ${dayNum}일차`;
    }
  }

  document.getElementById('sb-time').textContent = timeStr;

  const dateEl = document.getElementById('sb-date');
  const syncLampClass = syncOnline ? 'online' : 'offline';
  const syncText = syncOnline ? 'On-Line' : 'Off-Line';
  dateEl.innerHTML = `${dateStr} (${dayOfWeek})${dayNumberStr} <span class="sb-sync-lamp ${syncLampClass}"></span><span class="sb-sync-status ${syncLampClass}">${syncText}</span>${lastSyncTime ? ` <span class="sb-sync-time">${lastSyncTime}</span>` : ''}`;

  // 식사: 분유든 이유식이든 가장 최근 끼니의 시작 시각이 기준
  const lastMeal = C.getMeals(events).pop();
  const nextMeal = C.getNextMeal(lastMeal, now);

  document.getElementById('sb-meal-tag').innerHTML = lastMeal ? [
    lastMeal.events.some(C.isFeeding) ? '<span class="cat-feed">분유</span>' : '',
    lastMeal.events.some(C.isSolid) ? '<span class="cat-solid">이유</span>' : '',
  ].filter(Boolean).join('+') : '';
  document.getElementById('sb-meal-time').textContent = lastMeal ? formatTime(lastMeal.start) : '-';
  const mealElapsedEl = document.getElementById('sb-meal-elapsed');
  mealElapsedEl.textContent = lastMeal ? formatShortElapsed(now - lastMeal.start) : '-';
  mealElapsedEl.style.color = nextMeal?.isUrgent ? 'var(--cat-health)' : '';

  // DOM 유지하며 텍스트만 갱신 (blink 애니메이션 보존)
  document.getElementById('sb-next-time').textContent = nextMeal ? formatTime(nextMeal.time) : '-';
  const nextRemainEl = document.getElementById('sb-next-remain');
  nextRemainEl.textContent = nextMeal?.remainText || '';
  nextRemainEl.className = nextMeal?.isUrgent ? 'sb-sub sb-urgent' : 'sb-sub';
  document.getElementById('sb-progress').style.width = (nextMeal?.progress || 0) + '%';

  document.getElementById('sb-avg-interval').textContent = C.formatInterval(C.getAvgFeedingInterval(events, 10));

  // 분유 / 이유식
  renderFood('milk', C.getLatest(events, C.isFeeding), now,
    `${C.getDailyFeedTotal(events, now)}ml / ${C.getDailyFeedCount(events, now)}회`);
  renderFood('solid', C.getLatest(events, C.isSolid), now,
    `${C.getDailySolidTotal(events, now)}g / ${C.getDailySolidCount(events, now)}회`);

  // Bowel
  const summary = C.getDailySummary(events, now);
  const urineMs = C.getLastUrineElapsed(events);
  const stoolMs = C.getLastStoolElapsed(events);

  const lastUrine = events.filter(e => e.category === '배변' && e.hasUrine && C.getFullDateTime(e))
    .sort((a, b) => C.getFullDateTime(b) - C.getFullDateTime(a))[0];
  const lastStool = events.filter(e => e.category === '배변' && e.hasStool && C.getFullDateTime(e))
    .sort((a, b) => C.getFullDateTime(b) - C.getFullDateTime(a))[0];

  document.getElementById('sb-urine-time').textContent = lastUrine ? C.getFullDateTime(lastUrine).toTimeString().slice(0,5) : '-';
  document.getElementById('sb-urine-elapsed').textContent = formatShortElapsed(urineMs);
  document.getElementById('sb-urine-count').textContent = `오늘 ${summary.urineCount}회`;

  document.getElementById('sb-stool-time').textContent = lastStool ? C.getFullDateTime(lastStool).toTimeString().slice(0,5) : '-';
  document.getElementById('sb-stool-elapsed').textContent = formatShortElapsed(stoolMs);
  document.getElementById('sb-stool-count').textContent = `오늘 ${summary.stoolCount}회`;
}

function renderFood(key, evt, now, todayText) {
  const time = evt ? C.getFullDateTime(evt) : null;
  document.getElementById(`sb-${key}-time`).textContent = time ? formatTime(time) : '-';
  document.getElementById(`sb-${key}-elapsed`).textContent = time ? formatShortElapsed(now - time) : '-';
  document.getElementById(`sb-${key}-today`).textContent = todayText;
}

function formatTime(d) {
  return d.toTimeString().slice(0, 5);
}

function formatShortElapsed(ms) {
  if (ms == null) return '-';
  const totalMin = Math.floor(ms / 60000);
  const h = Math.floor(totalMin / 60);
  const m = totalMin % 60;
  return `${h}시간 ${m}분`;
}
