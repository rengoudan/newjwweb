// 3D 表示の共用部品：金物（B・BG）の形、分解表示、全体が入る視点（beam3d.js・building3d.js で使う）。
import * as THREE from '../lib/three/three.module.js';

export const FIT_B = 0xfac775, FIT_BG = 0xf0997b, BOLT = 0x2c2c2a, SHANK = 0x9a9a96, DIM_OPACITY = 0.19;
const UP = new THREE.Vector3(0, 1, 0);

export const material = (color, opacity = 1) =>
    new THREE.MeshLambertMaterial({ color, side: THREE.DoubleSide, transparent: opacity < 1, opacity, depthWrite: opacity >= 1 });

export function setOpacity(m, o) {
    m.opacity = o;
    m.transparent = o < 1;
    m.depthWrite = o >= 1;
    m.needsUpdate = true;
}

/** 直方体の並びを作る。userData はマウス判定用（tip・joint）。 */
export function addBoxes(list, mat, parent, userData) {
    return list.map(b => {
        const m = new THREE.Mesh(new THREE.BoxGeometry(b.sx, b.sy, b.sz), mat);
        m.position.set(b.x, b.y, b.z);
        m.userData = userData;
        parent.add(m);
        return m;
    });
}

/** 1 つの接合（表裏の金物とボルト）。mats はこの接合だけの材質なので、ほかの接合と別に半透明にできる。 */
export function makeJoint(info, parent) {
    const joint = { info, parts: [], bolts: [], mats: [], meshes: [], group: new THREE.Group() };
    parent.add(joint.group);
    const own = color => { const m = material(color); joint.mats.push(m); return m; };
    const boltMat = own(BOLT), shankMat = own(SHANK);
    const cylinder = (dir, length, radius, sides, mat) => {
        const m = new THREE.Mesh(new THREE.CylinderGeometry(radius, radius, length, sides), mat);
        m.quaternion.setFromUnitVectors(UP, dir);
        m.position.copy(dir).multiplyScalar(length / 2);
        m.userData = { tip: info.boltTip, joint };
        joint.meshes.push(m);
        return m;
    };
    for (const p of info.parts) {
        const g = new THREE.Group();
        joint.group.add(g);
        joint.meshes.push(...addBoxes(p.boxes, own(p.kind === 'BG' ? FIT_BG : FIT_B), g, { tip: p.tip, joint }));
        joint.parts.push({ group: g, move: new THREE.Vector3(...p.normal).multiplyScalar(160) });
    }
    for (const b of info.bolts) {
        const out = new THREE.Vector3(...b.out), seat = new THREE.Vector3(...b.seat);
        // 座面を原点にした Group を回して抜き差しする
        const g = new THREE.Group();
        g.position.copy(seat);
        g.add(cylinder(out, b.headH, b.headR, 6, boltMat));
        let shank = null;
        if (b.shank > 0) {
            shank = cylinder(out.clone().negate(), b.shank, 8, 12, shankMat);
            shank.visible = false; // ふだんは部材の中に隠れている
            g.add(shank);
        }
        g.visible = !b.demoOnly;
        joint.group.add(g);
        joint.bolts.push({
            group: g, seat, out, shank, demoOnly: b.demoOnly, dist: b.shank > 0 ? b.shank + 30 : 40,
            move: b.part >= 0 ? joint.parts[b.part].move : new THREE.Vector3(),
        });
    }
    return joint;
}

/**
 * 分解表示（旧版 FittingKit）：金物にマウスを合わせると「ボルトを外す → 金物を離す → 戻す → ボルトを締める」を繰り返す。表示のみ。
 * begin(key)：再生する接合（makeJoint の戻り値）を用意し、ほかを半透明にする。end(joint, key)：元に戻す。
 */
