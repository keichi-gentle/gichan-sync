// CalculationService — ported from WPF C# CalculationService.cs
import { getSetting } from './storage.js';

export function getFullDateTime(evt) {
  if (!evt.date) return null;
  if (!evt.time) return evt.date;
  const [h, m] = evt.time.split(':').map(Number);
  const dt = new Date(evt.date);
  dt.setHours(h || 0, m || 0, 0, 0);
  return dt;
}

export function isFeeding(evt) {
  return evt.category === '수유';
}

export function isSolid(evt) {
  return evt.category === '이유식';
}

export function getDailyFeedTotal(events, date) {
  const d = toDateStr(date);
  return events.filter(e => isFeeding(e) && toDateStr(e.date) === d)
    .reduce((sum, e) => sum + getTotalFeedAmount(e), 0);
}

export function getDailyFeedCount(events, date) {
  const d = toDateStr(date);
  return events.filter(e => isFeeding(e) && toDateStr(e.date) === d).length;
}

export function getDailySolidTotal(events, date) {
  const d = toDateStr(date);
  return events.filter(e => isSolid(e) && toDateStr(e.date) === d)
    .reduce((sum, e) => sum + (e.solidAmount || 0), 0);
}

export function getDailySolidCount(events, date) {
  const d = toDateStr(date);
  return events.filter(e => isSolid(e) && toDateStr(e.date) === d).length;
}

/** 조건에 맞는 가장 최근 기록 */
export function getLatest(events, filterFn) {
  let latest = null, latestTime = null;
  events.forEach(e => {
    const t = filterFn(e) ? getFullDateTime(e) : null;
    if (t && (!latestTime || t > latestTime)) { latest = e; latestTime = t; }
  });
  return latest;
}

/**
 * 분유와 이유식 기록을 끼니로 묶는다. 저장하지 않고 필요할 때 계산한다.
 * 끼니 시작부터 설정 시간(기본 90분, 0이면 묶지 않음) 이내이고, 그 끼니에 아직 없는 종류일 때만 합친다.
 * 분유끼리, 이유식끼리는 묶지 않으므로 이유식 기록이 없으면 수유 1건 = 1끼다.
 * @returns {{start: Date, events: object[]}[]} 시간순
 */
export function getMeals(events) {
  const windowMs = getSetting('mealWindowMinutes', 90) * 60000;
  const meals = [];
  let current = null;
  events.filter(e => isFeeding(e) || isSolid(e))
    .map(event => ({ event, time: getFullDateTime(event) }))
    .filter(x => x.time)
    .sort((a, b) => a.time - b.time)
    .forEach(({ event, time }) => {
      const joins = current && windowMs > 0 && time - current.start <= windowMs
        && current.events.every(e => e.category !== event.category);
      if (!joins) {
        current = { start: time, events: [] };
        meals.push(current);
      }
      current.events.push(event);
    });
  return meals;
}

export function getTotalFeedAmount(evt) {
  return (evt.formulaAmount || 0) + (evt.breastfeedAmount || 0);
}

export function getDailySummary(events, date) {
  const d = toDateStr(date);
  const dayEvents = events.filter(e => toDateStr(e.date) === d);
  const bowels = dayEvents.filter(e => e.category === '배변');
  return {
    urineCount: bowels.filter(e => e.hasUrine).length,
    stoolCount: bowels.filter(e => e.hasStool).length,
  };
}

export function getLastElapsed(events, filterFn) {
  const match = events.filter(e => filterFn(e) && getFullDateTime(e))
    .sort((a, b) => getFullDateTime(b) - getFullDateTime(a))[0];
  if (!match) return null;
  return Date.now() - getFullDateTime(match).getTime();
}

export function getLastUrineElapsed(events) {
  return getLastElapsed(events, e => e.category === '배변' && e.hasUrine);
}

export function getLastStoolElapsed(events) {
  return getLastElapsed(events, e => e.category === '배변' && e.hasStool);
}

/** 다음 식사 예상 (고정 식사텀 기준). 전광판과 현황에서 함께 쓴다. */
export function getNextMeal(lastMeal, now) {
  if (!lastMeal) return null;
  const intervalMs = getSetting('fixedFeedingInterval', 10800) * 1000;
  const time = new Date(lastMeal.start.getTime() + intervalMs);
  const remainMs = time - now;
  const h = Math.floor(Math.abs(remainMs) / 3600000);
  const m = Math.floor((Math.abs(remainMs) % 3600000) / 60000);
  return {
    time,
    remainText: remainMs > 0 ? `${h}시간 ${m}분 남음` : `초과 ${h}시간${m}분`,
    isUrgent: remainMs <= 1800000,
    progress: Math.min(100, Math.max(0, ((now - lastMeal.start) / intervalMs) * 100)),
  };
}

