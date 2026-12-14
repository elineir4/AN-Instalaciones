const instances = new Map();
let libredwgPromise = null;

async function getLibreDwg() {
    if (!libredwgPromise) {
        libredwgPromise = (async () => {
            const mod = await import('https://cdn.jsdelivr.net/npm/@mlightcad/libredwg-web@0.9.0/dist/libredwg-web.js');
            const lib = await mod.LibreDwg.create('https://cdn.jsdelivr.net/npm/@mlightcad/libredwg-web@0.9.0/wasm');
            return { lib, Dwg_File_Type: mod.Dwg_File_Type };
        })().catch((err) => {
            libredwgPromise = null;
            throw err;
        });
    }
    return libredwgPromise;
}

// Paleta AutoCAD ACI principal (adaptada a fondo oscuro y claro)
const ACI_DARK = {
    1: '#ff5c5c', // rojo
    2: '#facc15', // amarillo
    3: '#4ade80', // verde
    4: '#22d3ee', // cian
    5: '#60a5fa', // azul
    6: '#e879f9', // magenta
    7: '#e2e8f0', // blanco / texto principal
    8: '#94a3b8', // gris oscuro
    9: '#cbd5e1', // gris claro
    30: '#fb923c', // naranja
    40: '#fbbf24',
    140: '#38bdf8',
    150: '#818cf8'
};

const ACI_LIGHT = {
    1: '#dc2626',
    2: '#b45309',
    3: '#15803d',
    4: '#0e7490',
    5: '#1d4ed8',
    6: '#a21caf',
    7: '#0f172a',
    8: '#475569',
    9: '#64748b',
    30: '#c2410c',
    40: '#a16207',
    140: '#0369a1',
    150: '#4338ca'
};

function resolveAciColor(colorIndex, darkBg) {
    const palette = darkBg ? ACI_DARK : ACI_LIGHT;
    if (typeof colorIndex === 'number' && colorIndex > 0 && colorIndex < 256) {
        if (palette[colorIndex]) return palette[colorIndex];
        // Mapeo aproximado por rango ACI
        if (colorIndex >= 10 && colorIndex <= 29) return palette[1];
        if (colorIndex >= 30 && colorIndex <= 59) return palette[2];
        if (colorIndex >= 60 && colorIndex <= 119) return palette[3];
        if (colorIndex >= 120 && colorIndex <= 149) return palette[4];
        if (colorIndex >= 150 && colorIndex <= 189) return palette[5];
        if (colorIndex >= 190 && colorIndex <= 249) return palette[6];
        if (colorIndex >= 250) return palette[8];
    }
    return darkBg ? '#e2e8f0' : '#0f172a';
}

function isFiniteNum(v) {
    return typeof v === 'number' && Number.isFinite(v);
}

// Convierte un segmento de LWPOLYLINE con bulge en puntos aproximados de arco
function expandBulgeSegment(p1, p2, bulge) {
    if (!bulge || Math.abs(bulge) < 1e-6) return [p2];
    const dx = p2.x - p1.x;
    const dy = p2.y - p1.y;
    const chord = Math.hypot(dx, dy);
    if (chord < 1e-9) return [p2];

    const theta = 4 * Math.atan(bulge);
    const sinHalf = Math.sin(theta / 2);
    if (Math.abs(sinHalf) < 1e-9) return [p2];
    const radius = Math.abs(chord / (2 * sinHalf));
    const sagitta = (chord / 2) * Math.abs(bulge);
    const apothem = radius - sagitta;

    const midX = (p1.x + p2.x) / 2;
    const midY = (p1.y + p2.y) / 2;
    const nx = -dy / chord;
    const ny = dx / chord;
    const sign = bulge >= 0 ? 1 : -1;
    const distSign = Math.abs(theta) > Math.PI ? -sign : sign;

    const cx = midX + nx * apothem * distSign;
    const cy = midY + ny * apothem * distSign;
    const startAngle = Math.atan2(p1.y - cy, p1.x - cx);
    const steps = Math.max(4, Math.min(24, Math.ceil(Math.abs(theta) / (Math.PI / 12))));

    const pts = [];
    for (let i = 1; i <= steps; i++) {
        const a = startAngle + (theta * i) / steps;
        pts.push({ x: cx + Math.cos(a) * radius, y: cy + Math.sin(a) * radius });
    }
    return pts;
}

function transformPoint(x, y, m) {
    return {
        x: m.a * x + m.c * y + m.tx,
        y: m.b * x + m.d * y + m.ty
    };
}

