// Event Entry — write new events to Firestore
import { getCurrentUser } from './firebase-auth.js';
import { getSetting } from './storage.js';
import { getRolesData } from './roles.js';
import { getFullDateTime, isSolid, splitHygiene, getHygieneGroup } from './calc.js';
import { ALLERGY_STATUS, buildAllergySummary, cleanAllergenName, escapeHtml } from './allergy.js';
import { bindHoldButton } from './stepper.js';

const CATEGORIES = ['수유', '이유식', '배변', '위생관리', '신체측정', '건강관리', '기타'];
const HYGIENE_TYPES = ['일반', '샤워', '머리감기', '손발톱정리'];
const MAX_ALLERGEN_SUGGESTIONS = 12;

let selectedCategory = '수유';
let editingEvent = null; // for edit mode
let allergenRows = [];   // 이유식 입력 중인 알러지 항목 [{ name, status }]
let knownAllergens = []; // 전에 쓴 음식 (많이 쓴 순)

//2026-08-31 KJY [DUP-GUARD]: 더블클릭/연타로 같은 기록이 여러 번 저장되는 문제 방지
const DUP_WINDOW_MS = 2 * 60 * 1000; // 동일 카테고리 근접 중복 판정 구간 (2분)
//2026-09-01 KJY [OFFLINE-ACK]: Firestore 서버 확인 대기 상한. 초과 시 대기 안내 후 잠금 해제
const SAVE_ACK_TIMEOUT_MS = 5000;
let isSaving = false;      // 저장 진행 중 재진입 차단
let lastSavedMark = null;  // 직전 저장분 { category, timeMs } — 실시간 리스너 반영 지연 대비

export function renderEntry(container, editEvent = null, events = []) {
  editingEvent = editEvent;
  allergenRows = (editEvent?.allergens || []).map(a => ({ ...a }));
  knownAllergens = buildAllergySummary(events).sort((a, b) => b.count - a.count);
  const user = getCurrentUser();
  if (!user) {
    container.innerHTML = '<div class="empty-state">Google 로그인 후 사용 가능합니다.</div>';
    return;
  }

  const now = new Date();
  const dateVal = editEvent?.date ? toISODate(editEvent.date) : toISODate(now);
  const hourVal = editEvent?.time ? parseInt(editEvent.time.split(':')[0]) : now.getHours();
  const minVal = editEvent?.time ? parseInt(editEvent.time.split(':')[1]) : now.getMinutes();
  selectedCategory = editEvent?.category || '수유';

  container.innerHTML = `
    <div class="card">
      <div class="card-title cat-feed">${editEvent ? '기록 수정' : '기록 입력'}</div>

      <div class="entry-row">
        <label>날짜</label>
        <input type="date" id="e-date" value="${dateVal}">
      </div>
      <div class="entry-row">
        <label>시간</label>
        <div class="time-pick">
          <select id="e-hour">${range(24).map(h => `<option value="${h}" ${h===hourVal?'selected':''}>${String(h).padStart(2,'0')}</option>`).join('')}</select>
          <span>:</span>
          <select id="e-min">${range(60).map(m => `<option value="${m}" ${m===minVal?'selected':''}>${String(m).padStart(2,'0')}</option>`).join('')}</select>
        </div>
      </div>

      <div class="category-filters" id="e-cats">
        ${CATEGORIES.map(c => `<button class="cat-chip${c===selectedCategory?' active':''}" data-cat="${c}">${catShort(c)}</button>`).join('')}
      </div>

      <div id="e-fields"></div>

      <div class="entry-row">
        <label>메모</label>
        <input type="text" id="e-memo" value="${escapeHtml(editEvent?.note)}" placeholder="비고">
      </div>

      <button class="import-btn" id="e-save">${editEvent ? '수정 완료' : '저장'}</button>
      <div id="e-status" style="text-align:center;margin-top:8px;font-weight:600;"></div>
    </div>`;

  renderCategoryFields();
  bindEntryEvents(container);
}

