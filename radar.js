// Radar canvas: telemetry nodes, data packets, background and the pause/resume of animation.
"use strict";

// --- 🌌 SOTA CANVAS 2D PHYSICS ENGINE (HOLOGRAPHIC NEURAL TELEMETRY MAP) ---
const canvas = document.getElementById("physics-canvas");
const ctx = canvas.getContext("2d");
let width, height;
let bgCanvas = null;
let telemetryMapReady = false;
let telemetryNodesInitialized = false;
let canvasHasRendered = false;
// Every classic page script has run (DOMContentLoaded): the animation clock may start (startCanvasLoop).
let pageScriptsLoaded = document.readyState !== "loading";
document.addEventListener("DOMContentLoaded", () => { pageScriptsLoaded = true; });
const TELEMETRY_ORBIT_SCALE = 0.38;
const TELEMETRY_ORBIT_MAX = 320;
const TELEMETRY_ORBIT_RING_INDEX = 3;
const TELEMETRY_RADAR_RING_COUNT = 5;
// Start at the top with Network, then distribute visible nodes clockwise.
// Keeping this anchor first preserves vertical symmetry for every node count.
// One node per card: the disks after the system disk ("ssd2", "ssd3"...) follow it.
const diskNodeKeys = [];
function orbitOrder() {
    return ["net", "ram", "ssd", ...diskNodeKeys, "gpu", "igpu", "npuAccel", "cpu"];
}
const TELEMETRY_ORBIT_START_ANGLE = -90;

// Backing-store pixels per logical canvas pixel. 1 at 100 % display scaling (unchanged);
// at 125-200 % the radar is drawn at the screen's density, capped to bound the cost.
const CANVAS_MAX_DENSITY = 2;
let canvasDensity = 1;

function resizeCanvas() {
    const rect = canvas.parentElement.getBoundingClientRect();
    if (!rect.width || !rect.height) return false;
    // Keep the complete diagram (nodes, orbit and captions) in a shared logical
    // coordinate space. A small panel scales that diagram uniformly instead of
    // forcing the old minimum orbit outside the visible canvas.
    const minimumSize = getTelemetryMinimumSize();
    const scale = Math.min(1, rect.width / minimumSize, rect.height / minimumSize);
    const nextWidth = Math.round(rect.width / scale);
    const nextHeight = Math.round(rect.height / scale);
    const nextDensity = Math.max(1, Math.min(CANVAS_MAX_DENSITY, window.devicePixelRatio || 1) * scale);
    if (width === nextWidth && height === nextHeight && canvasDensity === nextDensity) return false;
    width = nextWidth;
    height = nextHeight;
    canvas.width = Math.round(width * nextDensity);
    canvas.height = Math.round(height * nextDensity);
    ctx.setTransform(nextDensity, 0, 0, nextDensity, 0, 0);
    if (canvasDensity !== nextDensity) {
        canvasDensity = nextDensity;
        telemetryNodeList.forEach(renderNodeOffscreen);
    }
    bgCanvas = null; // force pre-rendered background to regenerate on next draw
    canvasHasRendered = false;
    return true;
}
function onCanvasMetricsChange() {
    if (!resizeCanvas()) return;
    syncTelemetryLayoutAfterResize(true);
    redrawCanvas();
}
window.addEventListener("resize", onCanvasMetricsChange);

// The graphics process can stop (display driver update or reset): Chromium then gives the radar an empty
// canvas with a default state, and the pre-rendered background and node bodies are lost with it.
function restoreCanvasAfterLoss() {
    ctx.setTransform(canvasDensity, 0, 0, canvasDensity, 0, 0);
    bgCanvas = null;
    logoPattern = null;
    telemetryNodeList.forEach(renderNodeOffscreen);
    canvasHasRendered = false;
    redrawCanvas();
}
canvas.addEventListener("contextrestored", restoreCanvasAfterLoss);

// SOTA ResizeObserver to guarantee perfect circular aspect ratio under any layout dynamic shifts
if (canvas.parentElement && typeof ResizeObserver !== 'undefined') {
    const resizeObserver = new ResizeObserver(onCanvasMetricsChange);
    // Device pixels also change with the display scaling (another monitor) at the same CSS size.
    try {
        resizeObserver.observe(canvas.parentElement, { box: "device-pixel-content-box" });
    } catch (e) {
        resizeObserver.observe(canvas.parentElement);
    }
}

// SOTA Visibility Change handler to completely sleep the CPU/iGPU when wallpaper hidden
document.addEventListener("visibilitychange", () => {
    setRuntimeSuspended(hostRuntimeSuspended || document.hidden);
});

// Center logo: the brand logo by default, or the user's own image sent by the host settings.
const DEFAULT_LOGO = "julienpiron.png";
const logoImg = new Image();
let logoLoaded = false;
logoImg.onload = () => {
    logoLoaded = true;
    logoPattern = null;
    redrawCanvas();
};
logoImg.onerror = () => {
    // An unreadable custom image falls back to the brand logo.
    if (logoImg.src.startsWith("data:")) setCenterLogo(null);
};
function setCenterLogo(source) {
    const next = typeof source === "string" && source.startsWith("data:image/") ? source : DEFAULT_LOGO;
    if (logoImg.getAttribute("src") === next) return;
    logoLoaded = false;
    logoImg.src = next;
}
setCenterLogo(null);