function multiplyMatrix(parent, tx, ty, sx, sy, rotRad) {
    const cos = Math.cos(rotRad);
    const sin = Math.sin(rotRad);
    const la = cos * sx;
    const lb = sin * sx;
    const lc = -sin * sy;
    const ld = cos * sy;
    return {
        a: parent.a * la + parent.c * lb,
        b: parent.b * la + parent.d * lb,
        c: parent.a * lc + parent.c * ld,
        d: parent.b * lc + parent.d * ld,
        tx: parent.a * tx + parent.c * ty + parent.tx,
        ty: parent.b * tx + parent.d * ty + parent.ty
    };
}

function cleanMText(raw) {
    if (!raw || typeof raw !== 'string') return '';
    return raw
        .replace(/\\P/g, ' ')
        .replace(/\\~+/g, ' ')
        .replace(/\\[A-Za-z][^;]*;/g, '')
        .replace(/[{}]/g, '')
        .trim();
}

function extractDwgEntities(db) {
    const layerColors = new Map();
    const layerEntries = db?.tables?.LAYER?.entries || db?.tables?.layer?.entries || [];
    for (const l of layerEntries) {
        if (l?.name) {
            const ci = l.colorIndex ?? l.color ?? 7;
            layerColors.set(l.name.toLowerCase(), Math.abs(ci));
        }
    }

    const blocks = new Map();
    const blockEntries = db?.tables?.BLOCK_RECORD?.entries || db?.tables?.block_record?.entries || [];
    for (const b of blockEntries) {
        if (b?.name && Array.isArray(b.entities)) {
            blocks.set(b.name.toLowerCase(), b);
        }
    }
    if (db?.blocks && typeof db.blocks === 'object') {
        for (const [k, v] of Object.entries(db.blocks)) {
            if (v && Array.isArray(v.entities)) {
                blocks.set(k.toLowerCase(), v);
            }
        }
    }

    const out = [];
    const identity = { a: 1, b: 0, c: 0, d: 1, tx: 0, ty: 0 };

    const getColorIndex = (e, parentColor) => {
        const ci = e.colorIndex ?? e.color;
        if (typeof ci === 'number' && ci > 0 && ci < 256) return ci;
        if (ci === 0 && parentColor) return parentColor; // ByBlock
        if (e.layer) {
            const lc = layerColors.get(String(e.layer).toLowerCase());
            if (lc) return lc;
        }
        return parentColor || 7;
    };

    const visitList = (list, m, parentColor, depth) => {
        if (!Array.isArray(list) || depth > 8) return;

        for (const e of list) {
            if (!e || !e.type) continue;
            const t = String(e.type).toUpperCase();
            const ci = getColorIndex(e, parentColor);

            if (t === 'LINE') {
                const s = e.startPoint || { x: e.x1, y: e.y1 };
                const end = e.endPoint || { x: e.x2, y: e.y2 };
                if (isFiniteNum(s?.x) && isFiniteNum(s?.y) && isFiniteNum(end?.x) && isFiniteNum(end?.y)) {
                    const p1 = transformPoint(s.x, s.y, m);
                    const p2 = transformPoint(end.x, end.y, m);
                    out.push({ type: 'LINE', x1: p1.x, y1: p1.y, x2: p2.x, y2: p2.y, ci });
                }
            } else if (t === 'LWPOLYLINE' || t === 'POLYLINE' || t === 'POLYLINE2D' || t === 'POLYLINE3D') {
                const verts = e.vertices || e.points || [];
                if (verts.length >= 2) {
                    const pts = [];
                    const closed = !!(e.closed || ((e.flag || 0) & 1) === 1);
                    const first = verts[0];
                    if (isFiniteNum(first?.x) && isFiniteNum(first?.y)) {
                        pts.push(transformPoint(first.x, first.y, m));
                    }
                    for (let i = 0; i < verts.length - 1; i++) {
                        const v1 = verts[i];
                        const v2 = verts[i + 1];
                        if (!isFiniteNum(v1?.x) || !isFiniteNum(v1?.y) || !isFiniteNum(v2?.x) || !isFiniteNum(v2?.y)) continue;
                        const segPts = expandBulgeSegment(v1, v2, v1.bulge || 0);
                        for (const sp of segPts) pts.push(transformPoint(sp.x, sp.y, m));
                    }
                    if (closed && verts.length > 2) {
                        const vLast = verts[verts.length - 1];
                        const vFirst = verts[0];
                        if (isFiniteNum(vLast?.x) && isFiniteNum(vFirst?.x)) {
                            const segPts = expandBulgeSegment(vLast, vFirst, vLast.bulge || 0);
                            for (const sp of segPts) pts.push(transformPoint(sp.x, sp.y, m));
                        }
                    }
                    if (pts.length >= 2) {
                        out.push({ type: 'POLYLINE', points: pts, closed, ci });
                    }
                }
            } else if (t === 'CIRCLE') {
                const c = e.center || { x: e.x1, y: e.y1 };
                const r = e.radius ?? e.r;
                if (isFiniteNum(c?.x) && isFiniteNum(c?.y) && isFiniteNum(r) && r > 0) {
                    const scale = Math.hypot(m.a, m.b);
                    const tc = transformPoint(c.x, c.y, m);
                    out.push({ type: 'CIRCLE', cx: tc.x, cy: tc.y, r: r * scale, ci });
                }
            } else if (t === 'ARC') {
                const c = e.center || { x: e.x1, y: e.y1 };
                const r = e.radius ?? e.r;
                if (isFiniteNum(c?.x) && isFiniteNum(c?.y) && isFiniteNum(r) && r > 0) {
                    // En libredwg-web los ángulos de ARC vienen en radianes
                    let sa = e.startAngle ?? 0;
                    let ea = e.endAngle ?? Math.PI * 2;
                    let sweep = ea - sa;
                    if (sweep <= 0) sweep += Math.PI * 2;
                    const steps = Math.max(8, Math.min(48, Math.ceil(sweep / (Math.PI / 16))));
                    const pts = [];
                    for (let i = 0; i <= steps; i++) {
                        const a = sa + (sweep * i) / steps;
                        pts.push(transformPoint(c.x + Math.cos(a) * r, c.y + Math.sin(a) * r, m));
                    }
                    out.push({ type: 'POLYLINE', points: pts, closed: false, ci });
                }
            } else if (t === 'ELLIPSE') {
                const c = e.center;
                const maj = e.majorAxisEndPoint;
                const ratio = e.axisRatio ?? 1;
                if (c && maj && isFiniteNum(c.x) && isFiniteNum(maj.x)) {
                    const sa = e.startAngle ?? 0;
                    const ea = e.endAngle ?? Math.PI * 2;
                    const rx = Math.hypot(maj.x, maj.y);
                    const ry = rx * ratio;
                    const rot = Math.atan2(maj.y, maj.x);
                    const cosR = Math.cos(rot);
                    const sinR = Math.sin(rot);
                    let sweep = ea - sa;
                    if (sweep <= 0) sweep += Math.PI * 2;
                    const steps = 32;
                    const pts = [];
                    for (let i = 0; i <= steps; i++) {
                        const a = sa + (sweep * i) / steps;
                        const lx = Math.cos(a) * rx;
                        const ly = Math.sin(a) * ry;
                        const wx = c.x + lx * cosR - ly * sinR;
                        const wy = c.y + lx * sinR + ly * cosR;
                        pts.push(transformPoint(wx, wy, m));
                    }
                    out.push({ type: 'POLYLINE', points: pts, closed: false, ci });
                }
            } else if (t === 'SPLINE') {
                const rawPts = (e.fitPoints && e.fitPoints.length >= 2) ? e.fitPoints : (e.controlPoints || []);
                const pts = rawPts
                    .filter(p => isFiniteNum(p?.x) && isFiniteNum(p?.y))
                    .map(p => transformPoint(p.x, p.y, m));
                if (pts.length >= 2) {
                    out.push({ type: 'POLYLINE', points: pts, closed: false, ci });
                }
            } else if (t === 'TEXT' || t === 'MTEXT' || t === 'ATTRIB') {
                const pos = e.startPoint || e.insertionPoint || e.position || { x: e.x1, y: e.y1 };
                const txt = cleanMText(e.text || e.contents || '');
                if (isFiniteNum(pos?.x) && isFiniteNum(pos?.y) && txt) {
                    const tp = transformPoint(pos.x, pos.y, m);
                    const scale = Math.hypot(m.a, m.b);
                    const h = (e.textHeight || e.height || e.r || 10) * scale;
                    out.push({ type: 'TEXT', x: tp.x, y: tp.y, text: txt, h, ci });
                }
            } else if (t === 'INSERT') {
                const name = (e.name || '').toLowerCase();
                const blk = blocks.get(name);
                if (blk && Array.isArray(blk.entities)) {
                    const pt = e.insertionPoint || e.point || { x: 0, y: 0 };
                    const sx = e.xScale ?? e.scale?.x ?? 1;
                    const sy = e.yScale ?? e.scale?.y ?? 1;
                    const rot = e.rotation ?? 0;
                    const bp = blk.basePoint || { x: 0, y: 0 };
                    const childM = multiplyMatrix(m, pt.x - bp.x * sx, pt.y - bp.y * sy, sx, sy, rot);
                    visitList(blk.entities, childM, ci, depth + 1);
                }
            } else if (t === 'SOLID' || t === '3DFACE') {
                const corners = [e.corner1, e.corner2, e.corner3, e.corner4].filter(p => isFiniteNum(p?.x) && isFiniteNum(p?.y));
                if (corners.length >= 3) {
                    const pts = corners.map(p => transformPoint(p.x, p.y, m));
                    out.push({ type: 'POLYLINE', points: pts, closed: true, ci });
                }
            }
            // Nota: HATCH se omite a propósito para evitar bloques sólidos de color que tapan muros y cañerías
        }
    };

    visitList(db?.entities || db?.modelSpace || [], identity, 7, 0);
    return out;
}