function renderCategoryFields() {
  const el = document.getElementById('e-fields');
  if (!el) return;

  const products = getSetting('formulaProducts') || ['트루맘 클래식'];
  const defProduct = getSetting('defaultFormulaProduct') || products[0];
  const defFormula = getSetting('defaultFormulaAmount') || 100;
  const defBreast = getSetting('defaultBreastfeedAmount') || 20;

  switch (selectedCategory) {
    case '수유': {
      const formulaVal = editingEvent?.formulaAmount || defFormula;
      const breastVal = editingEvent?.breastfeedAmount || defBreast;
      const feedCountVal = editingEvent?.feedingCount || 1;
      const showBreastSetting = getSetting('showBreastfeed', false);
      // 숨김 설정이어도 수정 모드에서 기존 모유 데이터가 있으면 표시 (데이터 보호)
      const showBreast = showBreastSetting || (editingEvent?.breastfeedAmount > 0);
      // 버그2: 신규 입력은 분유 기본 체크, 수정 모드는 원래 분유량 유무에 따름
      const formulaChecked = !editingEvent || (editingEvent.formulaAmount > 0);
      // 수정 모드 + 모유량 있음 → 모유 체크 (화면 표시 될 때만 의미 있음)
      const breastChecked = editingEvent?.breastfeedAmount > 0;
      el.innerHTML = `
        <div class="entry-section">
          <div class="entry-row"><label>분유</label>
            <div class="toggle-row">
              <input type="checkbox" id="e-formula-on" ${formulaChecked ? 'checked' : ''}>
              <select id="e-formula-product">${products.map(p => `<option${p===defProduct?' selected':''}>${p}</option>`).join('')}</select>
              <div class="stepper">
                <button type="button" class="step-btn" data-target="e-formula-amt" data-step="-5">−</button>
                <span id="e-formula-display">${formulaVal}</span>
                <button type="button" class="step-btn" data-target="e-formula-amt" data-step="5">+</button>
              </div>
              <input type="hidden" id="e-formula-amt" value="${formulaVal}"> ml
            </div>
          </div>
          ${showBreast ? `<div class="entry-row"><label>모유</label>
            <div class="toggle-row">
              <input type="checkbox" id="e-breast-on" ${breastChecked ? 'checked' : ''}>
              <div class="stepper">
                <button type="button" class="step-btn" data-target="e-breast-amt" data-step="-5">−</button>
                <span id="e-breast-display">${breastVal}</span>
                <button type="button" class="step-btn" data-target="e-breast-amt" data-step="5">+</button>
              </div>
              <input type="hidden" id="e-breast-amt" value="${breastVal}"> ml
            </div>
          </div>` : '<input type="hidden" id="e-breast-on"><input type="hidden" id="e-breast-amt" value="0">'}
          <div class="entry-row"><label>분할 횟수</label>
            <div class="stepper">
              <button type="button" class="step-btn" data-target="e-feedcount" data-step="-1">−</button>
              <span id="e-feedcount-display">${feedCountVal}회</span>
              <button type="button" class="step-btn" data-target="e-feedcount" data-step="1">+</button>
            </div>
            <input type="hidden" id="e-feedcount" value="${feedCountVal}">
          </div>
        </div>`;
      bindSteppers(el);
      if (editingEvent?.formulaProduct) {
        document.getElementById('e-formula-product').value = editingEvent.formulaProduct;
      }
      break;
    }

    case '이유식': {
      const solidVal = editingEvent?.solidAmount || getSetting('defaultSolidAmount', 130);
      const solidCountVal = editingEvent?.solidCount || 1;
      el.innerHTML = `
        <div class="entry-section solid-section">
          <div class="entry-row"><label>이유식</label>
            <div class="toggle-row">
              <div class="stepper">
                <button type="button" class="step-btn" data-target="e-solid-amt" data-step="-5">−</button>
                <span id="e-solid-display">${solidVal}</span>
                <button type="button" class="step-btn" data-target="e-solid-amt" data-step="5">+</button>
              </div>
              <input type="hidden" id="e-solid-amt" value="${solidVal}"> g
            </div>
          </div>
          <div class="entry-row"><label>횟수</label>
            <div class="stepper">
              <button type="button" class="step-btn" data-target="e-solidcount" data-step="-1">−</button>
              <span id="e-solidcount-display">${solidCountVal}회</span>
              <button type="button" class="step-btn" data-target="e-solidcount" data-step="1">+</button>
            </div>
            <input type="hidden" id="e-solidcount" value="${solidCountVal}">
          </div>
          <div id="e-allergens"></div>
        </div>`;
      bindSteppers(el);
      renderAllergenEditor();
      bindAllergenEditor();
      break;
    }

    case '배변':
      el.innerHTML = `
        <div class="entry-section">
          <div class="toggle-row">
            <button class="cat-chip active" id="e-urine" data-on="true">소변</button>
            <button class="cat-chip" id="e-stool" data-on="false">대변</button>
            <button class="cat-chip" id="e-immediate" data-on="false">직후</button>
          </div>
        </div>`;
      if (editingEvent) {
        if (editingEvent.hasUrine) setToggle('e-urine', true);
        if (editingEvent.hasStool) setToggle('e-stool', true);
        if (editingEvent.immediateNotice) setToggle('e-immediate', true);
      }
      document.querySelectorAll('#e-fields .cat-chip').forEach(btn => {
        btn.addEventListener('click', () => {
          const on = btn.dataset.on === 'true';
          btn.dataset.on = (!on).toString();
          btn.classList.toggle('active', !on);
        });
      });
      break;

    case '위생관리':
      el.innerHTML = `
        <div class="entry-section">
          <div class="toggle-row" style="flex-wrap:wrap;gap:6px;">
            ${HYGIENE_TYPES.map(h => `<button class="cat-chip" data-hygiene="${h}">${h.replace('정리','')}</button>`).join('')}
          </div>
        </div>`;
      document.querySelectorAll('#e-fields [data-hygiene]').forEach(btn => {
        btn.addEventListener('click', () => btn.classList.toggle('active'));
      });
      // 수정 모드: detail에서 위생 항목 복원
      if (editingEvent && editingEvent.detail) {
        const groups = splitHygiene(editingEvent.detail).map(getHygieneGroup);
        document.querySelectorAll('#e-fields [data-hygiene]').forEach(btn => {
          if (groups.includes(getHygieneGroup(btn.dataset.hygiene))) btn.classList.add('active');
        });
      }
      break;

    case '신체측정':
      el.innerHTML = `
        <div class="entry-section">
          <div class="entry-row"><label>키 (cm)</label><input type="number" id="e-height" step="0.1" placeholder="0.0" style="width:80px"></div>
          <div class="entry-row"><label>몸무게 (kg)</label><input type="number" id="e-weight" step="0.01" placeholder="0.00" style="width:80px"></div>
        </div>`;
      // 수정 모드: detail에서 수치 파싱 복원
      if (editingEvent && editingEvent.detail) {
        const hm = editingEvent.detail.match(/키\s*([\d.]+)/);
        const wm = editingEvent.detail.match(/몸무게\s*([\d.]+)/);
        if (hm) document.getElementById('e-height').value = hm[1];
        if (wm) document.getElementById('e-weight').value = wm[1];
      }
      break;

    case '건강관리':
      el.innerHTML = `
        <div class="entry-section">
          <div class="entry-row"><label>내용</label><input type="text" id="e-health" placeholder="증상/처치" style="flex:1"
            value="${escapeHtml(editingEvent?.detail)}"></div>
        </div>`;
      break;

    case '기타':
      el.innerHTML = `
        <div class="entry-section">
          <div class="entry-row"><label>내용</label><input type="text" id="e-etc" placeholder="내용" style="flex:1"
            value="${escapeHtml(editingEvent?.detail)}"></div>
        </div>`;
      break;
  }
}

