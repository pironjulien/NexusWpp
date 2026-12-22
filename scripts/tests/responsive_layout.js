// Test-only boundary data. This file is never packaged with the application.
window.layoutFixture = function (test) {
    window.layoutExpectedDpr = test.dpr;
    const full = test.hardware !== 'minimal';
    const igpu = ['full', 'dual-gpu', 'integrated'].includes(test.hardware);
    const npu = ['full', 'npu-only'].includes(test.hardware);
    const dgpu = ['full', 'dual-gpu', 'minimal'].includes(test.hardware);
    window.layoutExpectedCards = 4 + Number(igpu) + Number(npu) + Number(dgpu);
    const planNames = ['Utilisation normale', 'Économies d’énergie', 'Performances élevées', 'Performances optimales', 'Mode Dev'];
    const stats = {
        cpu: { utilization: 48, temp: 65, pCoreUtilization: 62, eCoreUtilization: 21, cores: 24, name: 'Intel Core Ultra 9 285K', freqGhz: 5.7, threads: 5462, logical: 24 },
        igpu: { utilization: 35, detected: igpu, hybrid: true, name: 'Intel(R) Graphics', usedMb: 2048, totalMb: 32768, dedicatedUsedMb: 96, dedicatedTotalMb: 128, sharedUsedMb: 1952, sharedTotalMb: 32640, decodeUtil: 24, encodeUtil: 12, topProcess: { name: 'msedgewebview2', pct: 30 } },
        npu: { utilization: 68, detected: npu, name: 'Intel AI Boost', usedMb: 2048, totalMb: 32768, topProcess: { name: 'WindowsStudioEffects', pct: 42 } },
        gpu: { utilization: 73, detected: dgpu, fanPct: 64, name: 'NVIDIA GeForce RTX 5090', temp: 76, powerW: 575, coreClock: 2875, memoryClock: 15001, topProcess: { name: 'Cyberpunk2077', pct: 71 } },
        vram: { usedMb: 24576, totalMb: 32768 },
        ram: { utilization: 72, totalGb: 128, usedMb: 94310, usedGb: '92.1', availableGb: '35.8', compressedMb: 1536, speedMts: 6400, type: 'DDR5', modules: 4 },
        disk: { name: 'Samsung SSD 990 PRO 4TB', drive: 'C:', utilization: 58, storagePercent: 65, freeGb: 1234.5, totalGb: 3725.9, readMb: 7250.5, writeMb: 6300.4, responseTimeMs: 12.6, temp: 48, rotational: false },
        network: { name: 'Realtek Gaming 2.5GbE Family Controller', type: 'Ethernet', lan: 32768, wifi: 262144, linkSpeedMbps: 2500 },
        motherboard: 'ASUSTeK ROG MAXIMUS Z890 HERO',
        battery: test.battery || { present: full, percent: 100, ac: true, rateW: null, minutesLeft: -1 },
        energySaver: test.energySaver === true,
        topProcesses: [{ Name: 'ApplicationFrameHost', CpuPercent: 19 }],
        topRamProcess: { name: 'ApplicationFrameHost', ramMb: 12288 },
        topRamAverage: { name: 'Cyberpunk2077', ramMb: 18432 },
        totalProcesses: 456, ping: 124,
        powerPlans: planNames.slice(0, test.plans || 4).map((name, index) => ({ name, guid: 'layout-test-' + index, active: index === 0 }))
    };
    // One card per fixed disk: the system disk, then simulated extra disks (SSD, hard disk).
    const extraDisks = [
        { name: 'WD_BLACK SN850X 2000GB', drive: 'D:', utilization: 12, storagePercent: 48, freeGb: 970.2, totalGb: 1863, readMb: '35.2', writeMb: '4.1', responseTimeMs: 0.4, temp: 41, rotational: false },
        { name: 'ST8000DM004-2U9188', drive: 'E: F:', utilization: 3, storagePercent: 91, freeGb: 670.6, totalGb: 7452, readMb: '0.0', writeMb: '0.0', responseTimeMs: 8.2, temp: 36, rotational: true },
        { name: 'Crucial T705 4TB', drive: 'G:', utilization: 0, storagePercent: 7, freeGb: 3466.3, totalGb: 3726, readMb: '0.0', writeMb: '0.0', responseTimeMs: 0, temp: -1, rotational: false }];
    // A storage tower: more of the same, one per letter.
    for (let index = 0; extraDisks.length < 7; index++) extraDisks.push({ ...extraDisks[index], drive: 'HIJK'[index] + ':' });
    stats.disks = [stats.disk, ...extraDisks.slice(0, Math.max(0, (test.disks || 1) - 1))];
    if (test.longNames) {
        const names = ['Western Digital Ultrastar DC HC560 Enterprise', 'Samsung SSD 9100 PRO with Heatsink', 'KINGSTON FURY Renegade G5 NVMe',
            'Samsung SSD 990 PRO 2TB', 'WD_BLACK SN850X 2000GB'];
        stats.disks = stats.disks.map((disk, index) => ({ ...disk, name: names[index % names.length] }));
        stats.disk = stats.disks[0];
    }
    window.layoutExpectedExtraDisks = stats.disks.length - 1;
    // Both forms of the CPU card: with an ACPI thermal zone and without one.
    stats.sources = { cpuTemperature: { status: ['full', 'dual-gpu'].includes(test.hardware) ? 'fresh' : 'unavailable' } };
    if (!['full', 'dual-gpu'].includes(test.hardware)) stats.cpu.temp = -1;
    if (test.state === 'high') {
        for (const key of ['cpu','igpu','npu','gpu','ram']) stats[key].utilization = 96;
    } else if (test.state === 'asleep') {
        Object.assign(stats.sources, { nvidia: { status: 'asleep' } });
        stats.gpu.utilization = 0;
        stats.gpu.temp = stats.gpu.powerW = stats.gpu.memoryClock = stats.gpu.coreClock = stats.gpu.fanPct = -1;
    } else if (test.state === 'stale') {
        Object.assign(stats.sources, { nvidia: { status: 'stale' }, windowsGpu: { status: 'stale' } });
        stats.gpu.temp = stats.gpu.powerW = stats.gpu.memoryClock = -1;
        // Host readings unreadable this tick are the number -1: the page holds the last value, never shows -1.
        stats.disk.readMb = stats.disk.writeMb = stats.disk.responseTimeMs = -1;
        stats.network.lan = stats.network.wifi = -1;
        stats.totalProcesses = stats.cpu.threads = -1;
    }
    updateDOM(stats);
    // Multi-monitor topologies: the host's LAYOUT rectangle (window pixels; the fixture uses CSS pixels).
    applyHostLayout(test.layout || null);
    window.layoutExpectedRect = test.layout ? { left: test.layout.primary.x, top: test.layout.primary.y,
        right: test.layout.primary.x + test.layout.primary.w, bottom: test.layout.primary.y + test.layout.primary.h } : null;
    if (typeof loadAlerts !== 'undefined') {
        loadAlerts.forEach(alert => alert.reset());
        updateLoadAlerts(stats, 1000);
        updateLoadAlerts(stats, 6000);
        refreshTelemetryFreshness(true);
    }
    // Settle telemetry transitions in this static boundary-data snapshot.
    document.getAnimations().filter(animation => animation instanceof CSSTransition).forEach(animation => animation.finish());
    if (typeof finishRingTweens === 'function') finishRingTweens();
    setRuntimeSuspended(true);
};