// A disc drawn as a round pen tip instead of a filled circle. Chromium draws a filled circle and a circular clip as
// general shapes, for which it keeps a four-sample copy of the whole canvas (about 30 MB of graphics memory at
// 2560 × 1440) and resolves it at every frame; a round pen tip has a direct path and gives the same pixels.
// Zero length would draw nothing.
function drawDisc(x, y, radius, paint) {
    ctx.save();
    ctx.strokeStyle = paint;
    ctx.lineWidth = radius * 2;
    ctx.lineCap = "round";
    ctx.beginPath();
    ctx.moveTo(x, y);
    ctx.lineTo(x + 0.01, y);
    ctx.stroke();
    ctx.restore();
}

// The center logo cut to a disc: the image is the paint of the disc, so no clip is needed.
let logoPattern = null;
function drawLogoDisc(radius) {
    if (!logoPattern) logoPattern = ctx.createPattern(logoImg, "no-repeat");
    if (!logoPattern) return;
    const diameter = radius * 2;
    logoPattern.setTransform({ a: diameter / logoImg.naturalWidth, d: diameter / logoImg.naturalHeight, e: -radius, f: -radius });
    drawDisc(0, 0, radius, logoPattern);
}

// Interactive state
let mouse = { x: null, y: null, isDown: false, grabbedNode: null };

// Hardware Telemetry Nodes Configuration
const telemetryNodes = {
    // Central Core (represented by npu key internally)
    npu: {
        x: 0, y: 0,
        targetX: 0, targetY: 0,
        radius: 50,
        color: "#30d158",
        colorEnd: "#0a84ff",
        glow: "#30d158",
        label: "SYSTEM CORE",
        value: 0,
        suffix: "",
        rotAngle: 0
    },
    // Surrounding nodes
    cpu: {
        x: 0, y: 0,
        targetX: 0, targetY: 0,
        radius: 26,
        color: "#bf5aff",
        colorEnd: "#8a2be2",
        glow: "#bf5aff",
        label: "CPU",
        value: 0,
        suffix: "%",
        rotAngle: 0,
        desc: t("node.cpuLoad")
    },
    igpu: {
        x: 0, y: 0,
        targetX: 0, targetY: 0,
        radius: 26,
        color: "#30d158",
        colorEnd: "#1db954",
        glow: "#30d158",
        label: "iGPU",
        value: 0,
        suffix: "%",
        rotAngle: 0,
        desc: t("node.igpuLoad")
    },
    npuAccel: {
        x: 0, y: 0,
        targetX: 0, targetY: 0,
        radius: 26,
        color: "#00c7be",
        colorEnd: "#64d2ff",
        glow: "#00c7be",
        label: "NPU",
        value: 0,
        suffix: "%",
        rotAngle: 0,
        desc: t("node.npuLoad"),
        visible: false
    },
    ram: {
        x: 0, y: 0,
        targetX: 0, targetY: 0,
        radius: 26,
        color: "#0a84ff",
        colorEnd: "#00c7be",
        glow: "#0a84ff",
        label: "RAM",
        value: 0,
        activity: 0, // how much it changes (memoryActivity in dashboard.js)
        restsWhenIdle: true, // its orbit ticks stand still while the memory does not change
        suffix: "%",
        rotAngle: 0,
        desc: t("node.ramUsed")
    },
    gpu: {
        x: 0, y: 0,
        targetX: 0, targetY: 0,
        radius: 26,
        color: "#ff375f",
        colorEnd: "#ff2d55",
        glow: "#ff375f",
        label: "GPU",
        value: 0,
        suffix: "%",
        rotAngle: 0,
        desc: t("node.gpuLoad")
    },
    ssd: {
        x: 0, y: 0,
        targetX: 0, targetY: 0,
        radius: 26,
        color: "#00c7be",
        colorEnd: "#64d2ff",
        glow: "#00c7be",
        label: "SSD C:",
        value: 0,
        suffix: "%",
        rotAngle: 0,
        desc: t("node.diskActiveTime")
    },
    net: {
        x: 0, y: 0,
        targetX: 0, targetY: 0,
        radius: 26,
        color: "#ff9f0a",
        colorEnd: "#ffd60a",
        glow: "#ff9f0a",
        label: t("label.network"),
        value: 0,
        suffix: "%",
        rotAngle: 0,
        desc: t("node.linkUsage")
    }
};

// Pre-allocated array of telemetry node objects to completely eliminate Object.keys() allocations inside loop
const telemetryNodeList = Object.values(telemetryNodes);

// Node of the disk card at `index` (0 = the system disk, "ssd"): created on first use, shown or
// hidden with its card. Returns true when the set of visible nodes changed (the orbit is laid out again).
function setDiskNodeShown(index, shown) {
    if (index === 0) return false;
    const key = `ssd${index + 1}`;
    let node = telemetryNodes[key];
    if (!node) {
        if (!shown) return false;
        node = { ...telemetryNodes.ssd, x: 0, y: 0, targetX: 0, targetY: 0, value: null, rotAngle: 0, offscreenCanvas: null,
            pathBgGrad: null, pathCoreGrad: null, ringGrad: null, fittedText: undefined, label: "SSD", visible: true };
        telemetryNodes[key] = node;
        telemetryNodeList.push(node);
        diskNodeKeys.push(key);
        renderNodeOffscreen(node);
        return true;
    }
    if ((node.visible !== false) === shown) return false;
    node.visible = shown;
    return true;
}

// Load that paces a node's packets and orbit ticks: its percentage, or its own share when the
// value shown is not a percentage (network throughput).
function nodeActivity(node) {
    return (node.activity !== undefined ? node.activity : node.value) || 0;
}

