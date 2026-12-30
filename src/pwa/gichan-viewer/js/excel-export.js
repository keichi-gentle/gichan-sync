// BabyEvent[] → Excel 파일 (excel-parser.js와 같은 열 순서, WPF의 DB 파일과 호환)
import { getFullDateTime, formatInterval } from './calc.js';
import { formatAllergenText } from './allergy.js';

const HEADERS = ['일차', '날짜', '시간', '구분', '세부내용', '양(ml)', '비고', '수유텀', '다음예상', '일일수유량',
  '분유제품', '분유량(ml)', '모유수유량(ml)', '수유횟수', '소변여부', '대변여부', '직후인지',
  '이유식량(g)', '이유식횟수', '알러지', 'ID']; // ID: 다시 가져와 올릴 때 같은 기록으로 덮어쓰기 위한 값
const WIDTHS = [6, 12, 7, 8, 26, 9, 34, 8, 8, 10, 16, 10, 13, 8, 8, 8, 8, 10, 10, 24, 38];
const EXCEL_CATEGORY = { '위생관리': '위생', '신체측정': '신체', '건강관리': '건강' };

export function buildWorkbook(events) {
  const bool = v => v == null ? null : v ? 'TRUE' : 'FALSE';
  const rows = [...events]
    .sort((a, b) => getFullDateTime(a) - getFullDateTime(b))
    .map(e => [
      e.dayNumber ?? null, excelDate(e.date), e.time, EXCEL_CATEGORY[e.category] || e.category, e.detail, e.amount, e.note,
      e._feedingIntervalMs != null ? formatInterval(e._feedingIntervalMs) : null, e.nextExpected, e.dailyFeedTotal,
      e.formulaProduct, e.formulaAmount, e.breastfeedAmount, e.feedingCount,
      bool(e.hasUrine), bool(e.hasStool), bool(e.immediateNotice),
      e.solidAmount, e.solidCount, formatAllergenText(e.allergens), e.id,
    ]);
  const ws = XLSX.utils.aoa_to_sheet([HEADERS, ...rows]);
  ws['!cols'] = WIDTHS.map(wch => ({ wch }));
  const wb = XLSX.utils.book_new();
  XLSX.utils.book_append_sheet(wb, ws, 'Sheet1');
  return wb;
}

/** 파일로 저장하고 파일 이름을 돌려준다 */
export function exportExcelFile(events, babyName) {
  const now = new Date();
  const p2 = n => String(n).padStart(2, '0');
  const stamp = `${now.getFullYear()}${p2(now.getMonth() + 1)}${p2(now.getDate())}_${p2(now.getHours())}${p2(now.getMinutes())}`;
  const name = (babyName || '').replace(/[\\/:*?"<>|]/g, '').trim();
  const fileName = `${name ? name + '_' : ''}이벤트일지_${stamp}.xlsx`;
  XLSX.writeFile(buildWorkbook(events), fileName, { compression: true });
  return fileName;
}

// 시간대에 따라 하루 밀리지 않도록 날짜를 Excel 일련번호로 직접 바꾼다
function excelDate(d) {
  return { t: 'n', v: Date.UTC(d.getFullYear(), d.getMonth(), d.getDate()) / 86400000 + 25569, z: 'yyyy-mm-dd' };
}
