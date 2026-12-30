// 알러지 항목 [{ name, status }] — status: wait(확인 중) | ok(통과) | no(불가)
import { getFullDateTime } from './calc.js';

export const ALLERGY_STATUS = {
  wait: { text: '확인 중', icon: '…' },
  ok: { text: '통과', icon: '✓' },
  no: { text: '불가', icon: '✕' },
};

/** 음식명 정리. ','와 ':'는 Excel 구분자라 공백으로 바꾼다. */
export function cleanAllergenName(name) {
  return String(name || '').replace(/[,:]/g, ' ').trim();
}

/** Firestore 배열 정리 (이름이 없거나 형식이 다른 항목 제외) */
export function normalizeAllergens(items) {
  if (!Array.isArray(items)) return [];
  return items.filter(a => a && a.name)
    .map(a => ({ name: String(a.name), status: ALLERGY_STATUS[a.status] ? a.status : 'wait' }));
}

/** Excel "소고기:통과, 쌀:확인 중" → 배열 */
export function parseAllergenText(text) {
  return String(text || '').split(',').map(part => {
    const [name, status = ''] = part.split(':').map(s => s.trim());
    return { name, status: status === '통과' ? 'ok' : status === '불가' ? 'no' : 'wait' };
  }).filter(a => a.name);
}

/** 배열 → Excel "소고기:통과, 쌀:확인 중" */
export function formatAllergenText(items) {
  return (items || []).map(a => `${cleanAllergenName(a.name)}:${ALLERGY_STATUS[a.status].text}`).join(', ') || null;
}

/**
 * 전체 기록을 음식명별로 집계.
 * 상태는 가장 최근의 통과/불가를 따르고, 통과/불가 기록이 없으면 확인 중이다.
 */
export function buildAllergySummary(events) {
  const groups = new Map();
  events.forEach(event => {
    const time = event.allergens?.length ? getFullDateTime(event) : null;
    if (!time) return;
    event.allergens.forEach(({ name, status }) => {
      if (!groups.has(name)) groups.set(name, []);
      groups.get(name).push({ event, time, status });
    });
  });

  return [...groups].map(([name, rows]) => {
    rows.sort((a, b) => b.time - a.time);
    const status = rows.find(r => r.status !== 'wait')?.status || 'wait';
    const reaction = rows.find(r => r.status === 'no');
    return {
      name,
      status,
      count: rows.length,
      lastDate: rows[0].time,
      // 지금은 통과지만 과거에 불가였던 경우 그 날짜
      pastReactionDate: status === 'ok' && reaction ? reaction.time : null,
      memo: status === 'no' ? reaction.event.note || '' : '',
      // 목록에서 바로 변경할 대상: '확인 중'으로 적은 가장 최근 기록
      waitingEvent: rows.find(r => r.status === 'wait')?.event || null,
    };
  }).sort((a, b) => a.name.localeCompare(b.name, 'ko'));
}

export function escapeHtml(s) {
  return String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}