// Largest value font (13 px, down to 9 px) that keeps the text inside the node body
// ("16 Ko/s" in the network node); measured once per new text.
function nodeValueFont(node, text) {
    if (node.fittedText !== text) {
        let size = 13;
        ctx.font = `bold ${size}px Bahnschrift, 'Segoe UI', sans-serif`;
        while (size > 9 && ctx.measureText(text).width > (node.radius - 3) * 2) {
            size--;
            ctx.font = `bold ${size}px Bahnschrift, 'Segoe UI', sans-serif`;
        }
        node.fittedText = text;
        node.fittedFont = ctx.font;
    }
    return node.fittedFont;
}

// SOTA Offscreen Cache for surround nodes to eliminate heavy main canvas draws
function renderNodeOffscreen(node) {
    if (node === telemetryNodes.npu) return; // npu size is dynamic (pulsing), keep it dynamically rendered
    
    const size = (node.radius + 12) * 2;
    const offscreen = document.createElement("canvas");
    offscreen.width = Math.ceil(size * canvasDensity);
    offscreen.height = Math.ceil(size * canvasDensity);
    offscreen.logicalSize = size;
    const oCtx = offscreen.getContext("2d");
    oCtx.scale(offscreen.width / size, offscreen.height / size);
    const cx = size / 2;
    const cy = size / 2;
    
    // Draw Simulated Glow (concentric transparent circles)
    oCtx.fillStyle = node.glow;
    oCtx.globalAlpha = 0.12;
    oCtx.beginPath();
    oCtx.arc(cx, cy, node.radius + 8, 0, Math.PI * 2);
    oCtx.fill();
    oCtx.beginPath();
    oCtx.arc(cx, cy, node.radius + 4, 0, Math.PI * 2);
    oCtx.fill();
    oCtx.globalAlpha = 1.0;
    
    // Create static linear gradient
    const ringGrad = oCtx.createLinearGradient(cx - node.radius, cy - node.radius, cx + node.radius, cy + node.radius);
    ringGrad.addColorStop(0, node.color);
    ringGrad.addColorStop(1, node.colorEnd || node.color);
    
    // Node Glass Body
    oCtx.fillStyle = "rgba(4, 5, 9, 0.85)";
    oCtx.strokeStyle = ringGrad;
    oCtx.lineWidth = 2.2;
    oCtx.beginPath();
    oCtx.arc(cx, cy, node.radius, 0, Math.PI * 2);
    oCtx.fill();
    oCtx.stroke();
    
    // Outer orbiting track static ring
    oCtx.strokeStyle = ringGrad;
    oCtx.lineWidth = 1.0;
    oCtx.beginPath();
    oCtx.arc(cx, cy, node.radius + 7, 0, Math.PI * 2);
    oCtx.stroke();
    
    node.offscreenCanvas = offscreen;
    node.ringGrad = ringGrad; // Cache gradient
}

// Pre-render all surround nodes offscreen immediately
for (let i = 0; i < telemetryNodeList.length; i++) {
    renderNodeOffscreen(telemetryNodeList[i]);
}

function getTelemetryMinimumSize() {
    const nodes = orbitOrder().map(key => telemetryNodes[key]).filter(node => node.visible !== false);
    // Measure the longest rendered caption, including its letter spacing.
    ctx.save();
    let extent = 0;
    for (const node of nodes) {
        ctx.font = "900 11px Bahnschrift, 'Segoe UI', sans-serif";
        ctx.letterSpacing = '1.5px';
        const labelWidth = ctx.measureText(node.label).width;
        ctx.font = "700 9px Bahnschrift, 'Segoe UI', sans-serif";
        ctx.letterSpacing = '1px';
        const descriptionWidth = ctx.measureText(node.desc || '').width;
        extent = Math.max(extent, labelWidth / 2, descriptionWidth / 2, node.radius + 38);
    }
    ctx.restore();
    const orbit = Math.max(telemetryNodes.npu.radius + extent, extent / Math.sin(Math.PI / nodes.length));
    return Math.ceil(2 * (orbit + extent));
}

function getTelemetryLayout() {
    const cx = width / 2;
    const cy = (height - 26) / 2; // Balance the captions below the orbit nodes.
    const maxAvailableRadius = Math.max(1, Math.min(cx, width - cx, cy, height - cy) - 12);
    const maxSafeNodeOrbit = Math.max(1, Math.min(cx - 70, width - cx - 70, cy - 40, height - cy - 66));
    const preferredOrbit = Math.min(Math.min(width, height) * TELEMETRY_ORBIT_SCALE, TELEMETRY_ORBIT_MAX);
    const orbitRadius = Math.min(preferredOrbit, maxSafeNodeOrbit);
    const radarStep = orbitRadius / TELEMETRY_ORBIT_RING_INDEX;
    const maxRadarRadius = Math.max(orbitRadius, Math.min(maxAvailableRadius, radarStep * TELEMETRY_RADAR_RING_COUNT));

    return { cx, cy, orbitRadius, radarStep, maxRadarRadius };
}

// Position targets setup
function updateNodeTargets() {
    const layout = getTelemetryLayout();
    
    // Core at Center
    telemetryNodes.npu.targetX = layout.cx;
    telemetryNodes.npu.targetY = layout.cy;
    
    // Surround nodes: one shared radius, visible nodes evenly distributed.
    const visibleKeys = orbitOrder().filter(key => telemetryNodes[key].visible !== false);
    const step = 360 / Math.max(1, visibleKeys.length);
    visibleKeys.forEach((key, index) => {
        const node = telemetryNodes[key];
        const angle = (TELEMETRY_ORBIT_START_ANGLE + index * step) * Math.PI / 180;
        node.targetX = layout.cx + Math.cos(angle) * layout.orbitRadius;
        node.targetY = layout.cy + Math.sin(angle) * layout.orbitRadius;
    });
}

