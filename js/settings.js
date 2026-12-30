import { parseExcelFile } from './excel-parser.js';
import { exportExcelFile } from './excel-export.js';
import { saveEvents, loadEvents, getSetting, setSetting } from './storage.js';
import { signIn, signOut, getCurrentUser } from './firebase-auth.js';
import { saveSettingsToFirestore, getDefaultSettings } from './firebase-settings.js';
import { canManageUsers, getRolesData, saveRoles } from './roles.js';
import { bindHoldButton } from './stepper.js';

let onImportCallback = null;

export function renderSettings(container, onImport, firebaseReady = false) {
  onImportCallback = onImport;

  const user = getCurrentUser();
  const authSection = firebaseReady ? buildAuthSection(user) : '<div class="import-info">Firebase 연결 중...</div>';

  // 로그인 전: 데이터 값은 모두 빈 값/기본값으로 (레이아웃은 유지)
  const lastDate = user ? getSetting('lastImportDate') : null;
  const lastCount = user ? getSetting('lastImportCount', 0) : 0;
  const pageSize = user ? getSetting('pageSize', 30) : 30;
  const babyName = user ? getSetting('babyName', '') : '';
  const babyBirthDate = user ? getSetting('babyBirthDate', '') : '';
  const fixedInterval = user ? getSetting('fixedFeedingInterval', 10800) : 10800;
  const avgFeedCount = user ? getSetting('averageFeedingCount', 10) : 10;
  const defFormula = user ? getSetting('defaultFormulaAmount', 100) : 100;
  const defBreast = user ? getSetting('defaultBreastfeedAmount', 20) : 20;
  const defSolid = user ? getSetting('defaultSolidAmount', 130) : 130;
  const mealWindow = user ? getSetting('mealWindowMinutes', 90) : 90;
  const showBreast = user ? getSetting('showBreastfeed', false) : false;
  const formulaProducts = user ? getSetting('formulaProducts', ['트루맘 클래식']) : [];
  const defProduct = user ? getSetting('defaultFormulaProduct', '트루맘 클래식') : '';
  const importInfo = lastDate
    ? `마지막 가져오기: ${new Date(lastDate).toLocaleString('ko-KR')} (${lastCount}건)`
    : '아직 가져온 파일이 없습니다.';
  const lastSync = user ? getSetting('lastSyncTime', '-') : '-';

  container.innerHTML = `
    <div class="setting-group">
      <h3>클라우드 동기화</h3>
      <div id="auth-section">${authSection}</div>
      <div class="setting-row" style="margin-top:10px;">
        <label>동기화(Firebase)</label>
        <div style="display:flex;gap:8px;align-items:center;">
          <button class="step-btn" id="sync-upload-btn" ${user ? '' : 'disabled'} style="padding:6px 14px;min-width:80px;font-size:13px;background:var(--cat-system);color:var(--white);border-radius:8px;${user ? '' : 'opacity:0.5;cursor:not-allowed;'}">올리기</button>
          <button class="step-btn" id="sync-download-btn" ${user ? '' : 'disabled'} style="padding:6px 14px;min-width:80px;font-size:13px;background:var(--cat-system);color:var(--white);border-radius:8px;${user ? '' : 'opacity:0.5;cursor:not-allowed;'}">내려받기</button>
        </div>
      </div>
      <div class="setting-row">
        <label style="font-size:13px;">최근 내려받기 시각</label>
        <span id="sync-time-display" style="font-size:13px;color:var(--text-light);font-weight:600;">${lastSync}</span>
      </div>
      <div id="sync-status" style="text-align:center;margin-top:4px;font-size:13px;font-weight:600;color:var(--cat-feed);"></div>
    </div>

    <div class="setting-group">
      <h3>데이터 관리</h3>
      <div class="excel-buttons">
        <button class="import-btn" id="import-btn" ${user ? '' : 'disabled'}>📂 Excel 가져오기</button>
        <button class="import-btn" id="export-btn" ${user ? '' : 'disabled'}>💾 Excel 내보내기</button>
      </div>
      <input type="file" id="file-input" accept=".xlsx,.xls" style="display:none">
      <div class="import-info" id="import-info">${importInfo}</div>
      <div id="import-status" style="text-align:center;margin-top:8px;color:var(--cat-feed);font-weight:600;"></div>
    </div>

    <div class="setting-group">
      <h3>표시 설정</h3>
      <div class="setting-row">
        <label>페이지당 표시 건수</label>
        <select id="set-pagesize" ${user ? '' : 'disabled'}>
          ${[10,20,30,50,100].map(n => `<option value="${n}" ${n===pageSize?'selected':''}>${n}건</option>`).join('')}
        </select>
      </div>
      <div class="setting-row">
        <label>아기 이름</label>
        <input type="text" id="set-babyname" value="${babyName}" placeholder="이름 입력" ${user ? '' : 'disabled'} style="width:120px;text-align:right;">
      </div>
      <div class="setting-row">
        <label>생년월일</label>
        <input type="date" id="set-birthdate" value="${babyBirthDate}" ${user ? '' : 'disabled'} style="width:150px;">
      </div>
    </div>

    <div class="setting-group">
      <h3>수유 / 이유식 설정</h3>
      <div class="setting-row">
        <label>고정 식사텀</label>
        <div style="display:flex;align-items:center;gap:2px;">
          <div class="stepper">
            <button class="step-btn" data-target="set-interval-h" data-step="-1" ${user ? '' : 'disabled'}>−</button>
            <span id="set-interval-h-display">${Math.floor(fixedInterval / 3600)}</span>
            <input type="hidden" id="set-interval-h" value="${Math.floor(fixedInterval / 3600)}">
            <button class="step-btn" data-target="set-interval-h" data-step="1" ${user ? '' : 'disabled'}>+</button>
          </div>
          <span style="font-size:13px;color:var(--text-mid);margin:0 2px;">시간</span>
          <div class="stepper">
            <button class="step-btn" data-target="set-interval-m" data-step="-5" ${user ? '' : 'disabled'}>−</button>
            <span id="set-interval-m-display">${Math.floor((fixedInterval % 3600) / 60)}</span>
            <input type="hidden" id="set-interval-m" value="${Math.floor((fixedInterval % 3600) / 60)}">
            <button class="step-btn" data-target="set-interval-m" data-step="5" ${user ? '' : 'disabled'}>+</button>
          </div>
          <span style="font-size:13px;color:var(--text-mid);margin:0 2px;">분</span>
        </div>
      </div>
      <div class="setting-row">
        <label>한 끼로 묶는 시간</label>
        <div class="stepper">
          <button class="step-btn" data-target="set-mealwindow" data-step="-5" ${user ? '' : 'disabled'}>−</button>
          <span id="set-mealwindow-display">${mealWindow}분</span>
          <input type="hidden" id="set-mealwindow" value="${mealWindow}">
          <button class="step-btn" data-target="set-mealwindow" data-step="5" ${user ? '' : 'disabled'}>+</button>
        </div>
      </div>
      <div class="setting-hint">이 시간 안에 이어서 먹은 분유와 이유식을 한 끼로 계산합니다. 0분이면 묶지 않습니다.</div>
      <div class="setting-row">
        <label>평균 계산 횟수</label>
        <div class="stepper">
          <button class="step-btn" data-target="set-avgcount" data-step="-1" ${user ? '' : 'disabled'}>−</button>
          <span id="set-avgcount-display">${avgFeedCount}회</span>
          <input type="hidden" id="set-avgcount" value="${avgFeedCount}">
          <button class="step-btn" data-target="set-avgcount" data-step="1" ${user ? '' : 'disabled'}>+</button>
        </div>
      </div>
      <div class="setting-row">
        <label>기본 분유량</label>
        <div class="stepper">
          <button class="step-btn" data-target="set-defformula" data-step="-5" ${user ? '' : 'disabled'}>−</button>
          <span id="set-defformula-display">${defFormula}ml</span>
          <input type="hidden" id="set-defformula" value="${defFormula}">
          <button class="step-btn" data-target="set-defformula" data-step="5" ${user ? '' : 'disabled'}>+</button>
        </div>
      </div>
      <div class="setting-row">
        <label>기본 이유식량</label>
        <div class="stepper">
          <button class="step-btn" data-target="set-defsolid" data-step="-5" ${user ? '' : 'disabled'}>−</button>
          <span id="set-defsolid-display">${defSolid}g</span>
          <input type="hidden" id="set-defsolid" value="${defSolid}">
          <button class="step-btn" data-target="set-defsolid" data-step="5" ${user ? '' : 'disabled'}>+</button>
        </div>
      </div>
      <div class="setting-row">
        <label>기본 모유량</label>
        <div class="stepper">
          <button class="step-btn" data-target="set-defbreast" data-step="-5" ${user ? '' : 'disabled'}>−</button>
          <span id="set-defbreast-display">${defBreast}ml</span>
          <input type="hidden" id="set-defbreast" value="${defBreast}">
          <button class="step-btn" data-target="set-defbreast" data-step="5" ${user ? '' : 'disabled'}>+</button>
        </div>
      </div>
      <div class="setting-row">
        <label>모유 입력 표시</label>
        <input type="checkbox" id="set-showbreast" ${showBreast ? 'checked' : ''} ${user ? '' : 'disabled'}>
      </div>
      <div class="setting-row">
        <label>분유 제품</label>
        <select id="set-product" ${user ? '' : 'disabled'} style="width:150px;">
          ${formulaProducts.map(p => `<option value="${p}" ${p===defProduct?'selected':''}>${p}</option>`).join('')}
        </select>
      </div>
    </div>

    ${user && canManageUsers() ? buildUserManagementSection() : ''}

    <div class="setting-group">
      <h3>앱 정보</h3>
      <div class="setting-row"><label>버전</label><span>3.3.1</span></div>
      <div class="setting-row"><label>데이터 소스</label><span>${user ? 'Firebase 실시간' : '-'}</span></div>
      <div class="setting-row"><label>역할</label><span>${user ? (({admin:'관리자',editor:'사용자',observer:'뷰어'})[getSetting('userRole')] || '-') : '-'}</span></div>
    </div>`;

  bindEvents(container);
  if (canManageUsers()) bindUserManagementEvents(container);
}

