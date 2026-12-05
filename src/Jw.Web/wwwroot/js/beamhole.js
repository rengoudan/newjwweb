// 2026年12月6日 梁プレビュー（BeamPreviewDialog）で手動追加する穴の位置を決める（旧版 jwtest SingleBeamShow.HolePlacement）。
// ・マウス：中（ウェブ）の中心線に沿って X 方向にだけ動く（おおよその位置）
// ・←→：1mm（Shift 10mm）、↑↓：10mm（Shift 100mm）、ホイール：1mm（Ctrl 10mm）
// ・数字＋Enter：始芯からの距離（mm）を指定、Enter／クリック：確定、Esc／右クリック：取消
// 図は <g transform="scale(1,-1)"> で描いているので、ここでは SVG の座標（Y 下向き＝図面 Y の符号反転）で描く。
// 位置は「始芯から何 mm」で持ち（整数 mm）、確定したら C# の OnHolePlaced(mm) を呼ぶ。
window.jwBeamHole = {
    begin(svg, status, spec, dotNet) {
        if (!svg) return;
        this.cancel(svg, true);
        const NS = 'http://www.w3.org/2000/svg';
        const g = document.createElementNS(NS, 'g');
        g.setAttribute('class', 'jw-hole-overlay');
        svg.appendChild(g);

        const st = { mm: spec.originalMm ?? null, typed: '', notice: null, lastPx: null };
        const vb = () => svg.viewBox.baseVal;
        const perPx = () => Math.max(vb().width / (svg.clientWidth || 1), vb().height / (svg.clientHeight || 1));
        const xOf = mm => spec.startX + mm / spec.mmPerUnit;
        const clamp = mm => Math.min(spec.maxMm, Math.max(spec.minMm, mm));
        const toSvgX = e => {
            const m = svg.getScreenCTM();
            if (!m) return null;
            const p = svg.createSVGPoint();
            p.x = e.clientX; p.y = e.clientY;
            return p.matrixTransform(m.inverse()).x;
        };
        const el = (name, attrs, text) => {
            const n = document.createElementNS(NS, name);
            for (const k in attrs) n.setAttribute(k, attrs[k]);
            if (text != null) n.textContent = text;
            g.appendChild(n);
            return n;
        };
        const label = (text, cx, y, cls) => {
            const px = perPx();
            const t = el('text', { x: cx, y: y, 'font-size': px * 12, class: 'jw-hole-label ' + (cls || ''), 'text-anchor': 'middle', 'dominant-baseline': 'hanging' }, text);
            try {
                const b = t.getBBox();
                const bg = document.createElementNS(NS, 'rect');
                bg.setAttribute('x', b.x - px * 2); bg.setAttribute('y', b.y - px);
                bg.setAttribute('width', b.width + px * 4); bg.setAttribute('height', b.height + px * 2);
                bg.setAttribute('class', 'jw-hole-labelbg');
                g.insertBefore(bg, t);
            } catch { /* getBBox は表示前だと失敗することがある */ }
        };

        const draw = () => {
            while (g.firstChild) g.removeChild(g.firstChild);
            const px = perPx();
            const lineY = -spec.lineY;
            el('line', { x1: xOf(spec.minMm), y1: lineY, x2: xOf(spec.maxMm), y2: lineY, class: 'jw-hole-range', 'stroke-width': px * 3 });
            const v = vb();
            let info;
            if (st.mm == null) {
                info = 'プレビューにマウスを移動して穴の位置を決めてください（右クリック／Esc で取消）';
            } else {
                const hx = xOf(st.mm);
                el('line', { x1: hx, y1: v.y, x2: hx, y2: v.y + v.height, class: 'jw-hole-guide', 'stroke-width': px, 'stroke-dasharray': `${px * 5} ${px * 3}` });
                for (const fy of spec.faceYs)
                    for (const off of spec.cols)
                        for (const dy of [spec.halfSpacing, -spec.halfSpacing])
                            el('circle', { cx: hx + off, cy: -(fy + dy), r: Math.max(spec.radius, px * 3), class: 'jw-hole-new', 'stroke-width': px * 2 });

                // 始芯・終芯からの距離
                const toStart = st.mm;
                const toEnd = Math.round((spec.endX - hx) * spec.mmPerUnit);
                const dimY = lineY + px * 16;
                const tick = (x, y2) => el('line', { x1: x, y1: lineY, x2: x, y2: y2, class: 'jw-hole-tick', 'stroke-width': px, 'stroke-dasharray': `${px} ${px * 2}` });
                tick(spec.startX, dimY + px * 4); tick(spec.endX, dimY + px * 4);
                el('line', { x1: spec.startX, y1: dimY, x2: hx, y2: dimY, class: 'jw-hole-dim', 'stroke-width': px });
                el('line', { x1: hx, y1: dimY, x2: spec.endX, y2: dimY, class: 'jw-hole-dim', 'stroke-width': px });
                label(`始芯 ${toStart}`, (spec.startX + hx) / 2, dimY + px * 2);
                label(`終芯 ${toEnd}`, (hx + spec.endX) / 2, dimY + px * 2);

                // 調整中：元の位置（点線）と、そこからの移動量
                let originText = '';
                if (spec.originalMm != null) {
                    const ox = xOf(spec.originalMm);
                    el('line', { x1: ox, y1: v.y, x2: ox, y2: v.y + v.height, class: 'jw-hole-orig', 'stroke-width': px, 'stroke-dasharray': `${px} ${px * 2}` });
                    const moved = st.mm - spec.originalMm;
                    originText = `　元の位置から ${moved >= 0 ? '+' : ''}${moved} mm`;
                }

                // 手前（始芯側）で一番近い既存の穴（中心）との間距
                let prev = null;
                for (const ex of spec.existing) if (ex < hx - 1e-6 && (prev == null || ex > prev)) prev = ex;
                let prevText;
                if (prev != null) {
                    const gap = Math.round((hx - prev) * spec.mmPerUnit);
                    prevText = `前の穴から ${gap} mm（中心間）`;
                    const rowY = dimY + px * 22;
                    el('line', { x1: prev, y1: lineY, x2: prev, y2: rowY + px * 4, class: 'jw-hole-gaptick', 'stroke-width': px, 'stroke-dasharray': `${px} ${px * 2}` });
                    el('line', { x1: prev, y1: rowY, x2: hx, y2: rowY, class: 'jw-hole-gap', 'stroke-width': px });
                    label(`前の穴 ${gap}`, (prev + hx) / 2, rowY + px * 2, 'jw-hole-label-gap');
                } else {
                    prevText = '前の穴：なし（始芯側）';
                }
                info = `始芯から ${toStart} mm ／ 終芯まで ${toEnd} mm ／ ${prevText}${originText}`;
            }
            if (status) {
                let html = `<div class="jw-hole-info">${info}</div>`;
                if (st.typed) html += `<div class="jw-hole-typed">始芯からの距離：${st.typed}_ mm（Enter で移動、Esc で消去）</div>`;
                if (st.notice) html += `<div class="jw-hole-notice">${st.notice}</div>`;
                status.innerHTML = html;
            }
        };

        const moveTo = mm => {
            const c = clamp(Math.round(mm));
            st.notice = c !== Math.round(mm) ? `範囲外のため端に合わせました（始芯から ${spec.minMm}～${spec.maxMm} mm）` : null;
            st.mm = c;
            draw();
        };
        const nudge = d => moveTo((st.mm ?? Math.round((spec.minMm + spec.maxMm) / 2)) + d);
        const finish = () => { this.cancel(svg, true); };
        const confirm = () => {
            if (st.mm == null) return;
            const mm = st.mm;
            finish();
            dotNet.invokeMethodAsync('OnHolePlaced', mm);
        };
        const abort = () => { finish(); dotNet.invokeMethodAsync('OnHolePlacementCanceled'); };

        const onMove = e => {
            const x = toSvgX(e);
            if (x == null) return;
            // マウスが実際に動いた（画素が変わった）ときだけ上書きする（キーで調整した値をクリック時のぶれで失わない）
            if (st.lastPx === e.clientX && st.mm != null) return;
            st.lastPx = e.clientX;
            st.notice = null;
            st.mm = clamp(Math.round((x - spec.startX) * spec.mmPerUnit));
            draw();
        };
        const onDown = e => {
            e.preventDefault();
            e.stopPropagation();
            if (e.button === 2) { abort(); return; }
            if (e.button !== 0) return;
            if (st.mm == null) { const x = toSvgX(e); if (x != null) st.mm = clamp(Math.round((x - spec.startX) * spec.mmPerUnit)); }
            confirm();
        };
        const onMenu = e => { e.preventDefault(); e.stopPropagation(); };
        const onWheel = e => { e.preventDefault(); const s = e.ctrlKey ? 10 : 1; nudge(e.deltaY < 0 ? s : -s); };
        const onKey = e => {
            const k = e.key;
            let handled = true;
            if (k === 'ArrowLeft') nudge(e.shiftKey ? -10 : -1);
            else if (k === 'ArrowRight') nudge(e.shiftKey ? 10 : 1);
            else if (k === 'ArrowDown') nudge(e.shiftKey ? -100 : -10);
            else if (k === 'ArrowUp') nudge(e.shiftKey ? 100 : 10);
            else if (k === 'Enter') {
                if (st.typed) { const v = parseInt(st.typed, 10); st.typed = ''; if (!isNaN(v)) moveTo(v); else draw(); }
                else confirm();
            }
            else if (k === 'Escape') { if (st.typed) { st.typed = ''; draw(); } else abort(); }
            else if (k === 'Backspace') { if (st.typed) { st.typed = st.typed.slice(0, -1); draw(); } }
            else if (/^[0-9]$/.test(k)) { if (st.typed.length < 6) { st.typed += k; draw(); } }
            else handled = false;
            if (handled) { e.preventDefault(); e.stopPropagation(); }
        };

        svg.addEventListener('mousemove', onMove);
        svg.addEventListener('mousedown', onDown, true);
        svg.addEventListener('contextmenu', onMenu, true);
        svg.addEventListener('wheel', onWheel, { passive: false });
        window.addEventListener('keydown', onKey, true);
        svg.classList.add('jw-hole-placing');

        svg._jwBeamHole = () => {
            svg.removeEventListener('mousemove', onMove);
            svg.removeEventListener('mousedown', onDown, true);
            svg.removeEventListener('contextmenu', onMenu, true);
            svg.removeEventListener('wheel', onWheel);
            window.removeEventListener('keydown', onKey, true);
            svg.classList.remove('jw-hole-placing');
            g.remove();
            if (status) status.innerHTML = '';
        };
        draw();
    },

    /// 位置決めをやめる（silent＝C# に通知しない）。
    cancel(svg, silent) {
        if (svg && svg._jwBeamHole) {
            const f = svg._jwBeamHole;
            svg._jwBeamHole = null;
            f();
        }
    },
};