// Initialize nodes at targets
function initNodes() {
    updateNodeTargets();
    Object.keys(telemetryNodes).forEach(key => {
        const node = telemetryNodes[key];
        node.x = node.targetX;
        node.y = node.targetY;
    });
    telemetryNodesInitialized = true;
}

function syncTelemetryLayoutAfterResize(snapToTargets = false) {
    if (!telemetryMapReady || !width || !height) return;

    updateNodeTargets();
    if (snapToTargets || telemetryNodesInitialized) {
        Object.keys(telemetryNodes).forEach(key => {
            const node = telemetryNodes[key];
            if (mouse.grabbedNode === node) return;
            node.x = node.targetX;
            node.y = node.targetY;
        });
        telemetryNodesInitialized = true;
    }
}

// A node appeared or went away: more nodes need a larger diagram, so its scale is measured again too. It was only at the
// next resize: until then, on a small panel, the nodes of a PC with several disks were drawn too large for the orbit.
function onTelemetryNodesChange() {
    resizeCanvas();
    syncTelemetryLayoutAfterResize(true);
    redrawCanvas();
}

telemetryMapReady = true;
resizeCanvas();
syncTelemetryLayoutAfterResize(true);

// Neural flow data packets system
let dataPackets = [];
class DataPacket {
    constructor(sourceNode, color) {
        this.source = sourceNode;
        this.target = telemetryNodes.npu;
        this.x = sourceNode.x;
        this.y = sourceNode.y;
        this.progress = 0;
        this.speed = 0.008 + Math.random() * 0.012; // speed along path
        this.color = color;
        this.size = 1.5 + Math.random() * 2.5;
    }
    update(frameScale) {
        this.progress += this.speed * frameScale;
        if (this.progress > 1.0) this.progress = 1.0;
        
        // Path linear interpolation with spring curves
        const p = Math.max(0, this.progress);
        this.x = this.source.x + (this.target.x - this.source.x) * p;
        this.y = this.source.y + (this.target.y - this.source.y) * p;
    }
    draw() {
        if (this.progress < 0) return; // Don't draw staggered packets yet
        ctx.save();
        // Glow simulation: draw a larger, faint circle first (very fast!)
        ctx.globalAlpha = 0.25;
        drawDisc(this.x, this.y, this.size + 2.5, this.color);
        
        // Main particle
        ctx.globalAlpha = 1.0;
        drawDisc(this.x, this.y, this.size, this.color);
        ctx.restore();
    }
}

function getPacketIntervalMs(pct) {
    const normalized = Math.max(1, Math.min(100, Number(pct) || 0));
    return Math.max(520, 2600 - normalized * 19);
}

function getPacketBurstCount(pct) {
    const normalized = Math.max(0, Math.min(100, Number(pct) || 0));
    if (normalized >= 85) return 4;
    if (normalized >= 55) return 3;
    if (normalized >= 25) return 2;
    return 1;
}

// Particle splash effects when packets reach NPU Core
let coreParticles = [];
function spawnCoreSplash(x, y, color) {
    const count = 4 + Math.floor(Math.random() * 4);
    for (let i = 0; i < count; i++) {
        const angle = Math.random() * Math.PI * 2;
        const speed = 0.8 + Math.random() * 2.5;
        coreParticles.push({
            x, y,
            vx: Math.cos(angle) * speed,
            vy: Math.sin(angle) * speed,
            color,
            size: 0.8 + Math.random() * 1.5,
            life: 15 + Math.random() * 15,
            maxLife: 30
        });
    }
}

// Mouse interaction listeners for node dragging
canvas.addEventListener("mousedown", (e) => {
    const rect = canvas.getBoundingClientRect();
    mouse.x = (e.clientX - rect.left) * width / rect.width;
    mouse.y = (e.clientY - rect.top) * height / rect.height;
    mouse.isDown = true;
    
    // Find closest node to grab (within 60px)
    let closestDist = 60;
    Object.keys(telemetryNodes).forEach(key => {
        const node = telemetryNodes[key];
        if (node.visible === false) return;
        const d = Math.hypot(node.x - mouse.x, node.y - mouse.y);
        if (d < closestDist) {
            closestDist = d;
            mouse.grabbedNode = node;
        }
    });
    
    wakeCanvas(); // Wake canvas on interaction!
});

canvas.addEventListener("mousemove", (e) => {
    const rect = canvas.getBoundingClientRect();
    mouse.x = (e.clientX - rect.left) * width / rect.width;
    mouse.y = (e.clientY - rect.top) * height / rect.height;
    
    if (mouse.isDown && mouse.grabbedNode) {
        mouse.grabbedNode.x = mouse.x;
        mouse.grabbedNode.y = mouse.y;
    }
    
    wakeCanvas(); // Wake canvas on mouse move!
});

window.addEventListener("mouseup", () => {
    mouse.isDown = false;
    mouse.grabbedNode = null;
});

canvas.addEventListener("mouseleave", () => {
    mouse.x = null;
    mouse.y = null;
    mouse.isDown = false;
    mouse.grabbedNode = null;
});

// Idle-Stop engine control variables
let isCanvasLoopRunning = false;
let needsRender = true;
let canvasFrameTimer = 0;
let canvasAnimationFrame = 0;
let lastMotionStamp = 0; // time of the last advanced frame; 0 after a sleep or a pause