// ± 버튼 (누르고 있으면 계속 변경)
const STEP_LIMITS = {
  'e-formula-amt': [0, 300], 'e-breast-amt': [0, 100], 'e-feedcount': [1, 5],
  'e-solid-amt': [5, 500], 'e-solidcount': [1, 5],
};

function bindSteppers(el) {
  el.querySelectorAll('.step-btn').forEach(btn => bindHoldButton(btn, () => {
    const targetId = btn.dataset.target;
    const step = parseInt(btn.dataset.step);
    const input = document.getElementById(targetId);
    const [min, max] = STEP_LIMITS[targetId];
    // 단위의 배수로 맞춘다 (예: 과거 기록 8g에서 + → 10g)
    const units = parseInt(input.value) / Math.abs(step);
    const next = (step > 0 ? Math.floor(units) + 1 : Math.ceil(units) - 1) * Math.abs(step);
    const newVal = Math.max(min, Math.min(max, next));
    input.value = newVal;
    const isCount = targetId.endsWith('count');
    const displayEl = document.getElementById(isCount ? `${targetId}-display` : targetId.replace('-amt', '-display'));
    if (displayEl) displayEl.textContent = isCount ? `${newVal}회` : newVal;
  }));
}

// ── 알러지 항목 입력 ──
function renderAllergenEditor() {
  const el = document.getElementById('e-allergens');
  if (!el) return;
  const used = allergenRows.map(r => cleanAllergenName(r.name));
  const suggestions = knownAllergens.filter(a => !used.includes(a.name));

  el.innerHTML = `
    <div class="alg-head"><span>알러지 항목</span><span class="alg-hint">없으면 비워 두세요</span></div>
    ${allergenRows.map((r, i) => `<div class="alg-row">
      <input type="text" value="${escapeHtml(r.name)}" data-idx="${i}" placeholder="음식명 직접 입력" list="e-alg-names" autocomplete="off">
      <div class="seg3">${Object.entries(ALLERGY_STATUS).map(([key, s]) =>
        `<button type="button" data-idx="${i}" data-status="${key}" class="${r.status === key ? 'on' : ''}">${s.text}</button>`).join('')}</div>
      <button type="button" class="alg-del" data-idx="${i}" aria-label="항목 삭제">✕</button>
    </div>`).join('')}
    <button type="button" class="alg-add">+ 항목 추가</button>
    ${suggestions.length ? `<div class="alg-suggest">전에 쓴 이름 ${suggestions.slice(0, MAX_ALLERGEN_SUGGESTIONS).map(a =>
      `<button type="button" data-name="${escapeHtml(a.name)}">${escapeHtml(a.name)}</button>`).join('')}</div>` : ''}
    <datalist id="e-alg-names">${suggestions.map(a => `<option value="${escapeHtml(a.name)}">`).join('')}</datalist>`;
}