function parseDxfText(text) {
    const rawLines = text.replace(/\r\n/g, '\n').replace(/\r/g, '\n').split('\n');
    const pairs = [];
    for (let i = 0; i + 1 < rawLines.length; i += 2) {
        pairs.push({
            code: parseInt(rawLines[i].trim(), 10),
            value: rawLines[i + 1].trim()
        });
    }

    const entities = [];
    let inEntities = false;
    let current = null;
    let inPolyline = false;
    let polyVertices = [];

    const flushCurrent = () => {
        if (!current) return;
        if (current.type === 'LWPOLYLINE' && current._pts.length > 0) {
            entities.push({
                type: 'POLYLINE',
                points: current._pts,
                closed: (current.flags & 1) === 1,
                ci: current.ci || 7
            });
        } else if (current.type !== 'POLYLINE' && current.type !== 'VERTEX' && current.type !== 'SEQEND') {
            entities.push(current);
        }
        current = null;
    };

    for (let i = 0; i < pairs.length; i++) {
        const { code, value } = pairs[i];

        if (code === 2 && value === 'ENTITIES') {
            inEntities = true;
            continue;
        }
        if (inEntities && code === 0 && value === 'ENDSEC') {
            flushCurrent();
            break;
        }
        if (!inEntities) continue;

        if (code === 0) {
            if (value === 'VERTEX' && inPolyline) {
                if (current && current.type === 'VERTEX') {
                    polyVertices.push({ x: current.x || 0, y: current.y || 0 });
                }
                current = { type: 'VERTEX', x: 0, y: 0 };
                continue;
            }
            if (value === 'SEQEND' && inPolyline) {
                if (current && current.type === 'VERTEX') {
                    polyVertices.push({ x: current.x || 0, y: current.y || 0 });
                }
                if (polyVertices.length > 0) {
                    entities.push({ type: 'POLYLINE', points: polyVertices, closed: false, ci: 7 });
                }
                inPolyline = false;
                polyVertices = [];
                current = null;
                continue;
            }

            flushCurrent();

            if (value === 'POLYLINE') {
                inPolyline = true;
                polyVertices = [];
                current = { type: 'POLYLINE' };
            } else if (value === 'LWPOLYLINE') {
                current = { type: 'LWPOLYLINE', _pts: [], _curX: null, flags: 0, ci: 7 };
            } else {
                current = { type: value, ci: 7 };
            }
            continue;
        }

        if (!current) continue;

        if (code === 62) {
            current.ci = parseInt(value, 10) || 7;
        } else if (current.type === 'LWPOLYLINE') {
            if (code === 10) current._curX = parseFloat(value);
            else if (code === 20 && current._curX !== null) {
                current._pts.push({ x: current._curX, y: parseFloat(value) });
                current._curX = null;
            } else if (code === 70) {
                current.flags = parseInt(value, 10) || 0;
            }
        } else if (current.type === 'VERTEX') {
            if (code === 10) current.x = parseFloat(value);
            else if (code === 20) current.y = parseFloat(value);
        } else {
            switch (code) {
                case 1: current.text = value; break;
                case 10: current.x1 = parseFloat(value); break;
                case 20: current.y1 = parseFloat(value); break;
                case 11: current.x2 = parseFloat(value); break;
                case 21: current.y2 = parseFloat(value); break;
                case 40: current.r = parseFloat(value); break;
                case 50: current.startAngle = parseFloat(value); break;
                case 51: current.endAngle = parseFloat(value); break;
            }
        }
    }

    return normalizeDxfEntities(entities);
}

