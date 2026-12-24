// Run the actual Emscripten library with local WeChat API fixtures.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const script = fs.readFileSync(require.resolve('../../Runtime/WeChatScreenCapture.jslib'), 'utf8');
const env = envVersion => ({ miniProgram: { envVersion, appId: 'NOT_FOR_EXPORT' } });

const unity = {
    width: 863, height: 1868, dpi: 458,
    cutouts: [{ x: 100, y: 1800, width: 20, height: 40 }],
    // Also reject data from a stale player bridge.
    realAdaptMargin: { bottom: 78.21675 }, adaptMargin: { bottom: 38 }
};
const info = {
    brand: 'Apple', model: 'iPhone X', platform: 'ios', system: 'iOS',
    screenWidth: 375, screenHeight: 812, windowWidth: 375, windowHeight: 812,
    pixelRatio: 3, safeArea: { left: 0, top: 44, right: 375, bottom: 778, width: 375, height: 734 },
    version: '8.0', SDKVersion: '3.0', unrelated: 'DO_NOT_COPY'
};
const menu = { left: 281, top: 48, right: 368, bottom: 80, width: 87, height: 32 };
function run(overrides = {}, sample = unity) {
    const state = { clipboard: [], legacy: 0, reads: 0 };
    const wx = {
        getAccountInfoSync: () => env('develop'),
        getWindowInfo: () => info, getDeviceInfo: () => info, getAppBaseInfo: () => info,
        getSystemInfoSync() { ++state.legacy; return info; },
        getMenuButtonBoundingClientRect: () => menu,
        showModal(opts) { state.modal = opts; },
        setClipboardData(opts) { state.clipboard.push(opts.data); opts.success(); },
        showToast(opts) { state.toast = opts.title; },
        ...overrides
    };
    const lib = {};
    const context = {
        LibraryManager: { library: lib }, mergeInto: Object.assign, wx: overrides === null ? undefined : wx,
        window: { devicePixelRatio: 2.3, innerWidth: 375, innerHeight: 812 },
        GameGlobal: { canvas: { width: 863, height: 1868 } },
        UTF8ToString: () => { ++state.reads; return JSON.stringify(sample); }
    };
    vm.runInNewContext(script, context);
    for (const dep of lib.DartouCaptureScreenInfo__deps) context['_' + dep] = lib[dep];
    state.enabled = lib.DartouIsWeChatDevelop();
    lib.DartouCaptureScreenInfo(1);
    assert.equal(state.clipboard.length, 0);
    state.confirm = () => state.modal.success({ confirm: true });
    return state;
}

if (process.argv[2] === '--write-fixture') {
    const s = run();
    s.confirm();
    fs.writeFileSync(process.argv[3], s.clipboard[0]);
    process.exit(0);
}

test('only the exact WeChat develop environment enables capture', () => {
    assert.equal(run().enabled, 1);
    for (const blocked of [null, { getAccountInfoSync: undefined },
        { getAccountInfoSync() { throw Error('not ready'); } },
        { getAccountInfoSync: () => null }, { getAccountInfoSync: () => ({ envVersion: 'develop' }) },
        ...['trial', 'release', 'debug', 'Develop', 'develop ', '', null, undefined]
            .map(version => ({ getAccountInfoSync: () => env(version) }))]) {
        let queries = 0;
        function denied() { ++queries; throw Error('blocked host was queried'); }
        const state = run(blocked && { ...blocked, getDeviceInfo: denied, getWindowInfo: denied,
            getMenuButtonBoundingClientRect: denied, getSystemInfoSync: denied });
        assert.equal(state.enabled, 0);
        assert.equal(queries, 0);
        assert.equal(state.reads, 0);
        assert.equal(state.modal, undefined);
        assert.equal(state.toast, undefined);
        assert.equal(state.clipboard.length, 0);
    }
});

