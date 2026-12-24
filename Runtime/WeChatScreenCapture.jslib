// One DeviceFile v1 per gesture. Never copy a complete host API response.
mergeInto(LibraryManager.library, {
    // Fail closed when the API is unavailable or the host reports an unknown environment.
    DartouIsWeChatDevelop: function () {
        try {
            if (typeof wx === 'undefined' || typeof wx.getAccountInfoSync !== 'function') return 0;
            var account = wx.getAccountInfoSync();
            return account && account.miniProgram && account.miniProgram.envVersion === 'develop' ? 1 : 0;
        } catch (e) { return 0; }
    },
    DartouCaptureScreenInfo__deps: ['DartouIsWeChatDevelop'],
    DartouCaptureScreenInfo: function (input) {
        if (_DartouIsWeChatDevelop() !== 1) return;
        function toast(text) {
            if (wx.showToast) wx.showToast({ title: text, icon: 'none', duration: 2500 });
        }
        function read(name) {
            try { return typeof wx[name] === 'function' ? wx[name]() : null; }
            catch (e) { return null; }
        }
        function valid(n) { return typeof n === 'number' && isFinite(n); }
        function text(value) {
            return typeof value === 'string' ? value.replace(/[\r\n\t]/g, ' ').trim() : '';
        }

        try {
            var sample = JSON.parse(UTF8ToString(input));
            var info = read('getDeviceInfo');
            var view = read('getWindowInfo');
            var legacy = (!info || !view || !view.safeArea) ? read('getSystemInfoSync') : null;
            info = info || legacy || {};
            if (!view || (!view.safeArea && legacy && legacy.safeArea)) view = legacy || {};
            var ratio = view.pixelRatio;
            var w = view.screenWidth, h = view.screenHeight;
            if (!valid(w) || !valid(h) || !valid(ratio) || ratio < 1 || ratio > 8) {
                toast('未取得有效的屏幕尺寸或倍率');
                return;
            }
            var width = Math.round(w * ratio), height = Math.round(h * ratio);
            if (width < 64 || height < 64 || width > 4096 || height > 4096) {
                toast('设备库支持每边 64 至 4096 像素');
                return;
            }

            // WeChat reports edges from the top left. Round the edges independently
            // so a fractional pixel ratio never pushes a rectangle off screen.
            function fromWeChat(r) {
                if (!r || !valid(r.left) || !valid(r.top) || !valid(r.right) || !valid(r.bottom) ||
                    r.left < 0 || r.top < 0 || r.right > w || r.bottom > h) return null;
                var left = Math.round(r.left * ratio), right = Math.round(r.right * ratio);
                var top = Math.round(r.top * ratio), bottom = Math.round(r.bottom * ratio);
                if (right <= left || bottom <= top) return null;
                return { x: left, y: height - bottom, width: right - left, height: bottom - top };
            }
            var safe = fromWeChat(view.safeArea);
            var menu = fromWeChat(read('getMenuButtonBoundingClientRect'));
            var brand = text(info.brand), model = text(info.model), platform = text(info.platform).toLowerCase();
            var name = model || brand || (width + ' × ' + height);
            if (brand && model && model.toLowerCase().indexOf(brand.toLowerCase()) !== 0)
                name = brand + ' ' + model;
            if (platform === 'devtools') name = '开发者工具 · ' + name;
            name = name.slice(0, 80);
            var screen = {
                width: width, height: height, simulate: !!safe,
                left: safe ? safe.x : 0, bottom: safe ? safe.y : 0,
                right: safe ? width - safe.x - safe.width : 0,
                top: safe ? height - safe.y - safe.height : 0,
                dpi: valid(sample.dpi) && sample.dpi > 0 && sample.dpi <= 2000 ? sample.dpi : 0,
                iosScale: platform === 'ios' ? ratio : 0, cutouts: []
            };
            if (menu) screen.capsule = menu;
            // Screen.cutouts already has a bottom-left origin, in player pixels.
            if (sample.width > 0 && sample.height > 0 && Array.isArray(sample.cutouts)) {
                var sx = width / sample.width, sy = height / sample.height;
                sample.cutouts.slice(0, 16).forEach(function (r) {
                    var x = Math.round(r.x * sx), y = Math.round(r.y * sy);
                    var x1 = Math.round((r.x + r.width) * sx), y1 = Math.round((r.y + r.height) * sy);
                    if (x >= 0 && y >= 0 && x1 <= width && y1 <= height && x1 > x && y1 > y)
                        screen.cutouts.push({ x: x, y: y, width: x1 - x, height: y1 - y });
                });
            }
            var device = { brand: brand, model: model, platform: platform, system: text(info.system), pixelRatio: ratio };
            var json = JSON.stringify({ version: 1, devices: [{ name: name, device: device, screen: screen }] });
            var summary = name + '\n' + width + ' × ' + height + ' px  ·  ' + ratio + '×' +
                (safe ? '\n安全区边距（px） 上 ' + screen.top + '  下 ' + screen.bottom +
                    '  左 ' + screen.left + '  右 ' + screen.right : '\n未取得安全区，导入后默认关闭模拟安全区') +
                '\n复制后可在模拟器的设备库中从剪贴板导入。';
            wx.showModal({
                title: '采集设备参数', content: summary, confirmText: '复制', cancelText: '取消',
                success: function (res) {
                    if (!res.confirm || _DartouIsWeChatDevelop() !== 1) return;
                    function failed() { toast('复制失败，请检查剪贴板权限后重试'); }
                    try {
                        wx.setClipboardData({ data: json, success: function () { toast('已复制设备 JSON'); }, fail: failed });
                    } catch (e) { failed(); }
                },
                fail: function () { toast('采集窗口打开失败，请重试'); }
            });
        } catch (e) { toast('设备数据采集失败，请重试'); }
    }
});