function normalizeDxfEntities(rawEntities) {
    const out = [];
    for (const e of rawEntities) {
        if (!e || !e.type) continue;
        const t = e.type.toUpperCase();
        const ci = e.ci || 7;
        if (t === 'LINE') {
            if (isFiniteNum(e.x1) && isFiniteNum(e.y1) && isFiniteNum(e.x2) && isFiniteNum(e.y2)) {
                out.push({ type: 'LINE', x1: e.x1, y1: e.y1, x2: e.x2, y2: e.y2, ci });
            }
        } else if (t === 'CIRCLE') {
            if (isFiniteNum(e.x1) && isFiniteNum(e.y1) && isFiniteNum(e.r) && e.r > 0) {
                out.push({ type: 'CIRCLE', cx: e.x1, cy: e.y1, r: e.r, ci });
            }
        } else if (t === 'ARC') {
            if (isFiniteNum(e.x1) && isFiniteNum(e.y1) && isFiniteNum(e.r) && e.r > 0) {
                const sa = ((e.startAngle ?? 0) * Math.PI) / 180;
                const ea = ((e.endAngle ?? 360) * Math.PI) / 180;
                let sweep = ea - sa;
                if (sweep <= 0) sweep += Math.PI * 2;
                const steps = Math.max(8, Math.min(48, Math.ceil(sweep / (Math.PI / 16))));
                const pts = [];
                for (let i = 0; i <= steps; i++) {
                    const a = sa + (sweep * i) / steps;
                    pts.push({ x: e.x1 + Math.cos(a) * e.r, y: e.y1 + Math.sin(a) * e.r });
                }
                out.push({ type: 'POLYLINE', points: pts, closed: false, ci });
            }
        } else if (t === 'POLYLINE' || t === 'LWPOLYLINE') {
            const pts = (e.points || []).filter(p => isFiniteNum(p.x) && isFiniteNum(p.y));
            if (pts.length >= 2) {
                out.push({ type: 'POLYLINE', points: pts, closed: !!e.closed, ci });
            }
        } else if (t === 'TEXT' || t === 'MTEXT') {
            const txt = cleanMText(e.text || '');
            if (isFiniteNum(e.x1) && isFiniteNum(e.y1) && txt) {
                out.push({ type: 'TEXT', x: e.x1, y: e.y1, text: txt, h: e.r || 10, ci });
            }
        }
    }
    return out;
}

