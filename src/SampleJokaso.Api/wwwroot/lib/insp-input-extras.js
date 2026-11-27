// 点検入力（Web版・APK版 共通）の入力補助。
//  ・専用テンキーをドラッグで動かし、画面の角の近くで離すと角に吸着する（タブレット幅のみ。位置は端末に記憶）
//  ・テンキーに隠れないよう、入力欄をスクロールして見せる
//  ・文字欄（所見メモ・外観など）の入力中、いま打っている文字を大きく表示する（既定はキーボードのすぐ上。ドラッグで上下に移動でき、位置は記憶）
//    大表示の文字を軽く押すと、その文字の所へ、入力欄のカーソルが移る
// ★ src/SampleJokaso.Api/wwwroot/lib/insp-input-extras.js と src/SampleJokaso.Maui/wwwroot/js/insp-input-extras.js は
//    同一内容に保つこと（片方を直したらもう片方にも反映する）。
(function () {
    if (window.InspInputExtras) return;

    var PAD_SEL = '#inspNumpad, .numpad';
    var POS_KEY = 'inspNumpadPos';
    var MARGIN = 10;
    var SNAP = 120;

    var css =
        '.insp-numpad-head, .numpad-head { touch-action: none; }' +
        '@media (min-width: 701px) {' +
        '  .insp-numpad-head, .numpad-head { cursor: grab; }' +
        '  .insp-numpad-head::before, .numpad-head::before { content: "\\283F"; font-size: 24px; line-height: 1; color: #64748b; margin-right: 2px; }' +
        '}' +
        '.insp-numpad.snapping, .numpad.snapping { transition: left .16s ease, top .16s ease; }' +
        '.insp-numpad.dragging, .numpad.dragging { box-shadow: 0 14px 36px rgba(15,23,42,.5); }' +
        '#inspTextEcho { position: fixed; left: 50%; transform: translateX(-50%); width: min(720px, calc(100vw - 16px)); z-index: 1250; ' +
        '  background: #fff; border: 2px solid #2563eb; border-radius: 14px; box-shadow: 0 8px 24px rgba(15,23,42,.35); padding: 8px 14px 10px; display: none; touch-action: none; user-select: none; -webkit-user-select: none; cursor: grab; }' +
        '#inspTextEcho { user-select: none; -webkit-user-select: none; touch-action: none; }' +
        '#inspTextEcho.dragging { box-shadow: 0 14px 36px rgba(15,23,42,.5); }' +
        '#inspTextEcho .echo-close { position: absolute; top: 6px; right: 8px; border: 1px solid #94a3b8; background: #f1f5f9; color: #334155; border-radius: 10px; font-size: 15px; font-weight: 700; padding: 6px 12px; line-height: 1; cursor: pointer; }' +
        '#inspTextEcho .echo-label { padding-right: 96px; }' +
        '#inspTextEcho .echo-label { font-size: 13px; font-weight: 700; color: #2563eb; margin-bottom: 2px; }' +
        '#inspTextEcho .echo-label::before { content: "\\283F"; font-size: 18px; line-height: 1; color: #64748b; margin-right: 4px; vertical-align: -2px; }' +
        '#inspTextEcho .echo-text { font-size: 26px; font-weight: 700; color: #0f172a; line-height: 1.35; word-break: break-all; white-space: pre-wrap; max-height: 28vh; overflow-y: auto; }' +
        '#inspTextEcho .echo-text.empty { color: #94a3b8; font-weight: 400; }' +
        '#inspTextEcho .echo-sel { background: #bfdbfe; border-radius: 2px; }' +
        '#inspTextEcho .echo-caret { display: inline-block; width: 2px; height: 1.1em; background: #2563eb; margin-left: 1px; vertical-align: text-bottom; animation: echoBlink 1s steps(1) infinite; }' +
        '@keyframes echoBlink { 50% { opacity: 0; } }';
    var styleEl = document.createElement('style');
    styleEl.textContent = css;
    document.head.appendChild(styleEl);

    function isTablet() { return window.innerWidth > 700; }
    function clamp(v, lo, hi) { return Math.max(lo, Math.min(hi, v)); }
    function loadPos() { try { return JSON.parse(localStorage.getItem(POS_KEY) || 'null'); } catch (e) { return null; } }
    function savePos(p) { try { localStorage.setItem(POS_KEY, JSON.stringify(p)); } catch (e) { /* 保存できなくても動作に支障なし */ } }

    function setXY(pad, x, y) {
        pad.style.left = x + 'px';
        pad.style.top = y + 'px';
        pad.style.transform = 'none';
        pad.dataset.placed = '1';
    }

    function cornerXY(pad, corner) {
        var w = pad.offsetWidth, h = pad.offsetHeight;
        return {
            x: corner.indexOf('r') >= 0 ? window.innerWidth - w - MARGIN : MARGIN,
            y: corner.indexOf('b') >= 0 ? window.innerHeight - h - MARGIN : MARGIN,
        };
    }

    function clearPlacement(pad) {
        if (!pad.dataset.placed) return;
        pad.style.left = '';
        pad.style.transform = '';
        delete pad.dataset.placed;
    }

    // 前回ドラッグした位置（角）へ配置する。位置が無い・スマホ幅のときは false（呼び出し側が既定位置に置く）
    function applySaved(pad) {
        if (!isTablet()) { clearPlacement(pad); return false; }
        var p = loadPos();
        if (!p) { clearPlacement(pad); return false; }
        if (p.corner) {
            var c = cornerXY(pad, p.corner);
            setXY(pad, c.x, c.y);
        } else {
            setXY(pad, clamp(p.x, 0, window.innerWidth - pad.offsetWidth), clamp(p.y, 0, window.innerHeight - pad.offsetHeight));
        }
        return true;
    }

    var drag = null;
    document.addEventListener('pointerdown', function (e) {
        var head = e.target.closest ? e.target.closest('.insp-numpad-head, .numpad-head') : null;
        if (!head || !isTablet()) return;
        var pad = head.closest(PAD_SEL);
        if (!pad) return;
        var r = pad.getBoundingClientRect();
        drag = { pad: pad, head: head, id: e.pointerId, dx: e.clientX - r.left, dy: e.clientY - r.top };
        try { head.setPointerCapture(e.pointerId); } catch (err) { /* 非対応でも移動自体は動く */ }
        pad.classList.remove('snapping');
        pad.classList.add('dragging');
        setXY(pad, r.left, r.top);
        e.preventDefault();
    });
    document.addEventListener('pointermove', function (e) {
        if (!drag || e.pointerId !== drag.id) return;
        var pad = drag.pad;
        setXY(pad,
            clamp(e.clientX - drag.dx, 0, window.innerWidth - pad.offsetWidth),
            clamp(e.clientY - drag.dy, 0, window.innerHeight - pad.offsetHeight));
    });
    function endDrag(e) {
        if (!drag || e.pointerId !== drag.id) return;
        var pad = drag.pad;
        pad.classList.remove('dragging');
        var r = pad.getBoundingClientRect();
        var snapped = null;
        ['tl', 'tr', 'bl', 'br'].forEach(function (c) {
            var t = cornerXY(pad, c);
            if (!snapped && Math.abs(r.left - t.x) < SNAP && Math.abs(r.top - t.y) < SNAP) snapped = { c: c, x: t.x, y: t.y };
        });
        if (snapped) {
            pad.classList.add('snapping');
            setXY(pad, snapped.x, snapped.y);
            savePos({ corner: snapped.c });
        } else {
            savePos({ x: r.left, y: r.top });
        }
        drag = null;
    }
    document.addEventListener('pointerup', endDrag);
    document.addEventListener('pointercancel', endDrag);

    window.addEventListener('resize', function () {
        var pad = document.querySelector(PAD_SEL);
        if (pad && getComputedStyle(pad).display !== 'none') applySaved(pad);
    });

    // 入力欄 el を、表示中のテンキーと重ならない位置までスクロールして見せる。
    // テンキーが画面の下半分にあれば入力欄をその上へ、上半分にあれば下へ逃がす（左右がずれていて重ならないときは何もしない）。
    function reveal(el, scroller) {
        if (!el || !scroller) return;
        var pad = document.querySelector(PAD_SEL);
        var er = el.getBoundingClientRect();
        var sr = scroller.getBoundingClientRect();
        if (pad && getComputedStyle(pad).display !== 'none') {
            var pr = pad.getBoundingClientRect();
            var overlapX = er.right > pr.left && er.left < pr.right;
            if (overlapX && er.bottom > pr.top - 12 && er.top < pr.bottom + 12) {
                if ((pr.top + pr.bottom) / 2 > window.innerHeight / 2) scroller.scrollTop += er.bottom - (pr.top - 12);
                else scroller.scrollTop -= (pr.bottom + 12) - er.top;
                return;
            }
        }
        if (er.top < sr.top + 8) scroller.scrollTop -= (sr.top + 40) - er.top;
        else if (er.bottom > sr.bottom - 8) scroller.scrollTop += er.bottom - (sr.bottom - 40);
    }

    // ===== 文字入力中の「いま打っている文字」大表示 =====
    var TEXT_SCOPE = '#inputModalContent, .insp-modal-body';
    var echoEl = null, echoTarget = null, echoTimer = null;

    function isEchoTarget(t) {
        if (!t || !t.matches || !t.closest) return false;
        if (t.classList.contains('num-input')) return false;
        if (!t.closest(TEXT_SCOPE)) return false;
        if (t.tagName === 'TEXTAREA') return true;
        if (t.tagName === 'INPUT') {
            var ty = (t.getAttribute('type') || 'text').toLowerCase();
            return ty === 'text' || ty === 'search' || ty === 'tel';
        }
        return false;
    }

    function echoLabel(t) {
        if (t.dataset && t.dataset.echoLabel) return t.dataset.echoLabel;
        var tr = t.closest('tr');
        var head = tr ? tr.querySelector('th, td') : null;
        var chamber = head ? head.textContent.trim().replace(/\s+/g, '') : '';
        var nm = t.name || '';
        var item = /_Appearance$/.test(nm) ? '外観' : (/PartsNameOther$/.test(nm) ? '補修部品名' : (t.placeholder || ''));
        return (chamber && item ? chamber + '　' : chamber) + item;
    }

    var ECHO_POS_KEY = 'inspEchoPos';
    function loadEchoPos() { try { return JSON.parse(localStorage.getItem(ECHO_POS_KEY) || 'null'); } catch (e) { return null; } }
    function saveEchoPos(p) { try { localStorage.setItem(ECHO_POS_KEY, JSON.stringify(p)); } catch (e) { /* 保存できなくても動作に支障なし */ } }
    function echoViewport() {
        var vv = window.visualViewport;
        return { top: vv ? vv.offsetTop : 0, height: vv ? vv.height : window.innerHeight };
    }

    // 既定：キーボードのすぐ上（キーボードが出ると画面の見える範囲が縮むので、その下端に合わせる）。
    // 上端に吸着（snap:'top'）／任意の高さ（snap:'y'）に動かした場合は、その位置を復元する。
    function positionEcho() {
        if (!echoEl) return;
        var vp = echoViewport();
        var eh = echoEl.offsetHeight;
        var p = loadEchoPos();
        var y;
        if (p && p.snap === 'top') y = vp.top + 8;
        else if (p && p.snap === 'y') y = clamp(vp.top + p.y, vp.top + 4, vp.top + vp.height - eh - 4);
        else y = vp.top + vp.height - eh - 8;
        echoEl.style.top = y + 'px';
    }

    // 打っている文字の表示。カーソル（青い縦線）は、入力欄の、いまのカーソルの位置に出す（文字の途中に動かしても、ついてくる）。
    // 文字を選んでいるときは、選んだ範囲に色を付ける。
    function updateEcho() {
        if (!echoEl || !echoTarget) return;
        var txt = echoEl.querySelector('.echo-text');
        var v = echoTarget.value || '';
        txt.classList.toggle('empty', v === '');
        txt.textContent = '';
        var mark = null;
        if (v === '') {
            txt.textContent = '（未入力）';
        } else {
            var a = v.length, b = v.length;
            try { if (echoTarget.selectionStart != null) { a = echoTarget.selectionStart; b = echoTarget.selectionEnd; } } catch (err) { /* 種類によっては、位置が取れない。末尾にする */ }
            txt.appendChild(document.createTextNode(v.slice(0, a)));
            if (a === b) {
                mark = document.createElement('span');
                mark.className = 'echo-caret';
            } else {
                mark = document.createElement('span');
                mark.className = 'echo-sel';
                mark.textContent = v.slice(a, b);
            }
            txt.appendChild(mark);
            txt.appendChild(document.createTextNode(v.slice(b)));
        }
        if (mark) {
            // カーソルが、枠の見える範囲の外に出たときだけ、動かす
            var mr = mark.getBoundingClientRect(), tr = txt.getBoundingClientRect();
            if (mr.top < tr.top) txt.scrollTop += mr.top - tr.top - 4;
            else if (mr.bottom > tr.bottom) txt.scrollTop += mr.bottom - tr.bottom + 4;
        }
        positionEcho();
    }

    function showEcho(t) {
        if (!echoEl) {
            echoEl = document.createElement('div');
            echoEl.id = 'inspTextEcho';
            echoEl.innerHTML = '<button type="button" class="echo-close" aria-label="編集を終える">✕ 閉じる</button><div class="echo-label"></div><div class="echo-text"></div>';
            document.body.appendChild(echoEl);
            // 表示をさわっても、入力欄から、フォーカス（とキーボード）を、奪わない。奪うと、カーソルの追従が止まる（スマホ）
            echoEl.addEventListener('touchstart', function (ev) { ev.preventDefault(); }, { passive: false });
            if (window.visualViewport) {
                window.visualViewport.addEventListener('resize', positionEcho);
                window.visualViewport.addEventListener('scroll', positionEcho);
            }
        }
        echoTarget = t;
        echoEl.querySelector('.echo-label').textContent = echoLabel(t);
        echoEl.style.display = 'block';
        positionEcho();
        updateEcho();
    }

    function hideEcho() {
        echoTarget = null;
        if (echoEl) echoEl.style.display = 'none';
    }

    var echoDrag = null;
    document.addEventListener('mousedown', function (e) {
        // プレビューをタッチしても入力欄からフォーカスを奪わない（奪うとキーボードが閉じる）
        if (e.target.closest && e.target.closest('#inspTextEcho')) e.preventDefault();
    });
    document.addEventListener('pointerdown', function (e) {
        if (!echoEl || !e.target.closest || !e.target.closest('#inspTextEcho')) return;
        // 「閉じる」：編集を終える（表示を消して、入力欄のフォーカスを外す＝キーボードも閉じる）
        if (e.target.closest('.echo-close')) {
            e.preventDefault();
            var tg = echoTarget;
            hideEcho();
            if (tg && tg.blur) tg.blur();
            return;
        }
        // 指を動かさずに離したら「タッチした文字の所へカーソル」、8px 以上動かしたら「大表示を上下に動かす」
        var r = echoEl.getBoundingClientRect();
        echoDrag = { id: e.pointerId, dy: e.clientY - r.top, x0: e.clientX, y0: e.clientY, moved: false, onText: !!e.target.closest('.echo-text') };
        try { echoEl.setPointerCapture(e.pointerId); } catch (err) { /* 非対応でも移動自体は動く */ }
        e.preventDefault();
    });
    document.addEventListener('pointermove', function (e) {
        if (!echoDrag || e.pointerId !== echoDrag.id) return;
        if (!echoDrag.moved) {
            if (Math.abs(e.clientX - echoDrag.x0) < 8 && Math.abs(e.clientY - echoDrag.y0) < 8) return;
            echoDrag.moved = true;
            echoEl.classList.add('dragging');
        }
        var vp = echoViewport();
        echoEl.style.top = clamp(e.clientY - echoDrag.dy, vp.top + 4, vp.top + vp.height - echoEl.offsetHeight - 4) + 'px';
    });
    // 大表示の中の、画面の点 (x, y) にある文字が、入力欄の何文字目かを返す（取れないときは -1）。
    // 大表示の中身は「カーソルより前の文字」「カーソル（または選んだ範囲）」「うしろの文字」の順に並んでいるので、前から数える
    function echoIndexFromPoint(x, y) {
        var txt = echoEl && echoEl.querySelector('.echo-text');
        if (!txt || !echoTarget || (echoTarget.value || '') === '') return 0;
        var node = null, off = 0;
        if (document.caretRangeFromPoint) {
            var rg = document.caretRangeFromPoint(x, y);
            if (rg) { node = rg.startContainer; off = rg.startOffset; }
        } else if (document.caretPositionFromPoint) {
            var cp = document.caretPositionFromPoint(x, y);
            if (cp) { node = cp.offsetNode; off = cp.offset; }
        }
        if (!node || !txt.contains(node)) return -1;
        if (node === txt) {
            var n = 0;
            for (var i = 0; i < off && i < txt.childNodes.length; i++) n += (txt.childNodes[i].textContent || '').length;
            return n;
        }
        var count = 0;
        var walker = document.createTreeWalker(txt, NodeFilter.SHOW_TEXT, null);
        var t;
        while ((t = walker.nextNode())) {
            if (t === node) return count + off;
            count += t.nodeValue.length;
        }
        return -1;
    }

    function endEchoDrag(e) {
        if (!echoDrag || e.pointerId !== echoDrag.id) return;
        var d = echoDrag;
        echoDrag = null;
        if (!d.moved) {
            // タッチした文字の所へ、入力欄のカーソルを移す（キーボードは、閉じない）
            if (d.onText && e.type === 'pointerup' && echoTarget) {
                var idx = echoIndexFromPoint(d.x0, d.y0);
                var len = (echoTarget.value || '').length;
                if (idx >= 0) {
                    idx = Math.min(idx, len);
                    try { echoTarget.setSelectionRange(idx, idx); } catch (err) { /* 種類によっては、動かせない */ }
                    if (document.activeElement !== echoTarget) { try { echoTarget.focus({ preventScroll: true }); } catch (err) { /* そのまま */ } }
                    updateEcho();
                }
            }
            return;
        }
        echoEl.classList.remove('dragging');
        var vp = echoViewport();
        var top = echoEl.getBoundingClientRect().top - vp.top;
        var bottomGap = vp.height - top - echoEl.offsetHeight;
        // 上端の近くで離すと上に、キーボードのすぐ上の近くで離すと既定位置に吸着。それ以外は離した高さのまま
        if (top < 100) saveEchoPos({ snap: 'top' });
        else if (bottomGap < 100) saveEchoPos({ snap: 'bottom' });
        else saveEchoPos({ snap: 'y', y: top });
        positionEcho();
    }
    document.addEventListener('pointerup', endEchoDrag);
    document.addEventListener('pointercancel', endEchoDrag);

    document.addEventListener('focusin', function (e) {
        clearTimeout(echoTimer);
        if (isEchoTarget(e.target)) showEcho(e.target); else hideEcho();
    });
    document.addEventListener('input', function (e) {
        if (echoTarget && e.target === echoTarget) updateEcho();
    });
    // カーソルを動かしたとき（タップ・つまみ・矢印キー）も、表示のカーソルを、合わせる
    document.addEventListener('selectionchange', function () {
        if (echoTarget && document.activeElement === echoTarget) updateEcho();
    });
    ['keyup', 'click', 'pointerup', 'touchend'].forEach(function (ev) {
        document.addEventListener(ev, function (e) {
            if (echoTarget && e.target === echoTarget) updateEcho();
        }, true);
    });
    document.addEventListener('focusout', function (e) {
        if (e.target === echoTarget) echoTimer = setTimeout(hideEcho, 150);
    });

    window.InspInputExtras = { applySaved: applySaved, clearPlacement: clearPlacement, reveal: reveal, hideEcho: hideEcho };
})();