function renderStaticBackground() {
    if (!bgCanvas) {
        bgCanvas = document.createElement("canvas");
    }
    bgCanvas.width = canvas.width;
    bgCanvas.height = canvas.height;
    const bgCtx = bgCanvas.getContext("2d");
    bgCtx.setTransform(canvasDensity, 0, 0, canvasDensity, 0, 0);
    
    bgCtx.strokeStyle = "rgba(255, 255, 255, 0.032)";
    bgCtx.lineWidth = 1;
    
    // Draw concentric radar lines around the same center used by the telemetry nodes.
    const { cx, cy, radarStep, maxRadarRadius } = getTelemetryLayout();
    for (let r = radarStep; r <= maxRadarRadius + 0.01; r += radarStep) {
        bgCtx.beginPath();
        bgCtx.arc(cx, cy, r, 0, Math.PI * 2);
        bgCtx.stroke();
    }
    
    // Draw crosshair grid lines
    bgCtx.beginPath();
    bgCtx.moveTo(cx - maxRadarRadius, cy);
    bgCtx.lineTo(cx + maxRadarRadius, cy);
    bgCtx.moveTo(cx, cy - maxRadarRadius);
    bgCtx.lineTo(cx, cy + maxRadarRadius);
    bgCtx.stroke();
}

// A tick steps functions of dashboard.js (ring easing), loaded after this script: the clock starts
// only once every page script has run. An earlier wake (logo loaded, resize) only marks the scene
// to draw; app.js redraws the canvas on DOMContentLoaded, which starts the clock (pageScriptsLoaded).
function startCanvasLoop() {
    if (runtimeSuspended || isCanvasLoopRunning || !pageScriptsLoaded) return;
    isCanvasLoopRunning = true;
    lastMotionStamp = 0;
    scheduleCanvasFrame(0);
}

function wakeCanvas() {
    if (runtimeSuspended) return;
    needsRender = true;
    startCanvasLoop();
}

// --- One shared clock for all continuous motion ---
// The canvas, the two logo spinner rings and the gauge ring easing share the canvas
// tick, so the page commits at most MOTION_FPS animation frames per second instead of a
// compositor animation and transitions running at the display refresh rate.
// Spinners turn once per 15 s and once per 12 s in reverse, one step per tick.
const logoSpinners = [
    { element: document.querySelector(".vram-scanner-eye"), node: "igpu", periodMs: 15000, reverse: false },
    { element: document.querySelector(".npu-scanner-eye"), node: "npuAccel", periodMs: 12000, reverse: true }
].filter(spinner => spinner.element);
let decorativeMotionMs = 0;
let lastDecorativeStamp = 0;
let canvasIdle = false; // the canvas shows its final frame; ticks only move the spinners/rings

// Windows energy saver and "Animation effects" off hold the spinners still.
function decorativeMotionHeld() {
    return document.body.classList.contains("energy-saver") || reducedMotionQuery.matches;
}

function startMotionClock() {
    startCanvasLoop();
}

function applySpinner(spinner) {
    const progress = (decorativeMotionMs % spinner.periodMs) / spinner.periodMs;
    // Continuous angle (0.1 degree grid): one step per animation tick, whatever the cadence.
    const angle = (Math.round((spinner.reverse ? 1 - progress : progress) * 3600) % 3600) / 10;
    if (spinner.angle === angle) return;
    spinner.angle = angle;
    spinner.element.style.transform = `rotate(${angle}deg)`;
}

// Advances the spinners and ring easing; returns true while either still moves.
function stepDecorativeMotion(timestamp) {
    const easing = stepRingTweens(performance.now());
    const histories = typeof stepHistories === "function" && stepHistories(timestamp);
    const spinning = !decorativeMotionHeld() && logoSpinners.some(spinner => telemetryNodes[spinner.node].visible !== false);
    if (spinning && lastDecorativeStamp) decorativeMotionMs += Math.max(0, timestamp - lastDecorativeStamp);
    lastDecorativeStamp = spinning ? timestamp : 0;
    logoSpinners.forEach(applySpinner);
    return easing || spinning || histories;
}
logoSpinners.forEach(applySpinner);
if (reducedMotionQuery.addEventListener) {
    reducedMotionQuery.addEventListener("change", () => {
        if (reducedMotionQuery.matches) finishRingTweens();
        startMotionClock();
    });
}

function redrawCanvas() {
    // A real resize or loaded asset needs one paint even while paused.
    // Draw the existing scene without advancing particles or starting a loop.
    if (runtimeSuspended) updatePhysics(0, true);
    else wakeCanvas();
}

// Duration of one display frame, measured once on a few animation frames (16.7 ms until then).
let displayFrameMs = 1000 / 60;
(function measureDisplayFrame() {
    let last = 0;
    const deltas = [];
    const step = timestamp => {
        if (last) deltas.push(timestamp - last);
        last = timestamp;
        if (deltas.length < 9) { requestAnimationFrame(step); return; }
        deltas.sort((a, b) => a - b);
        displayFrameMs = Math.max(4, Math.min(50, deltas[4]));
    };
    requestAnimationFrame(step);
})();

// Next tick on the cadence grid. The timer wakes half a display frame early so the animation
// frame that follows lands on the due time: waiting a full interval after the end of a tick, then
// for the next display frame, added up to 2.5 ms per tick (17.5 frames/s for 20 Hz).
function scheduleCanvasFrame(delay) {
    if (runtimeSuspended || !isCanvasLoopRunning || canvasFrameTimer || canvasAnimationFrame) return;
    if (delay === undefined) delay = lastPhysicsTime + physicsFpsInterval - performance.now();
    canvasFrameTimer = setTimeout(() => {
        canvasFrameTimer = 0;
        canvasAnimationFrame = requestAnimationFrame(timestamp => {
            canvasAnimationFrame = 0;
            updatePhysics(timestamp);
        });
    }, Math.max(0, delay - displayFrameMs / 2));
}