// Calcula límites enfocando automáticamente el grupo principal de entidades
// (ignora elementos lejanos o dos dibujos separados por kilómetros en AutoCAD)
function computeSmartBounds(entities) {
    const items = [];
    for (const e of entities) {
        let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
        const add = (x, y) => {
            if (!isFiniteNum(x) || !isFiniteNum(y)) return;
            if (x < minX) minX = x;
            if (y < minY) minY = y;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
        };
        if (e.type === 'LINE') {
            add(e.x1, e.y1);
            add(e.x2, e.y2);
        } else if (e.type === 'CIRCLE') {
            add(e.cx - e.r, e.cy - e.r);
            add(e.cx + e.r, e.cy + e.r);
        } else if (e.type === 'POLYLINE') {
            for (const p of e.points) add(p.x, p.y);
        } else if (e.type === 'TEXT') {
            add(e.x, e.y);
        }
        if (Number.isFinite(minX)) {
            items.push({
                minX, minY, maxX, maxY,
                cx: (minX + maxX) / 2,
                cy: (minY + maxY) / 2
            });
        }
    }

    if (items.length === 0) {
        return { minX: 0, minY: 0, maxX: 100, maxY: 100, cx: 50, cy: 50 };
    }

    // Divide iterativamente por huecos vacíos gigantes (> 30% del ancho/alto total)
    // y se queda con el grupo con más elementos CAD
    let cluster = items;
    for (let iter = 0; iter < 6 && cluster.length >= 6; iter++) {
        let splitHappened = false;
        for (const axis of ['cx', 'cy']) {
            const sorted = [...cluster].sort((a, b) => a[axis] - b[axis]);
            const span = sorted[sorted.length - 1][axis] - sorted[0][axis];
            if (span <= 1e-6) continue;

            let maxGap = 0;
            let splitIdx = -1;
            for (let i = 1; i < sorted.length; i++) {
                const gap = sorted[i][axis] - sorted[i - 1][axis];
                if (gap > maxGap) {
                    maxGap = gap;
                    splitIdx = i;
                }
            }

            if (splitIdx > 0 && maxGap > span * 0.30) {
                const left = sorted.slice(0, splitIdx);
                const right = sorted.slice(splitIdx);
                cluster = left.length >= right.length ? left : right;
                splitHappened = true;
            }
        }
        if (!splitHappened) break;
    }

    let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
    for (const it of cluster) {
        if (it.minX < minX) minX = it.minX;
        if (it.minY < minY) minY = it.minY;
        if (it.maxX > maxX) maxX = it.maxX;
        if (it.maxY > maxY) maxY = it.maxY;
    }

    return {
        minX,
        minY,
        maxX,
        maxY,
        cx: (minX + maxX) / 2,
        cy: (minY + maxY) / 2
    };
}