window.inspectLayout = function () {
    const issues = [];
    // A status badge kept only for screen readers (clipped to nothing) is not on screen.
    const visible = element => element.getClientRects().length > 0 && getComputedStyle(element).visibility !== 'hidden'
        && getComputedStyle(element).clip !== 'rect(0px, 0px, 0px, 0px)';
    const rect = element => element.getBoundingClientRect();
    const name = element => element.id || element.className;
    const inside = (a, b, tolerance = 1.5) => a.left >= b.left - tolerance && a.top >= b.top - tolerance && a.right <= b.right + tolerance && a.bottom <= b.bottom + tolerance;
    const screenArea = { left: 0, top: 0, right: innerWidth, bottom: innerHeight };
    // The cockpit lives on the primary monitor; the background spans the whole window.
    const viewport = window.layoutExpectedRect || screenArea;
    const dashboard = rect(document.querySelector('.dashboard'));
    // Room for desktop icon labels above and a 48 CSS px taskbar plus clearance below.
    if (dashboard.top - viewport.top < 96 - 1 || viewport.bottom - dashboard.bottom < 60 - 1) issues.push('missing desktop icon/taskbar safe area');
    if (!inside(dashboard, viewport)) issues.push('dashboard outside the primary monitor');
    const background = rect(document.querySelector('.cosmos-bg'));
    if (Math.abs(background.left) > 1 || Math.abs(background.top) > 1 || Math.abs(background.right - innerWidth) > 1 || Math.abs(background.bottom - innerHeight) > 1) issues.push('background does not cover every monitor');
    // Wide three-column layout: the center panel (clock, radar, buttons) sits on the monitor's vertical middle.
    const workspace = document.querySelector('.workspace');
    if (getComputedStyle(workspace).gridTemplateColumns.split(' ').length === 3) {
        const middle = rect(document.querySelector('.column-center'));
        if (Math.abs(middle.left + middle.width / 2 - (viewport.left + viewport.right) / 2) > 1) issues.push('center panel off the screen middle');
    }
    const cards = [...document.querySelectorAll('.gauge-card, .column-center')].filter(visible);
    // Extra disk cards need a frame of at least 500 x 460 CSS px (style.css).
    const frame = rect(document.querySelector('.layout-frame'));
    const extraDisks = frame.width > 500 && frame.height > 460 ? (window.layoutExpectedExtraDisks || 0) : 0;
    if (cards.length !== window.layoutExpectedCards + 1 + extraDisks) issues.push('missing hardware cards');
    // Disk cards drop readings where they do not fit, and only there: nothing overlaps, and with the rules that hide them
    // taken away, one of the cards at least (they all have the same size, not the same title) must really be too small.
    const diskCards = cards.filter(card => card.closest('.disk-row'));
    const crowded = card => {
        const shown = [...card.querySelectorAll('.sub-metric')].filter(visible).map(rect);
        const fixed = [card.querySelector('.card-heading'), card.querySelector('.gauge-container')].map(rect);
        return shown.some(a => a.bottom > rect(card).bottom + 1 || fixed.some(b =>
            Math.min(a.right, b.right) - Math.max(a.left, b.left) > 1 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 1));
    };
    for (const card of diskCards) if (crowded(card)) issues.push(name(card) + ': readings over the title, the dial or the edge');
    const reduced = diskCards.filter(card => [...card.querySelectorAll('.sub-metric')].filter(visible).length < 4);
    if (reduced.length) {
        const sheet = [...document.styleSheets].find(sheet => (sheet.href || '').includes('style.css'));
        const removed = [];
        for (let i = sheet.cssRules.length - 1; i >= 0; i--) {
            const text = sheet.cssRules[i].cssText;
            if (text.startsWith('@container gauge') && text.includes('.disk-row')) { removed.push([i, text]); sheet.deleteRule(i); }
        }
        if (!removed.length) issues.push('disk card rules not found');
        if (!diskCards.some(crowded)) issues.push('disk cards: readings hidden though they fit in every card');
        for (const [index, text] of removed.reverse()) sheet.insertRule(text, index);
    }
    // A disk title keeps its temperature, and loses words only where the whole name would run over the readings.
    for (const card of cards.filter(card => card.matches('.disk-row > .gauge-card'))) {
        const title = card.querySelector('.gauge-label');
        if (!title.textContent.endsWith(title.dataset.suffix)) issues.push(name(title) + ': temperature cut');
        if (!title.dataset.cut) continue;
        const text = title.textContent;
        title.textContent = title.dataset.fitText;
        if (!crowded(card)) issues.push(name(title) + ': name cut though it fits');
        title.textContent = text;
        if (crowded(card)) issues.push(name(title) + ': name still over the readings');
    }
    for (const element of cards) {
        if (!inside(rect(element), viewport)) issues.push(name(element) + ': outside viewport');
    }
    for (const element of document.querySelectorAll('.gauge-label, .critical-alert, .settings-button, .gauge-container, .gauge-value, .sub-metric, .sub-metric .lbl, .sub-metric .val, .sub-progress-container, .clock-time, .clock-date, .clock-mb, .clock-battery, .remote-btn, .btn-lbl, #physics-canvas')) {
        if (!visible(element)) continue;
        const bounds = rect(element);
        if (!inside(bounds, viewport)) issues.push(name(element) + ': outside viewport');
        for (let parent = element.parentElement; parent && parent !== document.body; parent = parent.parentElement) {
            if (/(hidden|clip|auto|scroll)/.test(getComputedStyle(parent).overflow) && !inside(bounds, rect(parent))) {
                issues.push(name(element) + ': clipped by ' + name(parent));
                break;
            }
        }
        if (element.matches('.gauge-label, .critical-alert, .settings-button, .sub-metric .lbl, .sub-metric .val, .btn-lbl, .clock-date, .clock-mb, .clock-battery')) {
            const range = document.createRange();
            range.selectNodeContents(element);
            for (const line of range.getClientRects()) {
                if (!inside(line, bounds, 2)) { issues.push(name(element) + ': text overflow'); break; }
            }
        }
        // A plan name wraps between words, never inside one ("PERFORMANCE / S OPTIMALES"), unless the
        // button is too narrow even at the 8 px floor of fitPowerPlanLabels (tiny windows).
        if (element.matches('.btn-lbl') && element.firstChild && parseFloat(getComputedStyle(element).fontSize) > 8) {
            const text = element.firstChild;
            for (const match of text.data.matchAll(/\S+/g)) {
                const word = document.createRange();
                word.setStart(text, match.index);
                word.setEnd(text, match.index + match[0].length);
                if (new Set([...word.getClientRects()].map(line => Math.round(line.top))).size > 1) {
                    issues.push(name(element) + ': word split ' + match[0]);
                    break;
                }
            }
        }
        if (element.matches('.gauge-container')) {
            if (Math.abs(bounds.width - bounds.height) > 1.5) issues.push(name(element) + ': distorted gauge');
            if (bounds.width < 30 || bounds.height < 30) issues.push(name(element) + ': unreadable gauge');
        }
        if (element.matches('.gauge-value') && !inside(bounds, rect(element.closest('.gauge-slot')))) issues.push(name(element) + ': outside gauge slot');
        if (element.matches('.sub-metric .val, .gauge-value') && /(^|[\s(\/])-\d/.test(element.textContent)) issues.push(name(element) + ': unavailable reading shown as a negative number');
        // A reading always stays on one line (long values are simulated: 8 TB disk, 128 GB RAM).
        if (element.matches('.sub-metric .val')) {
            const range = document.createRange();
            range.selectNodeContents(element);
            if (new Set([...range.getClientRects()].map(line => Math.round(line.top))).size > 1) issues.push(name(element) + ': reading wraps');
        }
    }
    // Every card title has the same size (the iGPU and NPU titles used to be smaller).
    const titleSizes = new Set([...document.querySelectorAll('.gauge-card .gauge-label')].filter(visible).map(title => getComputedStyle(title).fontSize).filter(size => size !== '0px')); // 0: short title of a narrow disk card
    if (titleSizes.size > 1) issues.push('card titles differ in size: ' + [...titleSizes].join(', '));
    for (const card of cards.filter(card => card.matches('.gauge-card'))) {
        const badge = card.querySelector('.critical-alert');
        if (!badge || !visible(badge)) continue;
        const a = rect(badge);
        for (const other of card.querySelectorAll('.gauge-label,.gauge-container,.sub-metric')) {
            const b = rect(other);
            if (Math.min(a.right,b.right)-Math.max(a.left,b.left)>1 && Math.min(a.bottom,b.bottom)-Math.max(a.top,b.top)>1) issues.push(name(card)+': status overlaps '+name(other));
        }
    }
    for (let i = 0; i < cards.length; i++) for (let j = i + 1; j < cards.length; j++) {
        const a = rect(cards[i]), b = rect(cards[j]);
        if (Math.min(a.right, b.right) - Math.max(a.left, b.left) > 2 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 2) issues.push(name(cards[i]) + ': overlaps ' + name(cards[j]));
    }
    const nodes = telemetryNodeList.filter(node => node.visible !== false);
    const center = telemetryNodes.npu;
    const orbitNodes = nodes.filter(node => node !== center);
    // One node per card, every disk included.
    if (orbitNodes.length !== window.layoutExpectedCards + (window.layoutExpectedExtraDisks || 0)) issues.push('radar: missing hardware nodes');
    const radius = getTelemetryLayout().orbitRadius;
    const near = (a, b) => Math.abs(a - b) < 0.01;
    if (!near(telemetryNodes.net.x, center.x) || !near(telemetryNodes.net.y, center.y - radius)) {
        issues.push('radar: network is not directly above center');
    }
    const angles = orbitNodes.map(node => Math.atan2(node.y - center.y, node.x - center.x)).sort((a, b) => a - b);
    for (let i = 0; i < angles.length; i++) {
        const next = i + 1 < angles.length ? angles[i + 1] : angles[0] + 2 * Math.PI;
        if (Math.abs(next - angles[i] - 2 * Math.PI / angles.length) > 0.0001) issues.push('radar: uneven angular spacing');
    }
    for (const node of orbitNodes) {
        if (!near(Math.hypot(node.x - center.x, node.y - center.y), radius)) issues.push('radar: uneven orbit radius');
        if (!orbitNodes.some(other => near(other.x, 2 * center.x - node.x) && near(other.y, node.y))) {
            issues.push('radar: asymmetric node ' + node.label);
        }
    }
    for (const node of nodes) {
        const bounds = { left: node.x - node.radius - 12, top: node.y - node.radius - 12,
            right: node.x + node.radius + 12, bottom: node.y + node.radius + (node === telemetryNodes.npu ? 12 : 38) };
        if (!inside(bounds, { left: 0, top: 0, right: width, bottom: height })) issues.push('radar: clipped ' + node.label);
    }
    // A cached canvas (radar background, node bodies) is either copied pixel for pixel or filtered from a
    // source that stops one texel inside it: a filter at the edge reads past the image, into leftover GPU
    // memory (coloured dashes at the right edge of the radar at 2560 x 1440 and 125 %).
    const draws = [];
    ctx.drawImage = function (image, ...args) {
        if (image instanceof HTMLCanvasElement) draws.push({ image, args, matrix: ctx.getTransform() });
        return CanvasRenderingContext2D.prototype.drawImage.call(this, image, ...args);
    };
    try { updatePhysics(0, true); } finally { delete ctx.drawImage; }
    if (!draws.length) issues.push('radar: no cached canvas drawn');
    for (const { image, args, matrix } of draws) {
        const [sx, sy, sw, sh] = args.length === 8 ? args : [0, 0, image.width, image.height];
        const [dx, dy, dw, dh] = args.length === 8 ? args.slice(4) : args.length === 4 ? args : [args[0], args[1], sw, sh];
        const whole = value => Math.abs(value - Math.round(value)) < 1e-6;
        const copied = matrix.b === 0 && matrix.c === 0 && whole(matrix.a * dw - sw) && Math.round(matrix.a * dw) === sw
            && Math.round(matrix.d * dh) === sh && whole(matrix.d * dh) && whole(matrix.e + matrix.a * dx) && whole(matrix.f + matrix.d * dy);
        const inset = sx >= 1 && sy >= 1 && sx + sw <= image.width - 1 && sy + sh <= image.height - 1;
        if (!copied && !inset) { issues.push('radar: filtered cache reads past its edge'); break; }
    }
    const canvasBounds = rect(canvas);
    const node = telemetryNodes.cpu;
    canvas.dispatchEvent(new MouseEvent('mousedown', { clientX: canvasBounds.left + node.x * canvasBounds.width / width,
        clientY: canvasBounds.top + node.y * canvasBounds.height / height, bubbles: true }));
    if (mouse.grabbedNode !== node) issues.push('radar: scaled pointer missed node');
    window.dispatchEvent(new MouseEvent('mouseup', { bubbles: true }));
    if (innerWidth !== screen.width || Math.abs(devicePixelRatio - window.layoutExpectedDpr) > .01) issues.push('unexpected emulation metrics');
    if (!runtimeSuspended || canvasFrameTimer || canvasAnimationFrame) issues.push('resize restarted paused animation');
    return { issues: [...new Set(issues)], viewport: { width: innerWidth, height: innerHeight, dpr: devicePixelRatio },
        desktopInsets: { top: dashboard.top - viewport.top, bottom: viewport.bottom - dashboard.bottom },
        cards: cards.map(element => ({ id: name(element), bounds: rect(element).toJSON() })),
        remoteBounds: rect(document.querySelector('.remote-sub-panel')).toJSON(),
        overflowDetails: issues.length ? [...document.querySelectorAll('#gpu-card, #ssd-card, #gpu-card > *, #ssd-card > *, #gpu-card .sub-progress-container, #ssd-card .sub-metric')].filter(visible).map(element => ({
            id: name(element), bounds: rect(element).toJSON(), rows: getComputedStyle(element).gridTemplateRows,
            fontSize: getComputedStyle(element).fontSize, padding: getComputedStyle(element).padding
        })) : [],
        canvas: { width, height }, radar: { center: { x: center.x, y: center.y }, radius,
            nodes: orbitNodes.map(node => ({ label: node.label, x: node.x, y: node.y })) },
        plans: document.querySelectorAll('.remote-btn').length,
        paused: runtimeSuspended && !canvasFrameTimer && !canvasAnimationFrame };
};