export function createDemo({ status, begin, end }) {
    const CYCLE = 5, TURNS = 3;
    let key = null, demo = null, pending = null, startTimer = 0, leaveTimer = 0, began = 0, phase = '', tip = null;
    const say = text => { if (text !== tip) { tip = text; status(text); } };
    const ease = x => { x = Math.min(1, Math.max(0, x)); return x * x * (3 - 2 * x); };
    const clearTimers = () => { clearTimeout(startTimer); clearTimeout(leaveTimer); startTimer = leaveTimer = 0; pending = null; };
    const pose = (u, s) => {
        for (const p of demo.parts) p.group.position.copy(p.move).multiplyScalar(s);
        for (const b of demo.bolts) {
            b.group.position.copy(b.seat).addScaledVector(b.out, b.dist * u).addScaledVector(b.move, s);
            b.group.quaternion.setFromAxisAngle(b.out, u * TURNS * 2 * Math.PI);
        }
    };
    const stopDemo = () => {
        if (!demo) return;
        pose(0, 0);
        for (const b of demo.bolts) { b.group.visible = !b.demoOnly; if (b.shank) b.shank.visible = false; }
        end(demo, key);
        demo = key = null;
        say(null);
    };
    const start = k => {
        stopDemo();
        clearTimers();
        key = k;
        demo = begin(k);
        for (const b of demo.bolts) { b.group.visible = true; if (b.shank) b.shank.visible = true; }
        began = performance.now();
        phase = '';
    };
    return {
        get active() { return demo !== null; },
        /** k＝マウスの下の接合（無ければ null）、text＝マウスの下の部材の説明。 */
        hover(k, text) {
            if (!demo) say(text);
            if (k && k === key) { clearTimers(); return; }
            if (k) {
                if (pending !== k) { clearTimeout(startTimer); pending = k; startTimer = setTimeout(() => start(k), 300); }
            } else { clearTimeout(startTimer); pending = null; }
            if (demo && !leaveTimer) leaveTimer = setTimeout(() => { leaveTimer = 0; stopDemo(); }, 450);
        },
        /** 回転・移動のドラッグ中は始めも終わりもしない。 */
        hold: clearTimers,
        stop() { clearTimers(); stopDemo(); say(null); },
        tick() {
            if (!demo) return;
            const t = ((performance.now() - began) / 1000) % CYCLE;
            let u, s, name;
            if (t < 1.0) { u = ease(t); s = 0; name = 'ボルトを外す'; }
            else if (t < 1.8) { u = 1; s = ease((t - 1.0) / 0.8); name = '金物を離す'; }
            else if (t < 2.6) { u = 1; s = 1; name = '分解した状態'; }
            else if (t < 3.4) { u = 1; s = 1 - ease((t - 2.6) / 0.8); name = '金物を戻す'; }
            else if (t < 4.4) { u = 1 - ease(t - 3.4); s = 0; name = 'ボルトを締める'; }
            else { u = 0; s = 0; name = '組み上がった状態'; }
            pose(u, s);
            if (name !== phase) {
                phase = name;
                say(`金物の分解表示：${demo.info.title}　${demo.info.kinds}　ボルト ${demo.info.boltCount} 本\n▶ ${name}`);
            }
        },
    };
}

/** box 全体が入る位置へ視点を移す（旧版 ZoomExtents 相当。縦横の狭い方の画角に外接球が収まる距離）。 */
export function fit(camera, controls, box, dir) {
    const center = box.getCenter(new THREE.Vector3());
    const radius = Math.max(box.getBoundingSphere(new THREE.Sphere()).radius, 1);
    const vfov = THREE.MathUtils.degToRad(camera.fov);
    const hfov = 2 * Math.atan(Math.tan(vfov / 2) * camera.aspect);
    const dist = radius / Math.sin(Math.min(vfov, hfov) / 2) * 1.05;
    camera.position.copy(center).addScaledVector(dir.clone().normalize(), -dist);
    camera.near = dist / 1000;
    camera.far = dist * 10;
    camera.updateProjectionMatrix();
    controls.target.copy(center);
    controls.update();
    return radius;
}