function renderCadCanvas(state) {
    const { canvas, entities, bounds, view, darkBg } = state;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    const dpr = window.devicePixelRatio || 1;
    const w = canvas.clientWidth;
    const h = canvas.clientHeight;
    if (w === 0 || h === 0) return;

    if (canvas.width !== Math.floor(w * dpr) || canvas.height !== Math.floor(h * dpr)) {
        canvas.width = Math.floor(w * dpr);
        canvas.height = Math.floor(h * dpr);
    }

    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.fillStyle = darkBg ? '#0b192c' : '#ffffff';
    ctx.fillRect(0, 0, w, h);

    // Grilla sutil tipo plano / mapa
    ctx.strokeStyle = darkBg ? 'rgba(148, 163, 184, 0.07)' : 'rgba(15, 23, 42, 0.05)';
    ctx.lineWidth = 1;
    const gridStep = 40;
    const offX = ((view.panX % gridStep) + gridStep) % gridStep;
    const offY = ((view.panY % gridStep) + gridStep) % gridStep;
    ctx.beginPath();
    for (let x = offX; x < w; x += gridStep) {
        ctx.moveTo(x, 0);
        ctx.lineTo(x, h);
    }
    for (let y = offY; y < h; y += gridStep) {
        ctx.moveTo(0, y);
        ctx.lineTo(w, y);
    }
    ctx.stroke();

    const cxScreen = w / 2 + view.panX;
    const cyScreen = h / 2 + view.panY;
    const s = view.scale;
    const bcx = bounds.cx;
    const bcy = bounds.cy;

    const toX = (x) => (x - bcx) * s + cxScreen;
    const toY = (y) => -(y - bcy) * s + cyScreen;

    ctx.lineWidth = 1.15;
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';

    let lastColor = '';

    for (const e of entities) {
        const col = resolveAciColor(e.ci, darkBg);
        if (col !== lastColor) {
            ctx.strokeStyle = col;
            ctx.fillStyle = col;
            lastColor = col;
        }

        if (e.type === 'LINE') {
            const x1 = toX(e.x1), y1 = toY(e.y1);
            const x2 = toX(e.x2), y2 = toY(e.y2);
            if ((x1 < -50 && x2 < -50) || (x1 > w + 50 && x2 > w + 50) ||
                (y1 < -50 && y2 < -50) || (y1 > h + 50 && y2 > h + 50)) continue;
            ctx.beginPath();
            ctx.moveTo(x1, y1);
            ctx.lineTo(x2, y2);
            ctx.stroke();
        } else if (e.type === 'CIRCLE') {
            const sx = toX(e.cx), sy = toY(e.cy);
            const sr = Math.max(0.5, e.r * s);
            if (sx + sr < -50 || sx - sr > w + 50 || sy + sr < -50 || sy - sr > h + 50) continue;
            ctx.beginPath();
            ctx.arc(sx, sy, sr, 0, Math.PI * 2);
            ctx.stroke();
        } else if (e.type === 'POLYLINE') {
            ctx.beginPath();
            for (let i = 0; i < e.points.length; i++) {
                const sx = toX(e.points[i].x);
                const sy = toY(e.points[i].y);
                if (i === 0) ctx.moveTo(sx, sy);
                else ctx.lineTo(sx, sy);
            }
            if (e.closed) ctx.closePath();
            ctx.stroke();
        } else if (e.type === 'TEXT') {
            const px = e.h * s;
            if (px >= 5.5 && px <= 90) {
                const sx = toX(e.x), sy = toY(e.y);
                if (sx >= -200 && sx <= w + 200 && sy >= -60 && sy <= h + 60) {
                    ctx.font = `${Math.max(8, Math.min(28, px))}px "Hanken Grotesk", sans-serif`;
                    ctx.fillText(e.text, sx, sy);
                }
            }
        }
    }
}

function renderImageCanvas(state) {
    const { canvas, img, view, darkBg } = state;
    const ctx = canvas.getContext('2d');
    if (!ctx || !img) return;

    const dpr = window.devicePixelRatio || 1;
    const w = canvas.clientWidth;
    const h = canvas.clientHeight;
    if (w === 0 || h === 0) return;

    if (canvas.width !== Math.floor(w * dpr) || canvas.height !== Math.floor(h * dpr)) {
        canvas.width = Math.floor(w * dpr);
        canvas.height = Math.floor(h * dpr);
    }

    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.fillStyle = darkBg ? '#0b192c' : '#f1f5f9';
    ctx.fillRect(0, 0, w, h);

    const drawW = img.naturalWidth * view.scale;
    const drawH = img.naturalHeight * view.scale;
    const x = w / 2 + view.panX - drawW / 2;
    const y = h / 2 + view.panY - drawH / 2;

    ctx.imageSmoothingEnabled = true;
    ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(img, x, y, drawW, drawH);
}

function fitCadToView(state) {
    const w = state.canvas.clientWidth || 800;
    const h = state.canvas.clientHeight || 520;
    const bw = Math.max(1e-6, state.bounds.maxX - state.bounds.minX);
    const bh = Math.max(1e-6, state.bounds.maxY - state.bounds.minY);
    state.baseScale = Math.min((w * 0.86) / bw, (h * 0.86) / bh);
    state.view.scale = state.baseScale;
    state.view.panX = 0;
    state.view.panY = 0;
    renderCadCanvas(state);
}

function fitImageToView(state) {
    const w = state.canvas.clientWidth || 800;
    const h = state.canvas.clientHeight || 520;
    const iw = Math.max(1, state.img.naturalWidth);
    const ih = Math.max(1, state.img.naturalHeight);
    state.baseScale = Math.min((w * 0.92) / iw, (h * 0.92) / ih);
    state.view.scale = state.baseScale;
    state.view.panX = 0;
    state.view.panY = 0;
    renderImageCanvas(state);
}