function bindAllergenEditor() {
  const el = document.getElementById('e-allergens');
  el.addEventListener('input', e => {
    if (e.target.matches('.alg-row input')) allergenRows[e.target.dataset.idx].name = e.target.value;
  });
  el.addEventListener('click', e => {
    const btn = e.target.closest('button');
    if (!btn) return;
    const isNew = btn.matches('.alg-add');
    if (isNew) allergenRows.push({ name: '', status: 'wait' });
    else if (btn.matches('.alg-del')) allergenRows.splice(btn.dataset.idx, 1);
    else if (btn.dataset.status) allergenRows[btn.dataset.idx].status = btn.dataset.status;
    else if (btn.dataset.name) {
      const known = knownAllergens.find(a => a.name === btn.dataset.name);
      allergenRows.push({ name: known.name, status: known.status });
    }
    renderAllergenEditor();
    if (isNew) [...el.querySelectorAll('.alg-row input')].pop().focus();
  });
}

function bindEntryEvents(container) {
  // Category selection
  container.querySelector('#e-cats').addEventListener('click', e => {
    const btn = e.target.closest('.cat-chip');
    if (!btn) return;
    selectedCategory = btn.dataset.cat;
    container.querySelectorAll('#e-cats .cat-chip').forEach(b => b.classList.remove('active'));
    btn.classList.add('active');
    renderCategoryFields();
  });

  // Save
  container.querySelector('#e-save').addEventListener('click', () => saveEvent(container));
}