function setRuntimeSuspended(suspended) {
    document.body.classList.toggle("runtime-suspended", suspended);
    if (runtimeSuspended === suspended) return;
    runtimeSuspended = suspended;
    if (suspended) {
        endResumeSnap();
        loadAlerts.forEach(alert => alert.reset());
        // History lines stop gliding with the rest (they end on their sample).
        pauseRunningTransitions();
        mouse.grabbedNode = null;
        mouse.isDown = false;
        isCanvasLoopRunning = false;
        needsRender = false;
        lastDecorativeStamp = 0; // spinners resume from where they stopped
        if (canvasFrameTimer) {
            clearTimeout(canvasFrameTimer);
            canvasFrameTimer = 0;
        }
        if (canvasAnimationFrame) {
            cancelAnimationFrame(canvasAnimationFrame);
            canvasAnimationFrame = 0;
        }
        clearInterval(clockTimer);
        clockTimer = 0;
        if (!canvasHasRendered) redrawCanvas();
    } else {
        pausedTransitions.forEach(animation => {
            if (animation.playState === "paused") animation.play();
        });
        pausedTransitions.clear();
        // Snap gauges to fresh values instead of animating from stale ones.
        resumeGeneration++;
        document.body.classList.add("runtime-resuming");
        finishRingTweens();
        clearTimeout(resumeSnapTimer);
        resumeSnapTimer = setTimeout(endResumeSnap, 3000);
        // The pause itself is not a telemetry outage: give the first fresh sample
        // the normal window before declaring the last reading expired.
        if (!telemetryExpired) lastTelemetryReceived = performance.now();
        updateClock();
        clockTimer = setInterval(updateClock, 1000);
        lastPhysicsTime = 0;
        needsRender = true;
        updatePhysics(0, true); // paint the scene now, not on the next timer/rAF
        wakeCanvas();
        try {
            if (window.chrome && window.chrome.webview) {
                window.chrome.webview.postMessage("REQUEST_TELEMETRY");
            }
        } catch (e) {}
    }
}

function endResumeSnap() {
    clearTimeout(resumeSnapTimer);
    resumeSnapTimer = 0;
    document.body.classList.remove("runtime-resuming");
}

function pauseRunningTransitions() {
    // animation-play-state covers CSS animations, but not in-flight transitions.
    document.getAnimations().forEach(animation => {
        if (animation instanceof CSSTransition && animation.playState === "running") {
            animation.pause();
            pausedTransitions.add(animation);
        }
    });
}
document.addEventListener("transitionrun", () => {
    if (runtimeSuspended) pauseRunningTransitions();
});

// Main update physics and rendering loop
let lastPhysicsTime = 0;
// Active cadence; the clock sleeps fully when idle, covered or paused. 12 frames/s on mains and in
// economy: at 5120 × 1440, 24 frames/s with gliding history lines took 6.8 % of GPU 3D and 28 % of
// a core, 12 frames/s 4.0 % and 21 % (see CHANGELOG). Economy (battery, Windows energy saver) only
// differs by history lines that jump once a second.
const MOTION_FPS = 12;
const MOTION_FPS_ECONOMY = 12;
let physicsFpsInterval = 1000 / MOTION_FPS;
let motionEconomy = false;
const PHYSICS_REFERENCE_MS = 1000 / 12; // cadence the per-frame motion constants were tuned at

function setMotionEconomy(economy) {
    motionEconomy = economy;
    physicsFpsInterval = 1000 / (economy ? MOTION_FPS_ECONOMY : MOTION_FPS);
}
function updatePhysics(timestamp, renderOnly = false) {
    try {
        tickPhysics(timestamp, renderOnly);
    } finally {
        // A tick ends with its next frame scheduled or the loop stopped. A tick that throws does
        // neither: stop the loop so the next wake starts it again instead of finding it "running".
        if (isCanvasLoopRunning && !canvasFrameTimer && !canvasAnimationFrame) isCanvasLoopRunning = false;
    }
}

