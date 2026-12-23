// Called once per deliberate gesture. Keep the wx objects out of the result;
// even a legacy getSystemInfoSync response may contain unrelated settings.
mergeInto(LibraryManager.library, {
    DartouCaptureScreenInfo: function (input) {
        if (typeof wx === 'undefined') return;
        function toast(text) {
            if (wx.showToast) wx.showToast({ title: text, icon: 'none', duration: 2500 });
        }
        function read(name) {
            try { return typeof wx[name] === 'function' ? wx[name]() : null; }
            catch (e) { return null; }
        }
        function number(n) {
            return typeof n === 'number' && isFinite(n) ? n : null;
        }
        function rect(r) {
            return r ? { left: number(r.left), top: number(r.top), right: number(r.right),
                bottom: number(r.bottom), width: number(r.width), height: number(r.height) } : null;
        }
        function decimal(n) { return Math.round(n * 100) / 100; }

        try {
            var unity = JSON.parse(UTF8ToString(input));
            if (!unity.hasLayout) unity.realAdaptMargin = unity.adaptMargin = null;
            var device = read('getDeviceInfo');
            var app = read('getAppBaseInfo');
            var view = read('getWindowInfo');
            var legacy = (!device || !app || !view || !view.safeArea) ? read('getSystemInfoSync') : null;
            device = device || legacy || {};
            app = app || legacy || {};
            var fallback = !view || (!view.safeArea && legacy && legacy.safeArea);
            if (fallback) view = legacy || {};
            var win = typeof window === 'undefined' ? {} : window;
            var surface = typeof GameGlobal !== 'undefined' && GameGlobal.canvas ||
                (typeof canvas !== 'undefined' && canvas) || win.canvas || {};
            var safe = rect(view.safeArea);
            var snapshot = {
                captureVersion: 1,
                source: 'wechat-minigame',
                capturedAt: new Date().toISOString(),
                device: { brand: device.brand || null, model: device.model || null,
                    platform: device.platform || null, system: device.system || null },
                wechat: { version: app.version || null, SDKVersion: app.SDKVersion || null,
                    windowSource: fallback ? (legacy ? 'getSystemInfoSync' : null) : 'getWindowInfo',
                    screenWidth: number(view.screenWidth), screenHeight: number(view.screenHeight),
                    screenTop: number(view.screenTop), statusBarHeight: number(view.statusBarHeight),
                    windowWidth: number(view.windowWidth), windowHeight: number(view.windowHeight),
                    pixelRatio: number(view.pixelRatio), safeArea: safe,
                    menuButton: rect(read('getMenuButtonBoundingClientRect')) },
                runtime: { devicePixelRatio: number(win.devicePixelRatio),
                    innerWidth: number(win.innerWidth), innerHeight: number(win.innerHeight),
                    canvasWidth: number(surface.width), canvasHeight: number(surface.height) },
                unity: unity
            };
            var wxBottom = safe && safe.bottom !== null && number(view.screenHeight) !== null
                ? decimal(view.screenHeight - safe.bottom) + ' 逻辑点' : '未取得';
            var summary = (device.platform === 'devtools' ? '开发者工具 · ' : '') +
                (device.model || '未知设备') + '  ' + unity.width + ' × ' + unity.height + ' px' +
                '\n微信底部 ' + wxBottom + '，Unity 安全区底部 ' + decimal(unity.safeArea.y) + ' px' +
                (unity.hasLayout ? '\n游戏原始 / 布局底边距 ' + decimal(unity.realAdaptMargin.bottom) +
                    ' / ' + decimal(unity.adaptMargin.bottom) + ' px' : '\n未取得游戏布局边距') +
                '\n复制机型、系统版本与屏幕数据到剪贴板？';
            var json = JSON.stringify(snapshot);
            wx.showModal({
                title: '屏幕数据采集',
                content: summary,
                confirmText: '复制',
                cancelText: '取消',
                success: function (res) {
                    if (!res.confirm) return;
                    function failed() { toast('复制失败，请检查剪贴板权限后重试'); }
                    try {
                        wx.setClipboardData({ data: json, success: function () { toast('已复制屏幕数据'); }, fail: failed });
                    } catch (e) { failed(); }
                },
                fail: function () { toast('采集窗口打开失败，请重试'); }
            });
        } catch (e) { toast('屏幕数据采集失败，请重试'); }
    }
});