/** 평균 식사텀 (끼니 시작 시각 사이의 간격 평균) */
export function getAvgFeedingInterval(events, recentCount = 10) {
  const meals = getMeals(events);
  if (meals.length < 2) return null;
  // recentCount가 null이면 전체 데이터 사용 (리포트 기간별 평균용)
  const target = recentCount ? meals.slice(-(recentCount + 1)) : meals;
  return (target[target.length - 1].start - target[0].start) / (target.length - 1);
}

export function formatElapsed(ms) {
  if (ms == null) return '-';
  const totalMin = Math.floor(ms / 60000);
  const hours = Math.floor(totalMin / 60);
  const mins = totalMin % 60;
  if (hours >= 24) {
    const days = Math.floor(hours / 24);
    const h = hours % 24;
    return `${days}일 ${h}시간`;
  }
  return `${hours}시간 ${mins}분`;
}

export function formatInterval(ms) {
  if (ms == null) return '-';
  const totalMin = Math.floor(ms / 60000);
  const h = Math.floor(totalMin / 60);
  const m = totalMin % 60;
  return `${h}:${String(m).padStart(2, '0')}`;
}

export function getCategoryClass(evt) {
  if (evt.category === '배변') {
    if (evt.hasUrine && !evt.hasStool) return 'cat-urine';
    if (evt.hasStool && !evt.hasUrine) return 'cat-stool';
    return 'cat-bowel';
  }
  const map = { '수유': 'cat-feed', '이유식': 'cat-solid', '위생관리': 'cat-hygiene', '신체측정': 'cat-body', '건강관리': 'cat-health', '기타': 'cat-etc' };
  return map[evt.category] || 'cat-etc';
}

export function getCategoryColor(category) {
  const s = getComputedStyle(document.documentElement);
  const map = { '수유': '--cat-feed', '이유식': '--cat-solid', '배변': '--cat-bowel', '위생관리': '--cat-hygiene', '신체측정': '--cat-body', '건강관리': '--cat-health', '기타': '--cat-etc' };
  return s.getPropertyValue(map[category] || '--cat-etc').trim();
}

/**
 * 식사텀 일괄 계산: 끼니의 첫 기록에 직전 끼니와의 간격을 넣고,
 * 이어서 먹은 기록과 최초 끼니는 비운다(null). UI 정렬과 무관하게 항상 시간순 기준.
 */
export function calculateFeedingIntervals(events) {
  let prev = null;
  getMeals(events).forEach(meal => {
    meal.events.forEach(e => { e.feedingInterval = null; e._feedingIntervalMs = null; });
    if (prev) {
      const ms = meal.start - prev.start;
      const h = Math.floor(ms / 3600000);
      const m = Math.floor((ms % 3600000) / 60000);
      meal.events[0]._feedingIntervalMs = ms;
      meal.events[0].feedingInterval = `${h}시간 ${m}분`;
    }
    prev = meal;
  });
}

/**
 * 위생 항목은 일반/샤워/머리감기/손발톱 4개로 통합했다.
 * 과거에 적은 세안, 눈꼽청소 등은 원문을 그대로 두고 화면에서만 '일반'으로 묶는다.
 */
export function splitHygiene(detail) {
  return String(detail || '').split(',').map(s => s.trim()).filter(Boolean);
}

export function getHygieneGroup(item) {
  if (/샤워|목욕/.test(item)) return '샤워';
  if (item.includes('머리감기')) return '머리감기';
  if (/손톱|발톱/.test(item)) return '손발톱';
  return '일반';
}

export function formatHygiene(detail) {
  return [...new Set(splitHygiene(detail).map(getHygieneGroup))].join(', ');
}

/**
 * 로컬(KST) 기준 YYYY-MM-DD 문자열.
 * Date.toISOString()은 UTC라 KST 새벽 데이터가 어제로 분류되는 버그를 유발하므로,
 * 모든 일자 그룹화/비교는 반드시 이 함수를 사용한다.
 */
export function toDateStr(d) {
  if (!d) return '';
  if (d instanceof Date) {
    const y = d.getFullYear();
    const m = String(d.getMonth() + 1).padStart(2, '0');
    const day = String(d.getDate()).padStart(2, '0');
    return `${y}-${m}-${day}`;
  }
  return String(d).slice(0, 10);
}