// Zoom estilo Google Maps: acerca o aleja manteniendo fijo el punto debajo del cursor (mx, my)
function zoomAroundPoint(state, factor, mx, my) {
    const w = state.canvas ? state.canvas.clientWidth : state.host.clientWidth;
    const h = state.canvas ? state.canvas.clientHeight : state.host.clientHeight;
    const minS = (state.baseScale || 1) * 0.001;
    const maxS = (state.baseScale || 1) * 1000;
    const nextScale = Math.max(minS, Math.min(maxS, state.view.scale * factor));
    const ratio = nextScale / state.view.scale;
    if (Math.abs(ratio - 1) < 1e-6) return;

    const dx = mx - w / 2;
    const dy = my - h / 2;
    state.view.panX = dx - (dx - state.view.panX) * ratio;
    state.view.panY = dy - (dy - state.view.panY) * ratio;
    state.view.scale = nextScale;
    state.redraw();
}

function attachMapInteraction(el, state) {
    const onPointerDown = (e) => {
        if (e.button !== 0) return;
        state.dragging = true;
        state.lastX = e.clientX;
        state.lastY = e.clientY;
        el.setPointerCapture(e.pointerId);
    };
    const onPointerMove = (e) => {
        if (!state.dragging) return;
        state.view.panX += e.clientX - state.lastX;
        state.view.panY += e.clientY - state.lastY;
        state.lastX = e.clientX;
        state.lastY = e.clientY;
        state.redraw();
    };
    const onPointerUp = (e) => {
        state.dragging = false;
        try { el.releasePointerCapture(e.pointerId); } catch { }
    };
    const onWheel = (e) => {
        e.preventDefault();
        const rect = el.getBoundingClientRect();
        const mx = e.clientX - rect.left;
        const my = e.clientY - rect.top;
        const factor = e.deltaY < 0 ? 1.22 : 1 / 1.22;
        zoomAroundPoint(state, factor, mx, my);
    };
    const onDblClick = (e) => {
        const rect = el.getBoundingClientRect();
        zoomAroundPoint(state, 1.8, e.clientX - rect.left, e.clientY - rect.top);
    };
    const onResize = () => state.redraw();

    el.addEventListener('pointerdown', onPointerDown);
    el.addEventListener('pointermove', onPointerMove);
    el.addEventListener('pointerup', onPointerUp);
    el.addEventListener('pointercancel', onPointerUp);
    el.addEventListener('wheel', onWheel, { passive: false });
    el.addEventListener('dblclick', onDblClick);
    window.addEventListener('resize', onResize);

    state.cleanup = () => {
        el.removeEventListener('pointerdown', onPointerDown);
        el.removeEventListener('pointermove', onPointerMove);
        el.removeEventListener('pointerup', onPointerUp);
        el.removeEventListener('pointercancel', onPointerUp);
        el.removeEventListener('wheel', onWheel);
        el.removeEventListener('dblclick', onDblClick);
        window.removeEventListener('resize', onResize);
    };
}

