// Run the actual Emscripten library with local WeChat API fixtures.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const script = fs.readFileSync(require.resolve('../../Runtime/WeChatScreenCapture.jslib'), 'utf8');

const unity = {
    width: 863, height: 1868, dpi: 0, orientation: 'Portrait',
    safeArea: { x: 0, y: 78, width: 863, height: 1689 }, cutouts: [],
    hasLayout: true, realAdaptMargin: { bottom: 78.21675 }, adaptMargin: { bottom: 38 }
};
const info = {
    brand: 'Apple', model: 'iPhone X', platform: 'ios', system: 'iOS',
    screenWidth: 375, screenHeight: 812, windowWidth: 375, windowHeight: 812,
    pixelRatio: 3, safeArea: { left: 0, top: 44, right: 375, bottom: 778, width: 375, height: 734 },
    version: '8.0', SDKVersion: '3.0', unrelated: 'DO_NOT_COPY'
};
const menu = { left: 281, top: 48, right: 368, bottom: 80, width: 87, height: 32 };
function run(overrides = {}, sample = unity) {
    const state = { clipboard: [], legacy: 0 };
    const wx = {
        getWindowInfo: () => info, getDeviceInfo: () => info, getAppBaseInfo: () => info,
        getSystemInfoSync() { ++state.legacy; return info; },
        getMenuButtonBoundingClientRect: () => menu,
        showModal(opts) { state.modal = opts; },
        setClipboardData(opts) { state.clipboard.push(opts.data); opts.success(); },
        showToast(opts) { state.toast = opts.title; },
        ...overrides
    };
    const lib = {};
    vm.runInNewContext(script, {
        LibraryManager: { library: lib }, mergeInto: Object.assign, wx,
        window: { devicePixelRatio: 2.3, innerWidth: 375, innerHeight: 812 },
        GameGlobal: { canvas: { width: 863, height: 1868 } }, UTF8ToString: () => JSON.stringify(sample)
    });
    lib.DartouCaptureScreenInfo(1);
    assert.equal(state.clipboard.length, 0);
    state.confirm = () => state.modal.success({ confirm: true });
    return state;
}

test('independent host, canvas, Unity and game readings, explicit copy only', () => {
    const state = run();
    assert.equal(state.legacy, 0);
    assert.match(state.modal.content, /34 逻辑点/);
    assert.match(state.modal.content, /78.22 \/ 38 px/);
    state.confirm();
    assert.equal(state.clipboard.length, 1);
    const raw = state.clipboard[0];
    assert(!raw.includes('DO_NOT_COPY'));
    const s = JSON.parse(raw);
    assert.equal(s.captureVersion, 1);
    assert(Number.isFinite(Date.parse(s.capturedAt)));
    assert.equal(s.wechat.pixelRatio, 3);
    assert.equal(s.runtime.devicePixelRatio, 2.3);
    assert.equal(s.runtime.canvasWidth, 863);
    assert.deepEqual(s.wechat.safeArea, info.safeArea);
    assert.deepEqual(s.wechat.menuButton, menu);
    assert.deepEqual(s.unity, unity);
});

test('cancel does not copy', () => {
    const state = run();
    state.modal.success({ cancel: true });
    assert.equal(state.clipboard.length, 0);
});

test('older host fallback, no fake game insets, optional menu', () => {
    const state = run({
        getDeviceInfo: null, getAppBaseInfo: null, getWindowInfo() { throw Error(); },
        getMenuButtonBoundingClientRect() { throw Error(); }
    }, { ...unity, hasLayout: false });
    state.confirm();
    const s = JSON.parse(state.clipboard[0]);
    assert.equal(state.legacy, 1);
    assert.equal(s.wechat.windowSource, 'getSystemInfoSync');
    assert.deepEqual(s.wechat.safeArea, info.safeArea);
    assert.equal(s.wechat.menuButton, null);
    assert.equal(s.unity.adaptMargin, null);
    assert.equal(s.unity.realAdaptMargin, null);
});

test('Android landscape, fractional DPR and missing safeArea stay raw', () => {
    const state = run({
        getDeviceInfo: () => ({ model: 'test', platform: 'android' }),
        getWindowInfo: () => ({ screenWidth: 892, screenHeight: 412, windowHeight: 380, pixelRatio: 2.625 }),
        getSystemInfoSync: null
    }, { ...unity, width: 2342, height: 998, cutouts: [{ x: 0, y: 351, width: 50, height: 49 }] });
    state.confirm();
    const s = JSON.parse(state.clipboard[0]);
    assert.equal(s.device.platform, 'android');
    assert.equal(s.wechat.pixelRatio, 2.625);
    assert.equal(s.wechat.windowHeight, 380);
    assert.equal(s.wechat.safeArea, null);
    assert.equal(s.unity.cutouts[0].x, 0);
    assert.match(state.modal.content, /未取得/);
});

test('clipboard errors do not claim success', () => {
    for (const setter of [opts => opts.fail(), () => { throw Error(); }, null]) {
        const state = run({ setClipboardData: setter });
        state.confirm();
        assert.match(state.toast, /复制失败/);
    }
});