async function saveEvent(container) {
  const status = container.querySelector('#e-status');
  const saveBtn = container.querySelector('#e-save');
  const user = getCurrentUser();
  if (!user) { status.textContent = '로그인이 필요합니다.'; return; }

  //2026-08-31 KJY [DUP-GUARD]: 연타 차단. await 이전에 동기적으로 잠가야
  //                            두 번째 클릭 핸들러가 가드를 통과하지 못한다
  if (isSaving) return;
  isSaving = true;
  if (saveBtn) saveBtn.disabled = true;

  const evt = buildEvent();

  try {
    //2026-08-31 KJY [DUP-GUARD]: 신규 입력만 검사 (수정은 기존 docId 재사용이라 중복 생성 안 됨)
    if (!editingEvent) {
      const dup = await findNearDuplicate(evt.category, evt.fullDate);
      if (dup) {
        const mins = Math.floor(Math.abs(evt.fullDate - dup) / 60000);
        const dupTime = `${String(dup.getHours()).padStart(2,'0')}:${String(dup.getMinutes()).padStart(2,'0')}`;
        const gap = mins === 0 ? '1분 이내' : `${mins}분 차이`;
        if (!confirm(`'${evt.category}' 기록이 ${dupTime} 에 이미 있습니다 (${gap}).\n중복 저장일 수 있습니다. 그래도 저장하시겠습니까?`)) {
          status.textContent = '중복으로 판단되어 저장하지 않았습니다.';
          status.style.color = 'var(--cat-bowel)';
          return;
        }
      }
    }

    status.textContent = '저장 중...';
    status.style.color = 'var(--cat-feed)';

    const { doc, setDoc, collection, Timestamp, deleteField } = await import('https://www.gstatic.com/firebasejs/10.12.0/firebase-firestore.js');
    const db = window.__firebase.db;
    const docId = editingEvent?.id || crypto.randomUUID();
    const dataUid = getRolesData()?.dataUid || user.uid;
    const docRef = doc(db, 'users', dataUid, 'events', docId);

    const data = {
      id: docId,
      date: Timestamp.fromDate(evt.fullDate),
      time: evt.time,
      category: evt.category,
      detail: evt.detail,
      amount: evt.amount,
      note: evt.note,
      source: 'pwa',
      updatedAt: Timestamp.now(),
    };

    if (!editingEvent) data.createdAt = Timestamp.now();
    data.dayNumber = evt.dayNumber ?? null;

    // 카테고리별 필드 정의
    const feedFields = ['formulaProduct','formulaAmount','breastfeedAmount','feedingCount','dailyFeedTotal'];
    const bowelFields = ['hasUrine','hasStool','immediateNotice'];
    const solidFields = ['solidAmount','solidCount','allergens'];

    // 수유 필드: 카테고리=수유면 값 반영, 아니면 Firestore에서 삭제
    if (evt.category === '수유') {
      feedFields.forEach(f => { data[f] = evt[f] ?? null; });
    } else {
      feedFields.forEach(f => { data[f] = deleteField(); });
    }

    // 배변 필드: 카테고리=배변이면 값 반영, 아니면 Firestore에서 삭제
    if (evt.category === '배변') {
      bowelFields.forEach(f => { data[f] = evt[f] ?? null; });
    } else {
      bowelFields.forEach(f => { data[f] = deleteField(); });
    }

    // 이유식 필드: 다른 카테고리로 바꾼 경우에만 삭제.
    // 수유 등 다른 기록에 붙어 있는 알러지는 화면에 보이지 않으므로 수정해도 건드리지 않는다
    if (evt.category === '이유식') {
      solidFields.forEach(f => { data[f] = evt[f] ?? null; });
    } else if (editingEvent && isSolid(editingEvent)) {
      solidFields.forEach(f => { data[f] = deleteField(); });
    }

    //2026-09-01 KJY [OFFLINE-ACK]: setDoc 은 서버 확인 시점에 resolve 되므로 오프라인이면
    //                              영원히 pending 이다. 무한정 기다리면 저장 버튼이 잠긴 채 풀리지
    //                              않으므로 서버 확인 대기에 상한을 둔다. 기록 자체는 SDK 오프라인
    //                              큐(enableIndexedDbPersistence)에 즉시 반영되어 복구 시 자동 전송된다.
    const write = (async () => {
      await setDoc(docRef, data, { merge: true });
      // meta/lastUpdated 갱신 (WPF 경량 폴링용)
      const metaRef = doc(db, 'users', dataUid, 'meta', 'lastUpdated');
      await setDoc(metaRef, { updatedAt: Timestamp.now(), source: 'pwa' }, { merge: true });
    })().then(() => ({ acked: true }), e => ({ acked: false, err: e }));

    const outcome = await Promise.race([
      write,
      new Promise(r => setTimeout(() => r({ pending: true }), SAVE_ACK_TIMEOUT_MS)),
    ]);
    if (outcome.err) throw outcome.err;

    if (outcome.pending) {
      status.textContent = '⏳ 저장 대기 중 (연결되면 자동 반영)';
      status.style.color = 'var(--cat-bowel)';
    } else {
      status.textContent = editingEvent ? '✓ 수정 완료!' : '✓ 저장 완료!';
    }

    if (!editingEvent) {
      //2026-08-31 KJY [DUP-GUARD]: 실시간 리스너가 아직 반영 안 됐어도 중복 판정되도록 직전 저장분 기억
      //                            (서버 확인 전이어도 큐에는 들어갔으므로 동일하게 기억한다)
      lastSavedMark = { category: evt.category, timeMs: evt.fullDate.getTime() };
      // Reset time to now for next entry
      const now = new Date();
      document.getElementById('e-hour').value = now.getHours();
      document.getElementById('e-min').value = now.getMinutes();
      // 알러지 항목은 비운다 (다음 이유식 기록에 그대로 다시 저장되는 것을 방지)
      allergenRows = [];
      renderAllergenEditor();
    }
  } catch (err) {
    //2026-09-01 KJY [OFFLINE-ACK]: 오프라인 기록 보존은 SDK 큐가 담당하므로 자체 IndexedDB 폴백은 제거.
    //                              (기존 폴백은 try 스코프의 data 를 참조해 동작하지 않았고, 저장되더라도
    //                               다음 동기화의 saveEvents() store.clear() 로 지워지는 구조였다)
    status.textContent = `✗ 오류: ${err.message}`;
    status.style.color = 'var(--cat-health)';
  } finally {
    //2026-08-31 KJY [DUP-GUARD]: 성공/실패 무관하게 재진입 잠금 해제
    isSaving = false;
    if (saveBtn) saveBtn.disabled = false;
  }
}