export async function initPlanoViewer(hostId, url, extension) {
    disposePlanoViewer(hostId);

    const host = document.getElementById(hostId);
    if (!host) return { ok: false, message: 'No se encontró el contenedor del visor.' };
    host.innerHTML = '';

    try {
        const resp = await fetch(url, { credentials: 'include' });
        if (!resp.ok) {
            return { ok: false, message: `No se pudo obtener el plano (HTTP ${resp.status}).` };
        }

        const ext = (extension || '').toLowerCase().replace(/^\./, '');

        // 1. PDF: visor nativo del navegador en iframe
        if (ext === 'pdf') {
            const buffer = await resp.arrayBuffer();
            const blob = new Blob([buffer], { type: 'application/pdf' });
            const objectUrl = URL.createObjectURL(blob);

            const iframe = document.createElement('iframe');
            iframe.src = objectUrl;
            iframe.className = 'trb-viewer-pdf';
            iframe.title = 'Visor de plano PDF';
            host.appendChild(iframe);

            instances.set(hostId, {
                mode: 'pdf',
                host,
                objectUrl,
                cleanup: () => {
                    try { URL.revokeObjectURL(objectUrl); } catch { }
                }
            });
            return { ok: true, count: 0, mode: 'pdf' };
        }

        // 2. Imágenes (JPG / JPEG / PNG / WEBP): visor interactivo tipo mapa
        if (ext === 'jpg' || ext === 'jpeg' || ext === 'png' || ext === 'webp') {
            const mime = ext === 'png' ? 'image/png' : ext === 'webp' ? 'image/webp' : 'image/jpeg';
            const buffer = await resp.arrayBuffer();
            const blob = new Blob([buffer], { type: mime });
            const objectUrl = URL.createObjectURL(blob);

            const img = await new Promise((resolve, reject) => {
                const image = new Image();
                image.onload = () => resolve(image);
                image.onerror = () => reject(new Error('No se pudo cargar la imagen del plano.'));
                image.src = objectUrl;
            });

            const canvas = document.createElement('canvas');
            canvas.className = 'trb-viewer-canvas';
            host.appendChild(canvas);

            const state = {
                mode: 'image',
                host,
                canvas,
                img,
                objectUrl,
                darkBg: true,
                baseScale: 1,
                view: { scale: 1, panX: 0, panY: 0 },
                dragging: false,
                lastX: 0,
                lastY: 0,
                redraw: null
            };
            state.redraw = () => renderImageCanvas(state);

            attachMapInteraction(canvas, state);
            const origCleanup = state.cleanup;
            state.cleanup = () => {
                origCleanup?.();
                try { URL.revokeObjectURL(objectUrl); } catch { }
            };

            instances.set(hostId, state);
            fitImageToView(state);
            return { ok: true, count: 0, mode: 'image' };
        }

        // 3. DXF: motor Canvas interactivo tipo mapa
        if (ext === 'dxf') {
            const text = await resp.text();
            const entities = parseDxfText(text);
            if (!entities || entities.length === 0) {
                return { ok: false, message: 'El archivo .DXF no contiene entidades 2D visibles.' };
            }

            const canvas = document.createElement('canvas');
            canvas.className = 'trb-viewer-canvas';
            host.appendChild(canvas);

            const bounds = computeSmartBounds(entities);
            const state = {
                mode: 'canvas',
                host,
                canvas,
                entities,
                darkBg: true,
                bounds,
                baseScale: 1,
                view: { scale: 1, panX: 0, panY: 0 },
                dragging: false,
                lastX: 0,
                lastY: 0,
                redraw: null
            };
            state.redraw = () => renderCadCanvas(state);

            attachMapInteraction(canvas, state);
            instances.set(hostId, state);
            fitCadToView(state);
            return { ok: true, count: entities.length, mode: 'canvas' };
        }

        // 4. DWG: decodificación con LibreDWG WASM + renderizado Canvas 2D nítido tipo mapa
        const buffer = await resp.arrayBuffer();
        const bytes = new Uint8Array(buffer);
        const { lib, Dwg_File_Type } = await getLibreDwg();
        const dwg = lib.dwg_read_data(bytes, Dwg_File_Type.DWG);
        if (!dwg) {
            return { ok: false, message: 'No se pudo decodificar este archivo .DWG en el navegador.' };
        }

        const db = lib.convert(dwg);
        const entities = extractDwgEntities(db);
        try { lib.dwg_free(dwg); } catch { }

        if (!entities || entities.length === 0) {
            return { ok: false, message: 'No se encontraron líneas o elementos 2D visibles en este archivo .DWG.' };
        }

        const canvas = document.createElement('canvas');
        canvas.className = 'trb-viewer-canvas';
        host.appendChild(canvas);

        const bounds = computeSmartBounds(entities);
        const state = {
            mode: 'canvas',
            host,
            canvas,
            entities,
            darkBg: true,
            bounds,
            baseScale: 1,
            view: { scale: 1, panX: 0, panY: 0 },
            dragging: false,
            lastX: 0,
            lastY: 0,
            redraw: null
        };
        state.redraw = () => renderCadCanvas(state);

        attachMapInteraction(canvas, state);
        instances.set(hostId, state);
        fitCadToView(state);

        return { ok: true, count: entities.length, mode: 'canvas' };
    } catch (err) {
        return {
            ok: false,
            message: `No se pudo renderizar la vista previa (${err?.message || 'error desconocido'}).`
        };
    }
}

export function zoomPlano(hostId, factor) {
    const state = instances.get(hostId);
    if (!state || state.mode === 'pdf') return;
    const w = state.canvas ? state.canvas.clientWidth : state.host.clientWidth;
    const h = state.canvas ? state.canvas.clientHeight : state.host.clientHeight;
    zoomAroundPoint(state, factor, w / 2, h / 2);
}

export function resetPlano(hostId) {
    const state = instances.get(hostId);
    if (!state || state.mode === 'pdf') return;
    if (state.mode === 'image') fitImageToView(state);
    else fitCadToView(state);
}

export function toggleFondoPlano(hostId) {
    const state = instances.get(hostId);
    if (!state || state.mode === 'pdf') return;
    state.darkBg = !state.darkBg;
    state.redraw();
}

export function disposePlanoViewer(hostId) {
    const state = instances.get(hostId);
    if (state) {
        state.cleanup?.();
        if (state.host) state.host.innerHTML = '';
        instances.delete(hostId);
    }
}
