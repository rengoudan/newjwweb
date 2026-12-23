// 建物全体の 3D 表示（旧版 JwBeam3D.Building.Building3DView の Web 版）。
// 座標は実寸 mm：X・Y＝平面（図面の向きそのまま）、Z＝鉛直。各階の梁天端を Z＝階番号 ×（階高＋分解距離）に置く。
// 部材が多いので、同じ形（直方体・円柱）は階ごとに InstancedMesh へまとめて描く。
import * as THREE from '../lib/three/three.module.js';
import { OrbitControls } from '../lib/three/OrbitControls.js';
import { CSS2DRenderer, CSS2DObject } from '../lib/three/CSS2DRenderer.js';
import { BOLT, DIM_OPACITY, FIT_B, FIT_BG, createDemo, fit, makeJoint, material, setOpacity } from './fittings3d.js';

const STEEL = [0x2f5597, 0x4f7fc4], POST = 0x0f6e56, BRACE = 0x1d9e75, UNMATCHED = 0xef9f27, NO_UPPER = 0x888780, MARK = 0xe24b4a;
const HOLE = 0xffd600, HOLE_BAD = 0xff2d2d, LINK = 0x534ab7;
const POST_SIZE = 100, BRACE_SIZE = 50, LINK_R = 14, DEFAULT_H = 200;
const MATCHED = 0, NO_MARKS = 1, NO_UPPER_STATE = 2, MISMATCH = 3; // C# の PillarState

const UP = new THREE.Vector3(0, 1, 0);
const v3 = (x, y, z) => new THREE.Vector3(x, y, z);
const noTurn = new THREE.Quaternion();
const boxMatrix = (x, y, z, sx, sy, sz) => new THREE.Matrix4().compose(v3(x, y, z), noTurn, v3(sx, sy, sz));
function rodMatrix(p, q, r) {
    const d = q.clone().sub(p), len = d.length();
    return new THREE.Matrix4().compose(p.clone().add(q).multiplyScalar(0.5), new THREE.Quaternion().setFromUnitVectors(UP, d.divideScalar(len)), v3(r, len, r));
}
const r0 = v => Math.round(v).toString();

/** H 形鋼の 3 つの板（階の座標、梁天端＝0）。 */
function beamBoxes(b) {
    const cx = (b.x0 + b.x1) / 2, cy = (b.y0 + b.y1) / 2, L = b.length;
    const plate = (z, across, h) => b.horizontal ? [cx, cy, z, L, across, h] : [cx, cy, z, across, L, h];
    return [plate(-b.h + b.tf / 2, b.b, b.tf), plate(-b.tf / 2, b.b, b.tf), plate(-b.h / 2, b.tw, b.h - 2 * b.tf)];
}

/**
 * floors：階の部材（BuildingFloor の配列）。layout：下の階から順の置き方（BuildingFloorLayout）。
 * opt：{ height, explode, visible: [階 Id], holes, links, fittings, demo }
 */
