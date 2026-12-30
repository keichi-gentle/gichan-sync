// ± 버튼: 한 번 누르면 한 단계, 누르고 있으면 계속 변경
const HOLD_DELAY_MS = 400;
const HOLD_REPEAT_MS = 100;

/**
 * onStep: 한 단계 변경할 때마다 호출
 * onDone: 변경이 끝났을 때(클릭 또는 손을 뗄 때) 한 번 호출 — 서버 저장처럼 반복하면 안 되는 작업용
 */
export function bindHoldButton(btn, onStep, onDone = () => {}) {
  let timer = null;
  let held = false;

  const stop = () => {
    if (!timer) return;
    clearTimeout(timer);
    timer = null;
    if (held) onDone();
  };
  const repeat = () => {
    // 누르는 중에 화면이 다시 그려져 버튼이 사라지면 중단
    if (!btn.isConnected) { stop(); return; }
    held = true;
    onStep();
    timer = setTimeout(repeat, HOLD_REPEAT_MS);
  };

  btn.addEventListener('pointerdown', e => {
    if (e.button !== 0 || btn.disabled) return;
    stop();
    held = false;
    timer = setTimeout(repeat, HOLD_DELAY_MS);
  });
  // pointercancel: 버튼 위에서 화면을 스크롤하기 시작한 경우
  ['pointerup', 'pointerleave', 'pointercancel'].forEach(type => btn.addEventListener(type, stop));
  btn.addEventListener('contextmenu', e => e.preventDefault());
  btn.addEventListener('click', e => {
    // 길게 누른 뒤 손을 뗄 때 따라오는 click은 무시 (키보드 조작은 detail이 0)
    if (held && e.detail !== 0) { held = false; return; }
    onStep();
    onDone();
  });
}