//2026-08-31 KJY [DUP-GUARD]: 동일 카테고리 기록이 DUP_WINDOW_MS 내에 있으면 그 기록 시각을 반환
async function findNearDuplicate(category, fullDate) {
  const targetMs = fullDate.getTime();
  let nearest = null;

  if (lastSavedMark && lastSavedMark.category === category
      && Math.abs(targetMs - lastSavedMark.timeMs) < DUP_WINDOW_MS) {
    nearest = new Date(lastSavedMark.timeMs);
  }

  try {
    const { getCurrentEvents } = await import('./app.js');
    for (const e of getCurrentEvents()) {
      if (e.category !== category) continue;
      const dt = getFullDateTime(e);
      if (!dt) continue;
      const diff = Math.abs(targetMs - dt.getTime());
      if (diff >= DUP_WINDOW_MS) continue;
      if (!nearest || diff < Math.abs(targetMs - nearest.getTime())) nearest = dt;
    }
  } catch { /* 이벤트 목록을 못 읽으면 직전 저장분 기준으로만 판정 */ }

  return nearest;
}

function buildEvent() {
  const date = new Date(document.getElementById('e-date').value + 'T00:00:00');
  const hour = parseInt(document.getElementById('e-hour').value);
  const min = parseInt(document.getElementById('e-min').value);
  const fullDate = new Date(date); fullDate.setHours(hour, min, 0, 0);
  const time = `${String(hour).padStart(2,'0')}:${String(min).padStart(2,'0')}`;
  const note = document.getElementById('e-memo')?.value || '';

  const base = { fullDate, time, category: selectedCategory, note, detail: '', amount: '-' };

  switch (selectedCategory) {
    case '수유': {
      const formulaOn = document.getElementById('e-formula-on')?.checked;
      const breastOn = document.getElementById('e-breast-on')?.checked;
      const formulaAmt = formulaOn ? parseInt(document.getElementById('e-formula-amt')?.value || 0) : 0;
      const breastAmt = breastOn ? parseInt(document.getElementById('e-breast-amt')?.value || 0) : 0;
      const product = document.getElementById('e-formula-product')?.value || '분유';

      if (formulaAmt > 0 && breastAmt > 0) base.detail = `${product}+모유`;
      else if (breastAmt > 0) base.detail = '모유';
      else base.detail = product;

      const totalAmt = formulaAmt + breastAmt;
      base.amount = `${totalAmt}ml`;
      base.formulaProduct = formulaOn ? product : null;
      base.formulaAmount = formulaAmt > 0 ? formulaAmt : null;
      base.breastfeedAmount = breastAmt > 0 ? breastAmt : null;
      base.feedingCount = parseInt(document.getElementById('e-feedcount')?.value || 1);
      base.dailyFeedTotal = totalAmt > 0 ? totalAmt : null;
      break;
    }
    case '이유식': {
      const names = new Set();
      base.solidAmount = parseInt(document.getElementById('e-solid-amt').value);
      base.solidCount = parseInt(document.getElementById('e-solidcount').value);
      base.allergens = allergenRows
        .map(r => ({ name: cleanAllergenName(r.name), status: r.status }))
        .filter(a => a.name && !names.has(a.name) && names.add(a.name));
      base.detail = '이유식';
      base.amount = `${base.solidAmount}g`;
      break;
    }
    case '배변': {
      const hasUrine = document.getElementById('e-urine')?.dataset.on === 'true';
      const hasStool = document.getElementById('e-stool')?.dataset.on === 'true';
      const immediate = document.getElementById('e-immediate')?.dataset.on === 'true';
      const parts = [];
      if (hasUrine) parts.push('소변');
      if (hasStool) parts.push('대변');
      base.detail = parts.join('+');
      if (immediate) base.detail += '(직후)';
      base.hasUrine = hasUrine;
      base.hasStool = hasStool;
      base.immediateNotice = immediate;
      break;
    }
    case '위생관리': {
      // 과거 기록을 수정할 때는 같은 묶음의 원문(세안, 코청소 등)을 그대로 쓴다
      const original = editingEvent?.category === '위생관리' ? splitHygiene(editingEvent.detail) : [];
      const selected = [...document.querySelectorAll('#e-fields [data-hygiene].active')].flatMap(b => {
        const kept = original.filter(i => getHygieneGroup(i) === getHygieneGroup(b.dataset.hygiene));
        return kept.length ? kept : [b.dataset.hygiene];
      });
      base.detail = selected.join(', ') || '위생관리';
      break;
    }
    case '신체측정': {
      const parts = [];
      const h = document.getElementById('e-height')?.value;
      const w = document.getElementById('e-weight')?.value;
      if (h) parts.push(`키 ${h}cm`);
      if (w) parts.push(`몸무게 ${w}kg`);
      base.detail = parts.join(', ') || '신체측정';
      break;
    }
    case '건강관리':
      base.detail = document.getElementById('e-health')?.value || '건강관리';
      break;
    case '기타':
      base.detail = document.getElementById('e-etc')?.value || '기타';
      break;
  }

  return base;
}