function buildAuthSection(user) {
  if (user) {
    return `
      <div class="setting-row">
        <label>계정</label>
        <span>${user.email}</span>
      </div>
      <div class="setting-row">
        <label>상태</label>
        <span style="color:var(--cat-feed);font-weight:600;">● 동기화 중</span>
      </div>
      <button class="import-btn" id="signout-btn" style="background:var(--cat-health);margin-top:8px;">로그아웃</button>`;
  } else {
    return `
      <div class="import-info" style="margin-bottom:8px;">Google 계정으로 로그인하면 실시간 동기화가 시작됩니다.</div>
      <button class="import-btn" id="signin-btn">🔗 Google 로그인</button>`;
  }
}

function bindEvents(container) {
  const fileInput = container.querySelector('#file-input');
  const statusEl = container.querySelector('#import-status');

  container.querySelector('#import-btn')?.addEventListener('click', () => fileInput.click());

  fileInput.addEventListener('change', async (e) => {
    const file = e.target.files[0];
    if (!file) return;
    statusEl.textContent = '파일 분석 중...';
    try {
      const events = await parseExcelFile(file);
      await saveEvents(events);
      statusEl.textContent = `✓ ${events.length}건 가져오기 완료!`;
      container.querySelector('#import-info').textContent =
        `마지막 가져오기: ${new Date().toLocaleString('ko-KR')} (${events.length}건)`;
      if (onImportCallback) onImportCallback(events);
    } catch (err) {
      statusEl.textContent = `✗ 오류: ${err.message}`;
      statusEl.style.color = 'var(--cat-health)';
    }
    fileInput.value = '';
  });

  container.querySelector('#export-btn')?.addEventListener('click', async () => {
    try {
      const { getCurrentEvents } = await import('./app.js');
      const events = getCurrentEvents();
      if (!events.length) throw new Error('내보낼 기록이 없습니다.');
      const fileName = exportExcelFile(events, getSetting('babyName', ''));
      statusEl.textContent = `✓ ${events.length}건 내보내기 완료 (${fileName})`;
      statusEl.style.color = 'var(--cat-feed)';
    } catch (err) {
      statusEl.textContent = `✗ 내보내기 실패: ${err.message}`;
      statusEl.style.color = 'var(--cat-health)';
    }
  });

  // Firebase auth buttons
  container.querySelector('#signin-btn')?.addEventListener('click', async () => {
    try {
      await signIn();
    } catch (err) {
      alert('로그인 실패: ' + err.message);
    }
  });

  container.querySelector('#signout-btn')?.addEventListener('click', async () => {
    await signOut();
  });

  container.querySelector('#set-pagesize')?.addEventListener('change', (e) => {
    setSetting('pageSize', parseInt(e.target.value));
    syncSetting('pageSize', parseInt(e.target.value));
  });

  container.querySelector('#set-babyname')?.addEventListener('change', (e) => {
    const v = e.target.value.trim();
    setSetting('babyName', v);
    syncSetting('babyName', v);
    updateTitle(v);
  });

  container.querySelector('#set-birthdate')?.addEventListener('change', (e) => {
    const v = e.target.value;
    setSetting('babyBirthDate', v);
    syncSetting('babyBirthDate', v);
  });

  // Stepper buttons (누르고 있으면 계속 변경, 서버 저장은 손을 뗄 때 한 번)
  container.querySelectorAll('.step-btn[data-target]').forEach(btn => {
    let changed = null; // { key, value }
    bindHoldButton(btn, () => {
      const targetId = btn.dataset.target;
      const step = parseFloat(btn.dataset.step);
      const input = container.querySelector(`#${targetId}`);
      if (!input) return;
      let val = parseFloat(input.value) + step;
      val = Math.max(0, val);
      input.value = val;

      const displayEl = container.querySelector(`#${targetId}-display`);
      // 고정 식사텀: 시간+분 조합 저장
      if (targetId === 'set-interval-h' || targetId === 'set-interval-m') {
        const hInput = container.querySelector('#set-interval-h');
        const mInput = container.querySelector('#set-interval-m');
        let h = parseFloat(hInput?.value || 0);
        let m = parseFloat(mInput?.value || 0);
        if (targetId === 'set-interval-h') h = Math.max(0, Math.min(12, h));
        if (targetId === 'set-interval-m') m = Math.max(0, Math.min(55, m));
        if (hInput) hInput.value = h;
        if (mInput) mInput.value = m;
        // 제약 적용된 값으로 display 갱신
        const hDisplay = container.querySelector('#set-interval-h-display');
        const mDisplay = container.querySelector('#set-interval-m-display');
        if (hDisplay) hDisplay.textContent = h;
        if (mDisplay) mDisplay.textContent = m;
        const totalSec = Math.round(h * 3600 + m * 60);
        setSetting('fixedFeedingInterval', totalSec);
        changed = { key: 'fixedFeedingInterval', value: totalSec };
        return;
      }

      const settingMap = {
        'set-mealwindow': { key: 'mealWindowMinutes', max: 180, transform: v => Math.round(v), display: v => `${Math.round(v)}분` },
        'set-defsolid': { key: 'defaultSolidAmount', min: 5, max: 500, transform: v => Math.round(v), display: v => `${Math.round(v)}g` },
        'set-avgcount': { key: 'averageFeedingCount', min: 1, max: 30, transform: v => Math.round(v), display: v => `${Math.round(v)}회` },
        'set-defformula': { key: 'defaultFormulaAmount', max: 300, transform: v => Math.round(v), display: v => `${Math.round(v)}ml` },
        'set-defbreast': { key: 'defaultBreastfeedAmount', max: 100, transform: v => Math.round(v), display: v => `${Math.round(v)}ml` },
      };
      const cfg = settingMap[targetId];
      if (cfg) {
        val = Math.max(cfg.min || 0, Math.min(cfg.max, val));
        input.value = val;
        if (displayEl) displayEl.textContent = cfg.display(val);
        setSetting(cfg.key, cfg.transform(val));
        changed = { key: cfg.key, value: cfg.transform(val) };
      }
    }, () => {
      if (changed) syncSetting(changed.key, changed.value);
    });
  });

  // Show breastfeed toggle
  container.querySelector('#set-showbreast')?.addEventListener('change', (e) => {
    setSetting('showBreastfeed', e.target.checked);
    syncSetting('showBreastfeed', e.target.checked);
  });

  // Formula product
  container.querySelector('#set-product')?.addEventListener('change', (e) => {
    const v = e.target.value.trim();
    setSetting('defaultFormulaProduct', v);
    syncSetting('defaultFormulaProduct', v);
  });

  // Firebase sync upload/download
  const uploadBtn = container.querySelector('#sync-upload-btn');
  const downloadBtn = container.querySelector('#sync-download-btn');

  uploadBtn?.addEventListener('click', async () => {
    const statusEl = container.querySelector('#sync-status');
    const timeEl = container.querySelector('#sync-time-display');
    uploadBtn.disabled = true;
    downloadBtn.disabled = true;
    statusEl.textContent = '업로드 준비 중...';
    statusEl.style.color = '';
    try {
      const events = await loadEvents();
      if (!events || events.length === 0) {
        statusEl.textContent = '로컬 데이터가 없습니다.';
        statusEl.style.color = 'var(--cat-health)';
        return;
      }
      const { collection, doc, setDoc, Timestamp } = await import('https://www.gstatic.com/firebasejs/10.12.0/firebase-firestore.js');
      const db = window.__firebase.db;
      const user = getCurrentUser();
      const dataUid = getRolesData()?.dataUid || user.uid;
      const total = events.length;
      for (let i = 0; i < total; i++) {
        const evt = events[i];
        const docId = evt.id || crypto.randomUUID();
        const data = { ...evt, id: docId, source: 'pwa', updatedAt: Timestamp.now() };
        if (evt.date instanceof Date) data.date = Timestamp.fromDate(evt.date);
        await setDoc(doc(db, 'users', dataUid, 'events', docId), data, { merge: true });
        statusEl.textContent = `업로드 중... (${i + 1}/${total})`;
      }
      const now = new Date();
      const timeStr = now.toLocaleString('ko-KR', { year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit',hour12:false }).replace(/\. /g,'.').replace('.  ','. ');
      setSetting('lastSyncTime', timeStr);
      timeEl.textContent = timeStr;
      statusEl.textContent = `업로드 완료 (${total}건)`;
      statusEl.style.color = 'var(--cat-feed)';
    } catch (err) {
      statusEl.textContent = `업로드 실패: ${err.message}`;
      statusEl.style.color = 'var(--cat-health)';
    } finally {
      uploadBtn.disabled = false;
      downloadBtn.disabled = false;
    }
  });

  downloadBtn?.addEventListener('click', async () => {
    const statusEl = container.querySelector('#sync-status');
    const timeEl = container.querySelector('#sync-time-display');
    uploadBtn.disabled = true;
    downloadBtn.disabled = true;
    statusEl.textContent = '내려받는 중...';
    statusEl.style.color = '';
    try {
      const { collection, query, getDocs, orderBy } = await import('https://www.gstatic.com/firebasejs/10.12.0/firebase-firestore.js');
      const db = window.__firebase.db;
      const user = getCurrentUser();
      const dataUid = getRolesData()?.dataUid || user.uid;
      const q = query(collection(db, 'users', dataUid, 'events'), orderBy('date', 'asc'));
      statusEl.textContent = '데이터 조회 중...';
      const snapshot = await getDocs(q);
      const events = [];
      const total = snapshot.size;
      let count = 0;
      snapshot.forEach(d => {
        const data = d.data();
        if (data.date?.toDate) data.date = data.date.toDate();
        events.push(data);
        count++;
        statusEl.textContent = `내려받는 중... (${count}/${total})`;
      });
      await saveEvents(events);
      const now = new Date();
      const timeStr = now.toLocaleString('ko-KR', { year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit',hour12:false }).replace(/\. /g,'.').replace('.  ','. ');
      setSetting('lastSyncTime', timeStr);
      timeEl.textContent = timeStr;
      statusEl.textContent = `내려받기 완료 (${events.length}건)`;
      statusEl.style.color = 'var(--cat-feed)';
      if (onImportCallback) onImportCallback(events);
    } catch (err) {
      statusEl.textContent = `내려받기 실패: ${err.message}`;
      statusEl.style.color = 'var(--cat-health)';
    } finally {
      uploadBtn.disabled = false;
      downloadBtn.disabled = false;
    }
  });
}

function updateTitle(name) {
  const titleEl = document.getElementById('app-title');
  if (titleEl) titleEl.textContent = name ? `주요 이벤트 일지 - ${name}` : '주요 이벤트 일지';
}

async function syncSetting(key, value) {
  const user = getCurrentUser();
  if (!user) return;
  try {
    await saveSettingsToFirestore({ [key]: value });
    showSaveToast('✓ 자동 저장됨');
  } catch (err) {
    showSaveToast('✗ 저장 실패', true);
    console.warn('Setting sync failed:', err);
  }
}

let toastTimer = null;
export function showSaveToast(msg, isError = false) {
  let el = document.getElementById('save-toast');
  if (!el) {
    el = document.createElement('div');
    el.id = 'save-toast';
    document.body.appendChild(el);
  }
  el.textContent = msg;
  el.style.cssText = `position:fixed;top:60px;left:50%;transform:translateX(-50%);
    padding:8px 20px;border-radius:20px;font-size:13px;font-weight:600;z-index:9999;
    transition:opacity 0.3s;opacity:1;
    background:${isError ? 'var(--cat-health)' : 'var(--cat-feed)'};color:var(--white);`;
  if (toastTimer) clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { el.style.opacity = '0'; }, 1500);
}

// ── User Management (Admin only) ──

function buildUserManagementSection() {
  const roles = getRolesData() || { admin: [], editor: [], observer: [] };
  const toList = (v) => Array.isArray(v) ? v : [];

  const buildList = (title, list, roleKey) => {
    const items = toList(list).map(email =>
      `<div class="setting-row">
        <span style="font-size:13px;">${email}</span>
        ${roleKey !== 'admin' ? `<button class="step-btn rm-user" data-role="${roleKey}" data-email="${email}" style="width:28px;height:28px;font-size:14px;color:var(--cat-health);">✕</button>` : ''}
      </div>`
    ).join('');

    return `<div style="margin-bottom:8px;">
      <div style="font-weight:600;color:var(--text-mid);font-size:13px;margin-bottom:4px;">${title}</div>
      ${items || '<div class="setting-row"><span style="font-size:13px;color:var(--text-mid);">(없음)</span></div>'}
      ${roleKey !== 'admin' ? `<div class="setting-row">
        <input type="email" id="add-${roleKey}" placeholder="이메일 입력" style="flex:1;font-size:13px;">
        <button class="step-btn add-user" data-role="${roleKey}" style="width:28px;height:28px;font-size:16px;color:var(--cat-feed);">+</button>
      </div>` : ''}
    </div>`;
  };

  return `<div class="setting-group">
    <h3 style="color:var(--cat-health);">사용자 관리 (관리자 전용)</h3>
    ${buildList('관리자', roles.admin, 'admin')}
    ${buildList('사용자', roles.editor, 'editor')}
    ${buildList('뷰어', roles.observer, 'observer')}
    <div id="user-mgmt-status" style="text-align:center;font-size:13px;margin-top:4px;"></div>
  </div>`;
}

const ROLE_LABEL = { admin: '관리자', editor: '사용자', observer: '뷰어' };

function bindUserManagementEvents(container) {
  // Add user
  container.querySelectorAll('.add-user').forEach(btn => {
    btn.addEventListener('click', async () => {
      const role = btn.dataset.role;
      const input = container.querySelector(`#add-${role}`);
      const email = input?.value?.trim();
      if (!email || !email.includes('@')) return;

      const roles = { ...getRolesData() };
      if (!Array.isArray(roles[role])) roles[role] = [];
      if (roles[role].includes(email)) return;
      roles[role].push(email);

      const status = container.querySelector('#user-mgmt-status');
      try {
        await saveRoles(window.__firebase.db, roles);
        status.textContent = `✓ ${email} → ${ROLE_LABEL[role] || role} 추가 완료`;
        status.style.color = 'var(--cat-feed)';
        input.value = '';
        // Re-render
        const mgmtSection = container.querySelector('.setting-group:has(#user-mgmt-status)');
        if (mgmtSection) {
          mgmtSection.outerHTML = buildUserManagementSection();
          bindUserManagementEvents(container);
        }
      } catch (err) {
        status.textContent = `✗ 오류: ${err.message}`;
        status.style.color = 'var(--cat-health)';
      }
    });
  });

  // Remove user
  container.querySelectorAll('.rm-user').forEach(btn => {
    btn.addEventListener('click', async () => {
      const role = btn.dataset.role;
      const email = btn.dataset.email;
      if (!confirm(`${email}을(를) ${ROLE_LABEL[role] || role}에서 삭제하시겠습니까?`)) return;

      const roles = { ...getRolesData() };
      roles[role] = (roles[role] || []).filter(e => e !== email);

      const status = container.querySelector('#user-mgmt-status');
      try {
        await saveRoles(window.__firebase.db, roles);
        status.textContent = `✓ ${email} 삭제 완료`;
        status.style.color = 'var(--cat-feed)';
        const mgmtSection = container.querySelector('.setting-group:has(#user-mgmt-status)');
        if (mgmtSection) {
          mgmtSection.outerHTML = buildUserManagementSection();
          bindUserManagementEvents(container);
        }
      } catch (err) {
        status.textContent = `✗ 오류: ${err.message}`;
        status.style.color = 'var(--cat-health)';
      }
    });
  });
}