export function create(host, floors, layout, opt, dotnet) {
    const width = () => Math.max(host.clientWidth, 100), height = () => Math.max(host.clientHeight, 100);
    const renderer = new THREE.WebGLRenderer({ antialias: true });
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    renderer.setSize(width(), height());
    renderer.setClearColor(0xffffff);
    host.appendChild(renderer.domElement);
    const labels = new CSS2DRenderer();
    labels.setSize(width(), height());
    labels.domElement.className = 'jw-3d-labels';
    host.appendChild(labels.domElement);
    const panel = cls => { const d = document.createElement('div'); d.className = cls; host.appendChild(d); return d; };
    const info = panel('jw-3d-info jw-3d-summary'), tipBox = panel('jw-3d-hover jw-3d-tip');
    tipBox.style.display = 'none';

    const scene = new THREE.Scene();
    scene.add(new THREE.HemisphereLight(0xffffff, 0x8899aa, 1.6));
    const camera = new THREE.PerspectiveCamera(45, width() / height(), 1, 1e6);
    camera.up.set(0, 0, 1);
    camera.add(new THREE.DirectionalLight(0xffffff, 1.4)); // ヘッドライト
    scene.add(camera);
    const controls = new OrbitControls(camera, renderer.domElement);
    controls.mouseButtons = { LEFT: THREE.MOUSE.ROTATE, MIDDLE: THREE.MOUSE.DOLLY, RIGHT: THREE.MOUSE.PAN };

    let dirty = true, radius = 1000, root = null, summary = '', demoText = null;
    let pickables = [];     // マウス判定の対象（InstancedMesh）
    let batches = [];       // 構築過程の対象：{ mesh, marks: [[手順, そこまでの個数]] }
    let extras = [];        // 階名など：{ object, step }
    let steps = [];         // 構築の手順（true＝梁 1 本、false＝その階の残り）
    let mats = [];          // 分解表示で半透明にする材質：{ m, opacity }
    let beamRefs = new Map(), jointRefs = new Map();
    const box = new THREE.Box3();
    // 視点に近い面が欠けず、遠くの面どうしもちらつかない範囲に、奥行きの範囲を合わせる
    const clip = () => {
        const d = camera.position.distanceTo(controls.target);
        camera.near = Math.max(1, d / 200);
        camera.far = d + radius * 6;
        camera.updateProjectionMatrix();
    };
    controls.addEventListener('change', () => { clip(); dirty = true; });

    const unitBox = new THREE.BoxGeometry(1, 1, 1);
    const rods = {};
    const rod = sides => rods[sides] ??= new THREE.CylinderGeometry(1, 1, 1, sides);
    const ball = new THREE.SphereGeometry(1, 12, 8);

    const showInfo = () => { info.textContent = demoText ? summary + '\n\n' + demoText : summary; };
    const showTip = text => { tipBox.textContent = text ?? ''; tipBox.style.display = text ? '' : 'none'; };

    // ---------------- 形を作る ----------------

    /** 同じ形の部材を溜めて、最後に 1 つの InstancedMesh にする。 */
    function batch(parent, geometry, color, { opacity = 1, pick = true } = {}) {
        const items = [], marks = [];
        return {
            add(matrix, ref, tint) { items.push({ matrix, ref, tint }); },
            mark(step) { marks.push([step, items.length]); },
            build() {
                if (!items.length) return null;
                const m = new THREE.MeshLambertMaterial({ color, transparent: opacity < 1, opacity, depthWrite: opacity >= 1 });
                mats.push({ m, opacity });
                const mesh = new THREE.InstancedMesh(geometry, m, items.length);
                items.forEach((it, i) => {
                    mesh.setMatrixAt(i, it.matrix);
                    if (it.tint !== undefined) mesh.setColorAt(i, new THREE.Color(it.tint));
                });
                mesh.computeBoundingSphere(); // 全部を表示した状態の範囲（構築の途中で個数を減らしても使う）
                mesh.frustumCulled = false;
                mesh.userData.refs = items.map(it => it.ref);
                parent.add(mesh);
                if (pick) pickables.push(mesh);
                batches.push({ mesh, marks });
                return mesh;
            },
        };
    }

    function clear() {
        stopBuild(false);
        demo.stop();
        if (root) {
            scene.remove(root);
            root.traverse(o => {
                if (o.isInstancedMesh) { o.material.dispose(); o.dispose(); }
                if (o.isCSS2DObject) o.element.remove();
            });
        }
        pickables = []; batches = []; extras = []; steps = []; mats = [];
        beamRefs = new Map(); jointRefs = new Map();
    }

    function rebuild() {
        clear();
        root = new THREE.Group();
        scene.add(root);
        box.makeEmpty();
        const step = opt.height + Math.max(0, opt.explode), visible = new Set(opt.visible);
        const byId = new Map(floors.map(f => [f.id, f]));
        const ordered = layout.map(l => byId.get(l.id));
        const n = { beam: 0, hole: 0, bad: 0, pillar: 0, miss: 0, mark: 0, link: 0, b: 0, bg: 0, fitMiss: 0 };

        layout.forEach((l, i) => {
            const f = ordered[i];
            if (!f || !visible.has(f.id)) return;
            const up = ordered[i + 1], z = i * step;
            const g = new THREE.Group();
            g.position.set(l.offset.dx, l.offset.dy, z);
            root.add(g);
            const grow = (x, y, zz) => box.expandByPoint(v3(x + l.offset.dx, y + l.offset.dy, z + zz));

            // 梁と穴：1 本ごとに構築の 1 手順
            const steel = batch(g, unitBox, STEEL[i % 2]);
            const holes = batch(g, rod(16), 0xffffff, { pick: false }); // 穴の説明は梁と同じなので、判定は梁だけで足りる
            let minX = Infinity, minY = Infinity;
            for (const b of f.beams) {
                if (b.length < 1) continue;
                const tip = `${f.name}　梁 ${b.code}　${b.size}　長さ ${r0(b.length)}　穴 ${b.holes.length}`
                    + (b.badHoles ? `（⚠ 位置に問題 ${b.badHoles}）` : '') + (b.holeError ? `\n⚠ 穴を表示できません：${b.holeError}` : '');
                const ref = { tip, beam: b, floor: f };
                for (const p of beamBoxes(b)) steel.add(boxMatrix(...p), ref);
                if (opt.holes) for (const h of b.holes) {
                    const p = v3(h[0], h[1], h[2]), q = v3(h[3], h[4], h[5]);
                    if (p.distanceTo(q) > 0) holes.add(rodMatrix(p, q, h[6] / 2), ref, h[7] ? HOLE_BAD : HOLE);
                }
                steps.push(true);
                steel.mark(steps.length);
                holes.mark(steps.length);
                beamRefs.set(f.id + '/' + b.id, ref);
                grow(b.x0, b.y0, -b.h);
                grow(b.x1, b.y1, 0);
                minX = Math.min(minX, b.x0); minY = Math.min(minY, b.y0);
                n.beam++; n.hole += b.holes.length; n.bad += b.badHoles;
            }

            // その階の残り：連接線・金物・柱・叉線の印・階名
            const rest = [];
            const part = (...a) => { const b = batch(...a); rest.push(b); return b; };
            const beamH = f.beams[0]?.h ?? DEFAULT_H;
            if (opt.links && f.links.length) {
                const line = part(g, rod(12), LINK), ends = part(g, ball, LINK);
                for (const k of f.links) {
                    // 棒が梁の下フランジに接するよう、半径の分だけ下げる
                    const p = v3(k.x0, k.y0, -beamH - LINK_R), q = v3(k.x1, k.y1, -beamH - LINK_R), len = p.distanceTo(q);
                    if (len < 1) continue;
                    const ref = { tip: `${f.name}　連接線　長さ ${r0(k.length > 0 ? k.length : len)}\n始点 (${r0(k.x0)}, ${r0(k.y0)})　終点 (${r0(k.x1)}, ${r0(k.y1)})　Z=${r0(z - beamH)}（梁左面）` };
                    line.add(rodMatrix(p, q, LINK_R), ref);
                    for (const e of [p, q]) ends.add(boxMatrix(e.x, e.y, e.z, LINK_R * 2.5, LINK_R * 2.5, LINK_R * 2.5), ref);
                    n.link++;
                }
            }
            n.b += f.bCount; n.bg += f.bgCount;
            if (opt.fittings) {
                n.fitMiss += f.fittingMiss;
                const plates = part(g, unitBox, 0xffffff), bolts = part(g, rod(6), BOLT);
                f.joints.forEach((j, ji) => {
                    const key = f.id + '/' + ji, at = { joint: j, floor: f, group: g };
                    for (const p of j.parts) for (const b of p.boxes)
                        plates.add(boxMatrix(b.x, b.y, b.z, b.sx, b.sy, b.sz), { tip: f.name + '　' + p.tip, joint: key }, p.kind === 'BG' ? FIT_BG : FIT_B);
                    for (const b of j.bolts) {
                        if (b.demoOnly) continue;
                        const s = v3(...b.seat);
                        bolts.add(rodMatrix(s, s.clone().addScaledVector(v3(...b.out), b.headH), b.headR), { tip: j.boltTip, joint: key });
                    }
                    jointRefs.set(key, at);
                });
            }

            // 柱：この階の梁天端 → 上の階の梁の左面
            const upperH = up?.beams[0]?.h ?? DEFAULT_H, top = step - upperH, len = Math.max(top, 1);
            const posts = part(g, unitBox, 0xffffff), braces = part(g, rod(4), 0xffffff);
            const ghostPosts = part(g, unitBox, NO_UPPER, { opacity: 0.56 }), ghostBraces = part(g, rod(4), NO_UPPER, { opacity: 0.56 });
            f.pillars.forEach((p, k) => {
                const st = l.pillarStates[k], ghost = st === NO_UPPER_STATE;
                n.pillar++;
                if (st === MISMATCH) n.miss++;
                const text = { [MATCHED]: '上の階の叉線と一致', [NO_MARKS]: '上の階に叉線なし', [NO_UPPER_STATE]: '上の階なし（階高で仮表示）', [MISMATCH]: '⚠ 上の階の叉線と一致しません' }[st];
                const ref = { tip: `${f.name}　${p.isK ? 'K 柱' : '単柱'} ${p.code}　${text}\n下端 Z=${r0(z)}（梁右面）　上端 Z=${r0(z + top)}（上階梁左面）　柱長 ${r0(top)}` };
                const pc = st === MISMATCH ? UNMATCHED : POST, bc = st === MISMATCH ? UNMATCHED : BRACE;
                const post = (x, y) => (ghost ? ghostPosts : posts).add(boxMatrix(x, y, len / 2, POST_SIZE, POST_SIZE, len), ref, ghost ? undefined : pc);
                post(p.ax, p.ay);
                grow(p.ax, p.ay, len);
                if (!p.isK) return;
                post(p.bx, p.by);
                grow(p.bx, p.by, len);
                const d = Math.hypot(p.bx - p.ax, p.by - p.ay);
                if (d <= POST_SIZE) return;
                // 斜材 2 本：B の上端 → A の中間 → B の下端
                const ux = (p.bx - p.ax) / d * POST_SIZE / 2, uy = (p.by - p.ay) / d * POST_SIZE / 2;
                const mid = v3(p.ax + ux, p.ay + uy, len / 2);
                for (const e of [v3(p.bx - ux, p.by - uy, len - BRACE_SIZE), v3(p.bx - ux, p.by - uy, BRACE_SIZE)])
                    (ghost ? ghostBraces : braces).add(rodMatrix(e, mid, BRACE_SIZE / Math.SQRT2), ref, ghost ? undefined : bc);
            });

            // 上の階の叉線のうち、この階に柱が無いもの
            if (up && visible.has(up.id) && l.missMarks.length) {
                const marks = part(g, unitBox, MARK);
                for (const [x, y] of l.missMarks)
                    marks.add(boxMatrix(x - l.offset.dx, y - l.offset.dy, top - 40, 160, 160, 80), { tip: `${up.name}　叉線（下の階 ${f.name} に対応する柱がありません）` });
                n.mark += l.missMarks.length;
            }

            steps.push(false);
            for (const b of rest) b.mark(steps.length);
            steel.build();
            holes.build();
            rest.forEach(b => b.build());
            if (Number.isFinite(minX)) {
                const div = document.createElement('div');
                div.className = 'jw-b3d-floorlabel';
                div.textContent = f.name;
                const label = new CSS2DObject(div);
                label.position.set(minX - 600, minY - 600, 0);
                g.add(label);
                extras.push({ object: label, step: steps.length });
            }
        });

        summary = [
            `${layout.length} 階　梁 ${n.beam} 本　柱 ${n.pillar} 本　階高 ${r0(opt.height)} mm` + (opt.explode > 0 ? `（分解 +${r0(opt.explode)}）` : ''),
            `連接線 ${n.link} 本` + (opt.links ? '' : '（非表示）'),
            `穴 ${n.hole} 個` + (opt.holes ? '' : '（非表示）') + (n.bad ? `　⚠ 位置に問題のある穴 ${n.bad} 個（赤）` : ''),
            `金物 B ${n.b} 個・BG ${n.bg} 個` + (opt.fittings ? '' : '（非表示）') + (n.fitMiss ? `　⚠ 取り付く梁が見つからない金物 ${n.fitMiss} 個（非表示）` : ''),
            n.miss ? `⚠ 上の階の叉線と一致しない柱 ${n.miss} 本（橙）` : null,
            n.mark ? `⚠ 下の階に柱が無い叉線 ${n.mark} 箇所（赤）` : null,
            '左ドラッグ：回転／右ドラッグ：移動／ホイール：拡大縮小／梁をダブルクリック：梁の画面',
        ].filter(x => x !== null).join('\n');
        showInfo();
        showTip(null);
        dirty = true;
    }

    // ---------------- 分解表示 ----------------

    // 接合の金物と、勝方・敗方の梁（穴込み）を 1 つずつの部品に置き換え、ほかの部材をまとめて半透明にする
    let overlay = null;
    const demo = createDemo({
        status: text => { if (demo?.active || text === null) { demoText = demo?.active ? text : null; showInfo(); } dirty = true; },
        begin(key) {
            const at = jointRefs.get(key);
            const hidden = [];
            const hide = (test) => {
                for (const { mesh } of batches) mesh.userData.refs.forEach((ref, i) => {
                    if (!test(ref)) return;
                    const old = new THREE.Matrix4();
                    mesh.getMatrixAt(i, old);
                    hidden.push({ mesh, i, old });
                    mesh.setMatrixAt(i, new THREE.Matrix4().makeScale(0, 0, 0));
                    mesh.instanceMatrix.needsUpdate = true;
                });
            };
            const beams = at.joint.beamIds.map(id => beamRefs.get(at.floor.id + '/' + id)).filter(Boolean);
            hide(ref => ref.joint === key || beams.includes(ref));
            for (const { m, opacity } of mats) setOpacity(m, opacity * DIM_OPACITY);
            const group = new THREE.Group();
            at.group.add(group);
            const own = [], meshes = [];
            const mat = color => { const m = material(color); own.push(m); return m; };
            const center = v3(...at.joint.center);
            for (const ref of beams) {
                const steel = mat(STEEL[layout.findIndex(l => l.id === at.floor.id) % 2]), hole = mat(HOLE), bad = mat(HOLE_BAD);
                const put = (geometry, m, matrix) => {
                    const o = new THREE.Mesh(geometry, m);
                    o.matrixAutoUpdate = false;
                    o.matrix.copy(matrix);
                    o.userData = { tip: ref.tip, near: center, ref };
                    group.add(o);
                    meshes.push(o);
                };
                for (const b of beamBoxes(ref.beam)) put(unitBox, steel, boxMatrix(...b));
                if (opt.holes) for (const h of ref.beam.holes) put(rod(16), h[7] ? bad : hole, rodMatrix(v3(h[0], h[1], h[2]), v3(h[3], h[4], h[5]), h[6] / 2));
            }
            const joint = makeJoint(at.joint, group);
            meshes.push(...joint.meshes);
            overlay = { key, group, hidden, own, meshes, floor: at.group };
            dirty = true;
            return joint;
        },
        end(joint) {
            for (const { mesh, i, old } of overlay.hidden) { mesh.setMatrixAt(i, old); mesh.instanceMatrix.needsUpdate = true; }
            for (const { m, opacity } of mats) setOpacity(m, opacity);
            overlay.group.removeFromParent();
            joint.meshes.forEach(m => m.geometry.dispose());
            [...overlay.own, ...joint.mats].forEach(m => m.dispose());
            overlay = null;
            dirty = true;
        },
    });

    // ---------------- 構築過程 ----------------

    let build = null, interval = 0.5;
    const total = () => steps.filter(Boolean).length;
    function showUntil(step) {
        for (const { mesh, marks } of batches) {
            let c = 0;
            for (const [s, count] of marks) if (s <= step) c = count;
            mesh.count = c;
        }
        for (const e of extras) e.object.visible = e.step <= step;
        dirty = true;
    }
    /** 梁 1 本（と、続く同じ階の残り）を置く。 */
    function buildTick() {
        let placed = false;
        while (build.next < steps.length && !(placed && steps[build.next])) {
            if (steps[build.next]) { placed = true; build.beams++; }
            build.next++;
        }
        if (build.next >= steps.length) { stopBuild(true); return; }
        showUntil(build.next);
        info.textContent = `構築中　梁 ${build.beams} / ${total()}　（間隔 ${interval.toFixed(1)} 秒）`;
        build.timer = setTimeout(buildTick, interval * 1000);
    }
    function playBuild() {
        if (!steps.length) return;
        demo.stop();
        stopBuild(false);
        resetView();
        build = { next: 0, beams: 0, timer: 0 };
        showUntil(0);
        showTip(null);
        info.textContent = `構築中　梁 0 / ${total()}`;
        build.timer = setTimeout(buildTick, interval * 1000);
        dotnet.invokeMethodAsync('OnBuildState', true);
    }
    function stopBuild(show) {
        if (!build) return;
        clearTimeout(build.timer);
        build = null;
        if (show) { showUntil(Infinity); showInfo(); }
        dotnet.invokeMethodAsync('OnBuildState', false);
    }

    // ---------------- 視点・マウス ----------------

    function resetView() {
        if (box.isEmpty()) return;
        radius = fit(camera, controls, box, v3(-1, 1.4, -0.9));
        clip();
        dirty = true;
    }

    const ray = new THREE.Raycaster(), mouse = new THREE.Vector2();
    const refAt = e => {
        const r = renderer.domElement.getBoundingClientRect();
        mouse.set(((e.clientX - r.left) / r.width) * 2 - 1, -((e.clientY - r.top) / r.height) * 2 + 1);
        ray.setFromCamera(mouse, camera);
        // 分解表示中は、不透明で残した部材を先に見る（手前の半透明の部材に邪魔されない）
        if (overlay) {
            const h = ray.intersectObjects(overlay.meshes.filter(m => m.visible && m.parent.visible), false)[0];
            if (h) {
                const u = h.object.userData;
                const near = u.joint || overlay.floor.worldToLocal(h.point.clone()).distanceTo(u.near) <= 400; // 梁は接合の近くだけ
                return { tip: u.tip, joint: near ? overlay.key : null, beam: u.ref?.beam, floor: u.ref?.floor };
            }
        }
        const h = ray.intersectObjects(pickables, false)[0];
        return h ? h.object.userData.refs[h.instanceId] : null;
    };
    let move = null;
    const onMove = e => { move = e; };
    const onLeave = () => { move = null; showTip(null); demo.stop(); };
    const onDouble = e => {
        const ref = refAt(e);
        if (ref?.beam) { demo.stop(); dotnet.invokeMethodAsync('OnOpenBeam', ref.floor.id, ref.beam.id); }
    };
    renderer.domElement.addEventListener('pointermove', onMove);
    renderer.domElement.addEventListener('pointerleave', onLeave);
    renderer.domElement.addEventListener('dblclick', onDouble);

    let frame = 0;
    const loop = () => {
        frame = requestAnimationFrame(loop);
        if (move) { // 判定は 1 コマに 1 回だけ
            const e = move;
            move = null;
            if (e.buttons) demo.hold();
            else {
                const ref = refAt(e);
                showTip(ref?.tip ?? null);
                if (!build && opt.demo) demo.hover(ref?.joint ?? null, null);
            }
        }
        if (demo.active) { demo.tick(); dirty = true; }
        if (!dirty) return; // 変化がないときは描かない
        dirty = false;
        renderer.render(scene, camera);
        labels.render(scene, camera);
    };
    const resize = new ResizeObserver(() => {
        camera.aspect = width() / height();
        camera.updateProjectionMatrix();
        renderer.setSize(width(), height());
        labels.setSize(width(), height());
        dirty = true;
    });
    resize.observe(host);

    rebuild();
    resetView();
    loop();

    return {
        /** 階の順・位置合わせ・見せ方を反映する（視点は保つ）。 */
        update(newLayout, newOpt) { layout = newLayout; opt = newOpt; rebuild(); },
        /** 梁の操作のあとなど、部材ごと差し替える（視点は保つ）。 */
        replace(newFloors, newLayout, newOpt) { floors = newFloors; layout = newLayout; opt = newOpt; rebuild(); },
        setDemo(on) { opt.demo = on; if (!on) demo.stop(); },
        setInterval(sec) { interval = Math.min(10, Math.max(0.1, sec)); },
        play: playBuild,
        stop() { stopBuild(true); },
        reset: resetView,
        dispose() {
            cancelAnimationFrame(frame);
            resize.disconnect();
            if (build) { clearTimeout(build.timer); build = null; }
            clear();
            renderer.domElement.removeEventListener('pointermove', onMove);
            renderer.domElement.removeEventListener('pointerleave', onLeave);
            renderer.domElement.removeEventListener('dblclick', onDouble);
            controls.dispose();
            [unitBox, ball, ...Object.values(rods)].forEach(g => g.dispose());
            renderer.dispose();
            renderer.forceContextLoss();
            host.replaceChildren();
        },
    };
}