// ── Delete event ──
export async function deleteEvent(eventId) {
  const user = getCurrentUser();
  if (!user || !eventId) return false;
  const { doc, deleteDoc, setDoc, Timestamp } = await import('https://www.gstatic.com/firebasejs/10.12.0/firebase-firestore.js');
  const db = window.__firebase.db;
  const dataUid = getRolesData()?.dataUid || user.uid;
  await deleteDoc(doc(db, 'users', dataUid, 'events', eventId));
  // meta/lastUpdated 갱신 (WPF 경량 폴링용)
  await setDoc(doc(db, 'users', dataUid, 'meta', 'lastUpdated'), { updatedAt: Timestamp.now(), source: 'pwa' }, { merge: true });
  return true;
}

// ── 알러지 상태 변경 (리포트 목록에서 바로 통과/불가로 바꿀 때) ──
export async function saveAllergens(eventId, allergens) {
  const user = getCurrentUser();
  if (!user || !eventId) throw new Error('로그인이 필요합니다.');
  const { doc, updateDoc, setDoc, Timestamp } = await import('https://www.gstatic.com/firebasejs/10.12.0/firebase-firestore.js');
  const db = window.__firebase.db;
  const dataUid = getRolesData()?.dataUid || user.uid;
  const write = (async () => {
    await updateDoc(doc(db, 'users', dataUid, 'events', eventId), { allergens, source: 'pwa', updatedAt: Timestamp.now() });
    await setDoc(doc(db, 'users', dataUid, 'meta', 'lastUpdated'), { updatedAt: Timestamp.now(), source: 'pwa' }, { merge: true });
  })();
  // 오프라인이면 서버 확인이 오지 않으므로 기다리는 시간을 제한한다 (기록은 SDK 큐에 남아 연결되면 전송)
  await Promise.race([write, new Promise(r => setTimeout(r, SAVE_ACK_TIMEOUT_MS))]);
}

// ── Helpers ──
function range(n) { return Array.from({length: n}, (_, i) => i); }
function catShort(c) { return { '수유':'수유','이유식':'이유식','배변':'배변','위생관리':'위생','신체측정':'신체','건강관리':'건강','기타':'기타' }[c] || c; }
function toISODate(d) {
  // 로컬 시각 기준 YYYY-MM-DD (toISOString은 UTC라 KST에서는 아침에 어제 날짜가 됨)
  if (!(d instanceof Date)) return String(d).slice(0,10);
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, '0');
  const day = String(d.getDate()).padStart(2, '0');
  return `${y}-${m}-${day}`;
}
function setToggle(id, val) { const el = document.getElementById(id); if (el) { el.dataset.on = val.toString(); el.classList.toggle('active', val); } }
