// 図面プレビューの操作（SVG の viewBox を書き換える）。
// ・ホイール／＋／－：拡大縮小（ホイールは カーソルの位置を中心に）
// ・ドラッグ：移動（ドラッグした後のクリックは梁の選択にしない）
// ・範囲選択モード（setRange）：ドラッグは矩形で囲む（移動しない）。離すと図面座標を RangeDragged で C# へ渡す
// ・全体表示：初期の表示範囲に戻す
// ・梁を探したとき：その梁を中心に拡大して表示（jwPanZoom.focus）
// ・状態欄（hud）に 表示倍率と、カーソル位置（図面座標の mm）を出す。図面座標は Y 上向きなので、画面の Y を反転して出す。
window.jwPanZoom = {
    attach(svg, hud, dotNet) {
        if (!svg || svg._jwPanZoom) return;
        const vb = () => svg.viewBox.baseVal;
        const initial = { x: vb().x, y: vb().y, w: vb().width, h: vb().height };
        const minW = initial.w / 200, maxW = initial.w * 4;
        let drag = null;
        let cursor = null;
        // 範囲選択モード（旧版 JwShowBeams.RangeSelectMode）：ドラッグは移動ではなく矩形で囲む。
        // 矩形は図の上に点線で出し、離したときに図面座標（Y 上向き）で C# の RangeDragged へ渡す。
        let rubber = null;
        svg._jwRange = false;
        const rubberRect = (a, b) => {
            if (!rubber) {
                rubber = document.createElementNS('http://www.w3.org/2000/svg', 'rect');
                rubber.setAttribute('class', 'jw-sv-rubber');
                svg.appendChild(rubber);
            }
            const perPx = Math.max(vb().width / (svg.clientWidth || 1), vb().height / (svg.clientHeight || 1));
            rubber.setAttribute('x', Math.min(a.x, b.x));
            rubber.setAttribute('y', Math.min(a.y, b.y));
            rubber.setAttribute('width', Math.abs(a.x - b.x));
            rubber.setAttribute('height', Math.abs(a.y - b.y));
            rubber.setAttribute('stroke-width', perPx * 1.5);
            rubber.setAttribute('stroke-dasharray', `${perPx * 6} ${perPx * 4}`);
        };
        const clearRubber = () => { if (rubber) { rubber.remove(); rubber = null; } };

        const toSvg = (clientX, clientY) => {
            const r = svg.getBoundingClientRect();
            return { x: vb().x + (clientX - r.left) / r.width * vb().width, y: vb().y + (clientY - r.top) / r.height * vb().height };
        };

        const fmt = v => Math.round(v).toLocaleString('ja-JP');

        // 画面の 1px が図面座標（mm 相当）でいくつかを CSS 変数 --jw-px に入れる。寸法の段・数字・B 番号の大きさをこれで px 固定にする。
        // 旧版 ShowDetailText（倍率 80% 以上）と同じく、倍率が低いときは data-detail="off" にして補足の文字を隠す。
        const updateScale = () => {
            const v = vb();
            const perPx = Math.max(v.width / (svg.clientWidth || 1), v.height / (svg.clientHeight || 1));
            svg.style.setProperty('--jw-px', perPx);
            svg.dataset.detail = initial.w / v.width >= 0.8 ? 'on' : 'off';
        };

        const update = () => {
            if (!hud) return;
            const pct = Math.round(initial.w / vb().width * 100);
            let text = `表示 ${pct}%`;
            if (cursor) text += `　│　X ${fmt(cursor.x)}　Y ${fmt(cursor.y)}`;
            hud.textContent = text;
        };

        const setView = (x, y, w, h) => {
            svg.setAttribute('viewBox', `${x} ${y} ${w} ${h}`);
            updateScale();
            update();
        };

        updateScale();
        window.addEventListener('resize', updateScale);

        const zoomAt = (px, py, k) => {
            const v = vb();
            const w = Math.min(Math.max(v.width * k, minW), maxW);
            const h = w * v.height / v.width;
            setView(px - (px - v.x) * w / v.width, py - (py - v.y) * h / v.height, w, h);
        };

        svg.addEventListener('wheel', e => {
            e.preventDefault();
            const p = toSvg(e.clientX, e.clientY);
            zoomAt(p.x, p.y, e.deltaY > 0 ? 1.15 : 1 / 1.15);
        }, { passive: false });

        svg.addEventListener('pointerdown', e => {
            if (e.button !== 0) return;
            // ポインタの捕捉はドラッグが始まってから（先に捕捉すると click の対象が svg になり、梁の click が届かない）
            drag = { x: e.clientX, y: e.clientY, vx: vb().x, vy: vb().y, moved: false, pointerId: e.pointerId, captured: false, start: toSvg(e.clientX, e.clientY) };
        });

        svg.addEventListener('pointermove', e => {
            const p = toSvg(e.clientX, e.clientY);
            cursor = { x: p.x, y: -p.y };
            if (!drag) { update(); return; }
            const r = svg.getBoundingClientRect();
            const dx = (e.clientX - drag.x) / r.width * vb().width;
            const dy = (e.clientY - drag.y) / r.height * vb().height;
            if (Math.abs(e.clientX - drag.x) + Math.abs(e.clientY - drag.y) > 3) {
                drag.moved = true;
                if (!drag.captured) {
                    drag.captured = true;
                    svg.setPointerCapture(drag.pointerId);
                }
            }
            if (svg._jwRange) {
                if (drag.moved) rubberRect(drag.start, p);
                return;
            }
            setView(drag.vx - dx, drag.vy - dy, vb().width, vb().height);
        });

        svg.addEventListener('pointerleave', () => { cursor = null; update(); });

        svg.addEventListener('pointerup', e => {
            // ドラッグした場合はクリック（梁の選択）として扱わない
            if (drag?.moved) svg.addEventListener('click', ev => ev.stopPropagation(), { capture: true, once: true });
            if (drag?.moved && svg._jwRange) {
                // 図面座標（Y 上向き）に直して渡す。SVG の y は図面の Y の反対向き
                const p = toSvg(e.clientX, e.clientY);
                dotNet?.invokeMethodAsync('RangeDragged', drag.start.x, -drag.start.y, p.x, -p.y, e.shiftKey, e.ctrlKey);
            }
            clearRubber();
            drag = null;
        });

        svg._jwPanZoom = {
            reset: () => setView(initial.x, initial.y, initial.w, initial.h),
            zoomBy: f => {
                const v = vb();
                zoomAt(v.x + v.width / 2, v.y + v.height / 2, f);
            },
            focus: (cx, cy, size) => {
                const v = vb();
                const w = Math.min(Math.max(size, minW), maxW);
                const h = w * v.height / v.width;
                setView(cx - w / 2, cy - h / 2, w, h);
            },
        };
        update();
    },
    reset(svg) { svg?._jwPanZoom?.reset(); },
    zoomBy(svg, factor) { svg?._jwPanZoom?.zoomBy(factor); },
    focus(svg, cx, cy, size) { svg?._jwPanZoom?.focus(cx, cy, size); },
    // 範囲選択モードの切り替え。オンのときは Enter／Esc を受けるために図にフォーカスを移す
    setRange(svg, on) {
        if (!svg) return;
        svg._jwRange = !!on;
        if (!on) svg.querySelector('.jw-sv-rubber')?.remove();
        if (on) svg.focus({ preventScroll: true });
    },
};

// 表示の設定（レイヤーの組み合わせ）を本機に記憶する
window.jwViewState = {
    get(key) { try { return localStorage.getItem(key); } catch { return null; } },
    set(key, value) { try { localStorage.setItem(key, value); } catch { } },
};
