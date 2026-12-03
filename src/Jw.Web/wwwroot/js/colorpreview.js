// 色分布の確認：図面の縮図を canvas に描き、選択中の線色を赤で強調する（旧版 ColorPreviewForm.PreviewPanel）。
// 灰色の全体図はサイズ・表示範囲が変わったときだけ描き直してキャッシュする。ホイールで拡大縮小、ドラッグで移動。
window.jwColorPreview = {
    attach(canvas, drawing) {
        if (!canvas) return;
        this.detach(canvas);
        const st = { drawing, highlight: null, base: null, zoom: 1, panX: 0, panY: 0, drag: null };
        canvas._jwColor = st;

        const ro = new ResizeObserver(() => { st.base = null; draw(); });
        ro.observe(canvas);
        st.dispose = () => ro.disconnect();

        function matrix(w, h) {
            const d = st.drawing;
            if (d.empty || w < 20 || h < 20) return null;
            const m = 12;
            const dw = Math.max(d.maxX - d.minX, 1e-3), dh = Math.max(d.maxY - d.minY, 1e-3);
            const s = Math.min((w - 2 * m) / dw, (h - 2 * m) / dh) * st.zoom;
            const ox = (w - dw * s) / 2 + st.panX, oy = (h - dh * s) / 2 + st.panY;
            // jww は Y 上向き → 画面は Y 下向き
            return { s, tx: x => ox + (x - d.minX) * s, ty: y => oy + (d.maxY - y) * s };
        }

        function paint(ctx, m, pick, stroke, fill, dot, lw) {
            ctx.strokeStyle = stroke; ctx.fillStyle = fill; ctx.lineWidth = lw;
            for (const [key, g] of Object.entries(st.drawing.colors)) {
                if (!pick(+key)) continue;
                ctx.beginPath();
                const l = g.l;
                for (let i = 0; i < l.length; i += 4) {
                    ctx.moveTo(m.tx(l[i]), m.ty(l[i + 1]));
                    ctx.lineTo(m.tx(l[i + 2]), m.ty(l[i + 3]));
                }
                ctx.stroke();
                ctx.beginPath();
                for (const p of g.s) {
                    ctx.moveTo(m.tx(p[0]), m.ty(p[1]));
                    for (let i = 2; i < p.length; i += 2) ctx.lineTo(m.tx(p[i]), m.ty(p[i + 1]));
                    ctx.closePath();
                }
                ctx.fill();
                if (dot > 0) {
                    const t = g.t;
                    for (let i = 0; i < t.length; i += 2) ctx.fillRect(m.tx(t[i]) - dot / 2, m.ty(t[i + 1]) - dot / 2, dot, dot);
                }
            }
        }

        function draw() {
            const dpr = window.devicePixelRatio || 1;
            const w = canvas.clientWidth, h = canvas.clientHeight;
            if (canvas.width !== Math.round(w * dpr) || canvas.height !== Math.round(h * dpr)) {
                canvas.width = Math.round(w * dpr); canvas.height = Math.round(h * dpr); st.base = null;
            }
            const ctx = canvas.getContext('2d');
            ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
            ctx.clearRect(0, 0, w, h);
            const m = matrix(w, h);
            if (!m) {
                ctx.fillStyle = '#888'; ctx.font = '14px sans-serif'; ctx.textAlign = 'center';
                ctx.fillText('表示できる図形がありません', w / 2, h / 2);
                return;
            }
            if (!st.base) {
                st.base = document.createElement('canvas');
                st.base.width = canvas.width; st.base.height = canvas.height;
                const b = st.base.getContext('2d');
                b.setTransform(dpr, 0, 0, dpr, 0, 0);
                b.fillStyle = '#fff'; b.fillRect(0, 0, w, h);
                paint(b, m, () => true, 'rgb(200,200,200)', 'rgb(215,215,215)', 0, 1);
            }
            ctx.setTransform(1, 0, 0, 1, 0, 0);
            ctx.drawImage(st.base, 0, 0);
            ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
            if (st.highlight !== null) paint(ctx, m, c => c === st.highlight, 'red', 'rgba(230,30,30,0.86)', 4, 1.6);
        }
        st.draw = draw;

        canvas.addEventListener('wheel', e => {
            e.preventDefault();
            const r = canvas.getBoundingClientRect();
            const k = e.deltaY > 0 ? 1 / 1.2 : 1.2;
            const z = Math.min(Math.max(st.zoom * k, 1), 200);
            const f = z / st.zoom;
            // カーソル位置を中心に拡大縮小
            const cx = e.clientX - r.left - r.width / 2, cy = e.clientY - r.top - r.height / 2;
            st.panX = cx - (cx - st.panX) * f; st.panY = cy - (cy - st.panY) * f;
            st.zoom = z;
            if (z === 1) { st.panX = 0; st.panY = 0; }
            st.base = null; draw();
        }, { passive: false });
        canvas.addEventListener('pointerdown', e => {
            if (e.button !== 0) return;
            st.drag = { x: e.clientX, y: e.clientY, px: st.panX, py: st.panY };
            canvas.setPointerCapture(e.pointerId);
        });
        canvas.addEventListener('pointermove', e => {
            if (!st.drag) return;
            st.panX = st.drag.px + e.clientX - st.drag.x; st.panY = st.drag.py + e.clientY - st.drag.y;
            st.base = null; draw();
        });
        canvas.addEventListener('pointerup', () => { st.drag = null; });
        canvas.addEventListener('dblclick', () => { st.zoom = 1; st.panX = 0; st.panY = 0; st.base = null; draw(); });

        draw();
    },
    highlight(canvas, color) {
        const st = canvas?._jwColor;
        if (!st) return;
        st.highlight = color;
        st.draw();
    },
    detach(canvas) {
        canvas?._jwColor?.dispose?.();
        if (canvas) canvas._jwColor = null;
    },
};