test('capture and confirmation recheck the host environment', () => {
    let calls = 0;
    const changed = run({ getAccountInfoSync: () => env(++calls === 1 ? 'develop' : 'release') });
    assert.equal(changed.enabled, 1);
    assert.equal(changed.reads, 0);
    assert.equal(changed.modal, undefined);
    let version = 'develop';
    const state = run({ getAccountInfoSync: () => env(version) });
    version = 'trial';
    state.confirm();
    assert.equal(state.clipboard.length, 0);
});

test('native DeviceFile, uncorrected iPhone X safe area and left-bottom rectangles', () => {
    const state = run();
    assert.equal(state.legacy, 0);
    assert.match(state.modal.content, /1125 × 2436/);
    assert.match(state.modal.content, /下 102/);
    assert.doesNotMatch(state.modal.content, /游戏|布局|Unity|画布/);
    state.confirm();
    assert.equal(state.clipboard.length, 1);
    const data = JSON.parse(state.clipboard[0]);
    assert.deepEqual(data, { version: 1, devices: [{
        name: 'Apple iPhone X',
        device: {brand: 'Apple', model: 'iPhone X', platform: 'ios', system: 'iOS', pixelRatio: 3},
        screen: {
            width: 1125, height: 2436, simulate: true, top: 132, bottom: 102, left: 0, right: 0,
            dpi: 458, iosScale: 3, cutouts: [{ x: 130, y: 2347, width: 26, height: 52 }],
            capsule: { x: 843, y: 2196, width: 261, height: 96 }
        }
    }] });
});

test('cancel does not copy', () => {
    const state = run();
    state.modal.success({ cancel: true });
    assert.equal(state.clipboard.length, 0);
});

test('legacy host API fallback, original edges and no invented capsule', () => {
    const state = run({
        getDeviceInfo: null, getWindowInfo() { throw Error(); },
        getMenuButtonBoundingClientRect() { throw Error(); }
    });
    state.confirm();
    const raw = state.clipboard[0];
    assert.equal(state.legacy, 1);
    assert(!raw.includes('DO_NOT_COPY'));
    const entry = JSON.parse(raw).devices[0];
    assert.equal(entry.screen.bottom, 102);
    assert.equal(entry.screen.capsule, undefined);
});

test('Android landscape and fractional DPR use physical screen boundaries', () => {
    const state = run({
        getDeviceInfo: () => ({ model: 'Test 1', brand: 'Test', platform: 'android' }),
        getWindowInfo: () => ({ screenWidth: 892, screenHeight: 412, windowHeight: 380, pixelRatio: 2.625,
            safeArea: {left: 19, top: 0, right: 890, bottom: 400} }),
        getMenuButtonBoundingClientRect: () => ({ left: 0, top: 0, bottom: 0, right: 0 })
    }, { width: 1600, height: 730, dpi: 0, cutouts: [] });
    state.confirm();
    const entry = JSON.parse(state.clipboard[0]).devices[0];
    assert.equal(entry.name, 'Test 1');
    assert.equal(entry.device.pixelRatio, 2.625);
    assert.deepEqual(entry.screen, {
        width: 2342, height: 1082, left: 50, right: 6, top: 0, bottom: 32,
        simulate: true, iosScale: 0, dpi: 0, cutouts: []
    });
});

test('unknown safe area remains off and unavailable dimensions prevent copying', () => {
    const state = run({getWindowInfo: () => ({...info, safeArea: null}), getSystemInfoSync: null});
    state.confirm();
    assert.equal(JSON.parse(state.clipboard[0]).devices[0].screen.simulate, false);
    assert.match(state.modal.content, /未取得/);
    for (const pixelRatio of [null, 0, -1, 8, NaN]) {
        const invalid = run({getWindowInfo: () => ({...info, pixelRatio})});
        assert.equal(invalid.modal, undefined);
        assert(invalid.toast);
    }
});

test('clipboard errors do not claim success', () => {
    for (const setter of [opts => opts.fail(), () => { throw Error(); }, null]) {
        const state = run({ setClipboardData: setter });
        state.confirm();
        assert.match(state.toast, /复制失败/);
    }
});