function tickPhysics(timestamp, renderOnly) {
    if (!renderOnly && (!isCanvasLoopRunning || runtimeSuspended)) return;
    
    if (!timestamp) timestamp = performance.now();
    const elapsed = timestamp - lastPhysicsTime;
    // Half a display frame of tolerance: a frame due between two display frames is drawn on the
    // nearest one instead of waiting a whole frame more.
    if (!renderOnly && elapsed < physicsFpsInterval - displayFrameMs / 2) {
        scheduleCanvasFrame(physicsFpsInterval - elapsed);
        return;
    }
    // The grid advances by whole intervals (late frames do not push the next ones back); after a
    // sleep or a long stall it restarts from now.
    if (!renderOnly) lastPhysicsTime = elapsed > physicsFpsInterval * 2 ? timestamp : lastPhysicsTime + physicsFpsInterval;
    // Motion per frame was tuned at 12 Hz: scale it by the real time since the previous
    // frame so speeds stay the same at any cadence (one frame's worth after a wake).
    const frameScale = renderOnly ? 0 : (lastMotionStamp ? Math.min(timestamp - lastMotionStamp, physicsFpsInterval * 2) : physicsFpsInterval) / PHYSICS_REFERENCE_MS;
    if (!renderOnly) lastMotionStamp = timestamp;

    const decorativeMotion = !renderOnly && stepDecorativeMotion(timestamp);
    if (!renderOnly && canvasIdle && !needsRender) {
        // Nothing changed on the canvas: this tick only moved the spinners or rings.
        if (decorativeMotion) scheduleCanvasFrame();
        else isCanvasLoopRunning = false;
        return;
    }

    if (!telemetryNodesInitialized && width > 0) {
        initNodes();
    }
    
    ctx.clearRect(0, 0, width, height);
    
    // 1. Draw sci-fi background target radar/circles (Offscreen Pre-rendered!)
    if (!bgCanvas || bgCanvas.width !== canvas.width || bgCanvas.height !== canvas.height) {
        renderStaticBackground();
    }
    // Pixel for pixel, in backing-store space: drawn at the logical size, a backing store rounded
    // from a fractional size (650 × 1.25 = 812.5 for 813 pixels) was resampled, and the filter read one
    // column past the image: leftover GPU memory showed as coloured dashes at the canvas edge.
    ctx.save();
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.drawImage(bgCanvas, 0, 0);
    ctx.restore();
    
    // 2. Update node physics (elastic spring return back to target coordinates)
    for (let i = 0; i < telemetryNodeList.length; i++) {
        const node = telemetryNodeList[i];
        if (node.visible === false) continue;
        
        // Keep resting nodes exactly on the geometric target grid.
        if (mouse.grabbedNode !== node) {
            node.x = node.targetX;
            node.y = node.targetY;
        }
        
        // Orbit ring rotation angle increment
        const baseRotSpeed = 0.008;
        const loadFactor = nodeActivity(node) / 100;
        if (!renderOnly && !(node.restsWhenIdle && loadFactor === 0)) node.rotAngle += (baseRotSpeed + (loadFactor * 0.06)) * frameScale;
    }
    
    // 3. Neural data flow data packets spawner
    // NOTE: Packets are now spawned dynamically in updateDOM on telemetry changes to support SOTA Idle-Stop sleep.
    
    // 4. Update and draw neural pathways (lines between surround nodes and NPU center)
    for (let i = 0; i < telemetryNodeList.length; i++) {
        const node = telemetryNodeList[i];
        if (node.visible === false) continue;
        if (node === telemetryNodes.npu) continue;
        const npu = telemetryNodes.npu;
        
        // Optimize: Cache pathways linear gradients and update only when nodes move!
        if (!node.pathBgGrad || node.lastGradX !== node.x || node.lastGradY !== node.y || node.lastNpuX !== npu.x || node.lastNpuY !== npu.y) {
            node.lastGradX = node.x;
            node.lastGradY = node.y;
            node.lastNpuX = npu.x;
            node.lastNpuY = npu.y;
            
            node.pathBgGrad = ctx.createLinearGradient(node.x, node.y, npu.x, npu.y);
            node.pathBgGrad.addColorStop(0, node.color + "18"); // ~9% opacity start
            node.pathBgGrad.addColorStop(0.5, (node.colorEnd || node.color) + "0c"); // ~5% opacity mid
            node.pathBgGrad.addColorStop(1, npu.color + "02"); // ~1% opacity end NPU
            
            node.pathCoreGrad = ctx.createLinearGradient(node.x, node.y, npu.x, npu.y);
            node.pathCoreGrad.addColorStop(0, node.color + "44"); // ~27% opacity
            node.pathCoreGrad.addColorStop(0.5, (node.colorEnd || node.color) + "22"); // ~13% opacity
            node.pathCoreGrad.addColorStop(1, npu.color + "05"); // ~2% opacity
        }
        
        // 1. Draw glowing background connection line (no shadowBlur!)
        ctx.beginPath();
        ctx.moveTo(node.x, node.y);
        ctx.lineTo(npu.x, npu.y);
        ctx.strokeStyle = node.pathBgGrad;
        ctx.lineWidth = 3.6;
        ctx.stroke();
        
        // 2. Draw core gradient line
        ctx.beginPath();
        ctx.moveTo(node.x, node.y);
        ctx.lineTo(npu.x, npu.y);
        ctx.strokeStyle = node.pathCoreGrad;
        ctx.lineWidth = 1.8;
        ctx.stroke();
    }
    
    // 5. Update and draw data packet signals traveling
    for (let i = dataPackets.length - 1; i >= 0; i--) {
        const p = dataPackets[i];
        if (!renderOnly) p.update(frameScale);
        p.draw();
        
        // When packet reaches center NPU node
        if (!renderOnly && p.progress >= 1.0) {
            spawnCoreSplash(p.target.x, p.target.y, p.color);
            dataPackets.splice(i, 1);
            
            // Pulse NPU core
            telemetryNodes.npu.radius = 56;
        }
    }
    
    // Decay NPU core radius back to base size
    if (!renderOnly) telemetryNodes.npu.radius = Math.max(50, telemetryNodes.npu.radius - 0.25 * frameScale);
    
    // 6. Draw component nodes
    for (let i = 0; i < telemetryNodeList.length; i++) {
        const node = telemetryNodeList[i];
        if (node.visible === false) continue;
        
        ctx.save();
        ctx.translate(node.x, node.y);
        
        if (node.offscreenCanvas) {
            // Draw SOTA Pre-rendered static body (Fast iGPU draw!)
            // A node lands between pixels, so its body is always filtered: the source stops one texel
            // inside the image (its transparent margin), and the filter never reads past the edge.
            const body = node.offscreenCanvas;
            const texel = body.logicalSize / body.width;
            const corner = -(node.radius + 12) + texel;
            const bodySize = body.logicalSize - 2 * texel;
            ctx.drawImage(body, 1, 1, body.width - 2, body.height - 2, corner, corner, bodySize, bodySize);
        } else {
            // Fallback / Dynamic NPU rendering
            // Draw simulated glow using concentric transparent circles (highly optimized, 0% GPU load!)
            ctx.globalAlpha = 0.12;
            drawDisc(0, 0, node.radius + 8, node.glow);
            drawDisc(0, 0, node.radius + 4, node.glow);
            ctx.globalAlpha = 1.0; // reset
            
            // Create local linear gradient matching card's start/end accents (Cached static gradient!)
            const baseRadius = node === telemetryNodes.npu ? 50 : 26;
            if (!node.ringGrad) {
                node.ringGrad = ctx.createLinearGradient(-baseRadius, -baseRadius, baseRadius, baseRadius);
                node.ringGrad.addColorStop(0, node.color);
                node.ringGrad.addColorStop(1, node.colorEnd || node.color);
            }
            const ringGrad = node.ringGrad;

            // Node glass body
            drawDisc(0, 0, node.radius, "rgba(4, 5, 9, 0.85)");
            ctx.strokeStyle = ringGrad;
            ctx.lineWidth = 2.2;
            ctx.beginPath();
            ctx.arc(0, 0, node.radius, 0, Math.PI * 2);
            ctx.stroke();
            
            // Draw static outer orbit track
            ctx.shadowBlur = 0; // reset
            ctx.strokeStyle = ringGrad;
            ctx.lineWidth = 1.0;
            ctx.beginPath();
            ctx.arc(0, 0, node.radius + 7, 0, Math.PI * 2);
            ctx.stroke();
        }
        
        // Static NPU Core logo draw on top of dynamic NPU body (or overlayed if logoLoaded)
        if (node === telemetryNodes.npu && logoLoaded) {
            drawLogoDisc(node.radius - 5);
        }
        
        // Rotating tick orbits (always dynamic on top)
        const baseRadius = node === telemetryNodes.npu ? 50 : 26;
        const ringGrad = node.ringGrad || (node.ringGrad = ctx.createLinearGradient(-baseRadius, -baseRadius, baseRadius, baseRadius));
        
        ctx.rotate(node.rotAngle);
        ctx.strokeStyle = ringGrad;
        ctx.lineWidth = 2.5;
        ctx.beginPath();
        ctx.arc(0, 0, node.radius + 7, 0, Math.PI / 4);
        ctx.stroke();
        ctx.beginPath();
        ctx.arc(0, 0, node.radius + 7, Math.PI, Math.PI + Math.PI / 4);
        ctx.stroke();
        
        ctx.restore();
        
        // Text overlays (Holographic titles)
        ctx.save();
        ctx.textAlign = "center";
        ctx.textBaseline = "middle";
        
        // Draw Value text inside node
        if (node !== telemetryNodes.npu) {
            const valueText = NexusTelemetry.valid(node.value) ? `${num(node.value)}${node.suffix}` : '—'; // "0,02%" in French
            ctx.font = nodeValueFont(node, valueText);
            // A held reading keeps its value, in the stale grey of the cards.
            ctx.fillStyle = node.stale ? "#afb7c7" : "#ffffff";
            ctx.fillText(valueText, node.x, node.y - 3);
            
            // Draw Label below node
            ctx.font = "900 11px Bahnschrift, 'Segoe UI', sans-serif";
            ctx.fillStyle = "rgba(255, 255, 255, 0.45)";
            ctx.letterSpacing = "1.5px";
            ctx.fillText(node.label, node.x, node.y + node.radius + 20);
            
            // Draw percentage description below Label
            if (node.desc) {
                ctx.font = "700 9px Bahnschrift, 'Segoe UI', sans-serif";
                ctx.fillStyle = "rgba(255, 255, 255, 0.35)";
                ctx.letterSpacing = "1px";
                ctx.fillText(node.desc, node.x, node.y + node.radius + 32);
            }
        }
        ctx.restore();
    }
    
    // 7. Update and draw NPU core splash sparkles
    for (let i = coreParticles.length - 1; i >= 0; i--) {
        const p = coreParticles[i];
        if (!renderOnly) {
            p.x += p.vx * frameScale;
            p.y += p.vy * frameScale;
            const drag = Math.pow(0.95, frameScale);
            p.vx *= drag;
            p.vy *= drag;
            p.life -= frameScale;
        }
        
        ctx.save();
        const alpha = Math.max(0, p.life / p.maxLife);
        
        // Draw simulated glow: larger circle first (extremely fast!)
        ctx.globalAlpha = alpha * 0.3;
        drawDisc(p.x, p.y, p.size + 1.8, p.color);
        
        // Main particle
        ctx.globalAlpha = alpha;
        drawDisc(p.x, p.y, p.size, p.color);
        ctx.restore();
        
        if (!renderOnly && p.life <= 0) {
            coreParticles.splice(i, 1);
        }
    }

    canvasHasRendered = true;
    if (renderOnly) return;

    // 8. Idle-Stop Canvas Engine sleep check
    let nodesAreMoving = false;
    for (let i = 0; i < telemetryNodeList.length; i++) {
        const node = telemetryNodeList[i];
        const dx = node.targetX - node.x;
        const dy = node.targetY - node.y;
        if (Math.abs(dx) > 0.15 || Math.abs(dy) > 0.15) {
            nodesAreMoving = true;
        }
    }

    const hasActivity = dataPackets.length > 0 || coreParticles.length > 0 || mouse.grabbedNode !== null || nodesAreMoving;

    canvasIdle = !hasActivity && !needsRender;
    if (canvasIdle && !decorativeMotion) {
        isCanvasLoopRunning = false;
    } else {
        scheduleCanvasFrame();
    }
    
    needsRender = false; // reset
}
