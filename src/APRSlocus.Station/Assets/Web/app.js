/* APRSlocus Station — 地图渲染（MapLibre 底图 + Canvas 台站图层） */
(function () {
  'use strict';

  var map = null;
  var overlay = document.getElementById('overlay');
  var ctx = overlay.getContext('2d');
  var tip = document.getElementById('tip');
  var menu = document.getElementById('menu');
  var err = document.getElementById('err');
  var errmsg = document.getElementById('errmsg');

  var stations = new Map();
  var selected = null;
  var hovered = null;
  var myPos = null;
  var radiusKm = 0;
  var track = [];
  var datum = 'wgs84';
  var styleName = 'dark';
  var opts = { clustering: true, labels: true, weather: true };
  var ready = false;
  var initialized = false;
  var lang = 'zh-CN';
  function L(zh, en) { return lang === 'en-US' ? en : zh; }
  var hitList = [];
  var pending = [];
  var dpr = Math.max(1, window.devicePixelRatio || 1);

  var COLORS = {
    online: '#22c55e', moving: '#f59e0b', stopped: '#94a3b8',
    emergency: '#ef4444', offline: '#64748b'
  };

  var EMOJI = {
    '>': '🚗', '<': '🏍', 'j': '🚙', 'k': '🚚', 'x': '🚐', '-': '🏠', '_': '🌡',
    '#': '📡', '&': '🛰', 'R': '🔁', 'W': '🌦', 'w': '🌧', '!': '⚠', '/': '📍',
    '=': '🚢', '^': '✈', 'a': '🚑', 'b': '🚌', 'c': '🚢', 'f': '🚒', 'g': '⛵',
    'h': '🏥', 'i': '📻', 'n': '⛺', 'o': '🚁', 'p': '🅿', 'r': '⛽', 's': '🚉',
    't': '🌲', 'u': '🚇', 'v': '🚓', 'y': '📶', '[': '👤', 'N': '💠', 'S': '🛰',
    'T': '📞', 'U': '🌤', 'X': '🔧'
  };

  var STYLES = {
    dark: {
      bg: '#050506',
      tiles: ['https://webrd01.is.autonavi.com/appmaptile?lang=zh_cn&size=1&scale=1&style=8&x={x}&y={y}&z={z}',
              'https://webrd02.is.autonavi.com/appmaptile?lang=zh_cn&size=1&scale=1&style=8&x={x}&y={y}&z={z}',
              'https://webrd03.is.autonavi.com/appmaptile?lang=zh_cn&size=1&scale=1&style=8&x={x}&y={y}&z={z}',
              'https://webrd04.is.autonavi.com/appmaptile?lang=zh_cn&size=1&scale=1&style=8&x={x}&y={y}&z={z}'],
      attribution: '高德地图',
      datum: 'gcj02'
    },
    light: {
      bg: '#eef3f8',
      tiles: ['https://webrd01.is.autonavi.com/appmaptile?lang=zh_cn&size=1&scale=1&style=8&x={x}&y={y}&z={z}',
              'https://webrd02.is.autonavi.com/appmaptile?lang=zh_cn&size=1&scale=1&style=8&x={x}&y={y}&z={z}',
              'https://webrd03.is.autonavi.com/appmaptile?lang=zh_cn&size=1&scale=1&style=8&x={x}&y={y}&z={z}',
              'https://webrd04.is.autonavi.com/appmaptile?lang=zh_cn&size=1&scale=1&style=8&x={x}&y={y}&z={z}'],
      attribution: '高德地图',
      datum: 'gcj02'
    },
    osm: {
      bg: '#e8eef4',
      tiles: ['https://tile.openstreetmap.org/{z}/{x}/{y}.png'],
      attribution: '© OpenStreetMap contributors'
    },
    satellite: {
      bg: '#0a0a0b',
      tiles: ['https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}'],
      labels: ['https://server.arcgisonline.com/ArcGIS/rest/services/Reference/World_Boundaries_and_Places/MapServer/tile/{z}/{y}/{x}'],
      attribution: 'Esri, Maxar, Earthstar Geographics'
    },
    gaode: {
      bg: '#eef3f8',
      tiles: ['https://webrd01.is.autonavi.com/appmaptile?lang=zh_cn&size=1&scale=1&style=8&x={x}&y={y}&z={z}',
              'https://webrd02.is.autonavi.com/appmaptile?lang=zh_cn&size=1&scale=1&style=8&x={x}&y={y}&z={z}',
              'https://webrd03.is.autonavi.com/appmaptile?lang=zh_cn&size=1&scale=1&style=8&x={x}&y={y}&z={z}',
              'https://webrd04.is.autonavi.com/appmaptile?lang=zh_cn&size=1&scale=1&style=8&x={x}&y={y}&z={z}'],
      attribution: '高德地图',
      datum: 'gcj02'
    },
    gaodeSat: {
      bg: '#0a0a0b',
      tiles: ['https://webst01.is.autonavi.com/appmaptile?style=6&x={x}&y={y}&z={z}',
              'https://webst02.is.autonavi.com/appmaptile?style=6&x={x}&y={y}&z={z}',
              'https://webst03.is.autonavi.com/appmaptile?style=6&x={x}&y={y}&z={z}',
              'https://webst04.is.autonavi.com/appmaptile?style=6&x={x}&y={y}&z={z}'],
      attribution: '高德地图',
      datum: 'gcj02'
    }
  };

  function post(obj) {
    if (window.chrome && window.chrome.webview) window.chrome.webview.postMessage(obj);
  }

  window.addEventListener('error', function (e) {
    post({ type: 'jserror', message: String(e.message || e.error || 'unknown'), line: e.lineno || 0 });
  });

  // ───────────── 坐标系 ─────────────
  var PI = Math.PI, AXIS = 6378245.0, EE = 0.00669342162296594323;
  function outOfChina(lat, lon) {
    return lon < 72.004 || lon > 137.8347 || lat < 0.8293 || lat > 55.8271;
  }
  function tLat(x, y) {
    var r = -100 + 2 * x + 3 * y + 0.2 * y * y + 0.1 * x * y + 0.2 * Math.sqrt(Math.abs(x));
    r += (20 * Math.sin(6 * x * PI) + 20 * Math.sin(2 * x * PI)) * 2 / 3;
    r += (20 * Math.sin(y * PI) + 40 * Math.sin(y / 3 * PI)) * 2 / 3;
    r += (160 * Math.sin(y / 12 * PI) + 320 * Math.sin(y * PI / 30)) * 2 / 3;
    return r;
  }
  function tLon(x, y) {
    var r = 300 + x + 2 * y + 0.1 * x * x + 0.1 * x * y + 0.1 * Math.sqrt(Math.abs(x));
    r += (20 * Math.sin(6 * x * PI) + 20 * Math.sin(2 * x * PI)) * 2 / 3;
    r += (20 * Math.sin(x * PI) + 40 * Math.sin(x / 3 * PI)) * 2 / 3;
    r += (150 * Math.sin(x / 12 * PI) + 300 * Math.sin(x / 30 * PI)) * 2 / 3;
    return r;
  }
  function wgs2gcj(lat, lon) {
    if (outOfChina(lat, lon)) return [lat, lon];
    var dLat = tLat(lon - 105, lat - 35), dLon = tLon(lon - 105, lat - 35);
    var rad = lat / 180 * PI, magic = Math.sin(rad);
    magic = 1 - EE * magic * magic;
    var sq = Math.sqrt(magic);
    dLat = dLat * 180 / ((AXIS * (1 - EE)) / (magic * sq) * PI);
    dLon = dLon * 180 / (AXIS / sq * Math.cos(rad) * PI);
    return [lat + dLat, lon + dLon];
  }
  function toDisp(lat, lon) { return datum === 'gcj02' ? wgs2gcj(lat, lon) : [lat, lon]; }
  function fromDisp(lat, lon) {
    if (datum !== 'gcj02') return [lat, lon];
    var g = wgs2gcj(lat, lon);
    return [lat * 2 - g[0], lon * 2 - g[1]];
  }

  function makeStyle(name) {
    var s = STYLES[name] || STYLES.dark;    var sources = {
      base: {
        type: 'raster',
        tiles: s.tiles,
        tileSize: 256,
        attribution: s.attribution,
        maxzoom: 18
      }
    };
    var layers = [
      { id: 'bg', type: 'background', paint: { 'background-color': s.bg } },
      { id: 'base', type: 'raster', source: 'base', paint: { 'raster-opacity': 1 } }
    ];
    if (s.labels) {
      sources.labels = {
        type: 'raster',
        tiles: s.labels,
        tileSize: 256,
        maxzoom: 18
      };
      layers.push({ id: 'labels', type: 'raster', source: 'labels', paint: { 'raster-opacity': 0.9 } });
    }
    return { version: 8, sources: sources, layers: layers };
  }

  // ───────────── 初始化 ─────────────
  function init(msg) {
    if (initialized) return;
    initialized = true;
    styleName = msg.style || 'dark';
    datum = msg.datum || (STYLES[styleName].datum || 'wgs84');
    opts.clustering = msg.clustering !== false;
    opts.labels = msg.labels !== false;
    radiusKm = msg.radius || 0;
    lang = msg.language || lang;
    applyLanguage();
    document.body.classList.toggle('light', msg.theme === 'light');
    var datumEl = document.getElementById('c-datum');
    if (datumEl) datumEl.textContent = datum === 'gcj02' ? 'GCJ-02' : 'WGS-84';

    if (!window.maplibregl) {
      err.style.display = 'flex';
      errmsg.textContent = 'MapLibre 资源缺失';
      return;
    }
    try {
      map = new maplibregl.Map({
        container: 'map',
        style: makeStyle(styleName),
        center: [msg.lon || 105, msg.lat || 34],
        zoom: msg.zoom || 4,
        minZoom: 2,
        maxZoom: 18,
        attributionControl: false,
        dragRotate: false,
        pitchWithRotate: false,
        renderWorldCopies: true
      });
      applyMapFilter();
      map.addControl(new maplibregl.ScaleControl({ unit: 'metric' }), 'bottom-left');
      map.addControl(new maplibregl.AttributionControl({ compact: true }), 'bottom-right');
      try { initUI(msg); } catch (err) { post({ type: 'jserror', message: 'initUI: ' + (err && err.message) }); }
      ready = true;
      flushPending();
      post({ type: 'ready' });

      map.on('load', function () {
        resized();
        draw();
        post({ type: 'ready' });
      });
      map.on('move', function () {
        var c = map.getCenter();
        var w = fromDisp(c.lat, c.lng);
        post({ type: 'move', lat: w[0], lng: w[1], zoom: map.getZoom() });
        var pos = document.getElementById('c-pos');
        if (pos) pos.textContent = w[0].toFixed(5) + ', ' + w[1].toFixed(5);
        var z = document.getElementById('c-zoom');
        if (z) z.textContent = 'z' + Math.round(map.getZoom());
        scheduleDraw();
      });
      map.on('zoom', scheduleDraw);
      map.on('resize', resized);
      map.on('click', onMapClick);
      map.on('mousemove', onMouseMove);
      map.on('mouseout', function () { hideTip(); });
      map.getCanvas().addEventListener('contextmenu', onContextMenu);
      window.addEventListener('resize', resized);
      setInterval(draw, 1000); // 呼吸动画/时间刷新

      ready = true;
      flushPending();
    } catch (e) {
      err.style.display = 'flex';
      errmsg.textContent = (e && e.message) || String(e);
    }
  }

  function flushPending() {
    while (pending.length && ready) {
      var m = pending.shift();
      handle(m);
    }
  }

  // ───────────── 消息处理 ─────────────
  function handle(msg) {
    if (!msg || !msg.type) return;
    if (!ready && msg.type !== 'init') { pending.push(msg); return; }
    switch (msg.type) {
      case 'init':
        init(msg);
        break;
      case 'stations':
        applyStations(msg.items || []);
        break;
      case 'track':
        track = msg.points || [];
        selected = msg.call || selected;
        scheduleDraw();
        break;
      case 'mypos':
        myPos = (msg.lat == null || msg.lon == null) ? null : { lat: msg.lat, lon: msg.lon };
        radiusKm = msg.radius || radiusKm;
        renderUI();
        scheduleDraw();
        break;
      case 'select':
        selected = msg.call || null;
        renderUI();
        scheduleDraw();
        break;
      case 'fly':
        if (map) {
          var d = toDisp(msg.lat, msg.lon);
          map.flyTo({ center: [d[1], d[0]], zoom: msg.zoom || map.getZoom(), duration: 700 });
        }
        break;
      case 'style':
        styleName = msg.style;
        datum = msg.datum || (STYLES[styleName] && STYLES[styleName].datum) || 'wgs84';
        if (map) { map.setStyle(makeStyle(styleName)); applyMapFilter(); }
        scheduleDraw();
        break;
      case 'options':
        opts.clustering = msg.clustering !== false;
        opts.labels = msg.labels !== false;
        opts.weather = msg.weather !== false;
        radiusKm = msg.radius || 0;
        scheduleDraw();
        break;
      case 'zoom':
        if (map) map[msg.dir === 'in' ? 'zoomIn' : 'zoomOut']({ duration: 250 });
        break;
    }
  }

  function applyStations(items) {
    stations.clear();
    for (var i = 0; i < items.length; i++) {
      var it = items[i];
      if (!it || it.length < 3) continue;
      stations.set(it[0], {
        call: it[0], lat: it[1], lon: it[2], status: it[3], symbol: it[4],
        label: it[5], fav: !!it[6], type: it[7], age: it[8],
        speed: it[9], alt: it[10], locus: !!it[11], object: !!it[12],
        comment: it[13] || '', grid: it[14] || '', tocall: it[15] || '',
        path: it[16] || '', packets: it[17] || 0, symbolTable: it[18] || '/'
      });
    }
    renderUI();
    scheduleDraw();
  }

  // ───────────── 绘制 ─────────────
  var drawQueued = false;
  function scheduleDraw() {
    if (drawQueued) return;
    drawQueued = true;
    requestAnimationFrame(function () { drawQueued = false; draw(); });
  }

  function resized() {
    dpr = Math.max(1, window.devicePixelRatio || 1);
    overlay.width = Math.round(overlay.clientWidth * dpr);
    overlay.height = Math.round(overlay.clientHeight * dpr);
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    scheduleDraw();
  }

  function statusColor(s) {
    if (document.body.classList.contains('light')) {
      return { online: '#16a34a', moving: '#d97706', stopped: '#64748b', offline: '#94a3b8', emergency: '#dc2626' }[s] || '#94a3b8';
    }
    return COLORS[s] || COLORS.offline;
  }

  var iconCache = {};
  function iconKey(s) {
    var table = (s.symbolTable || '/').charCodeAt(0) || 47;
    var sym = (s.symbol || '>').charCodeAt(0) || 62;
    return table.toString(16).padStart(2, '0') + sym.toString(16).padStart(2, '0');
  }
  function iconSrc(s) { return 'syms/' + iconKey(s) + '.png'; }
  function getIcon(s) {
    var key = iconKey(s);
    if (iconCache[key]) return iconCache[key];
    var img = new Image();
    img.onload = function () { scheduleDraw(); };
    img.src = 'syms/' + key + '.png';
    iconCache[key] = img;
    return img;
  }

  function draw() {
    if (!map || !ctx) return;
    var w = overlay.clientWidth, h = overlay.clientHeight;
    ctx.clearRect(0, 0, w, h);
    if (overlay.width !== Math.round(w * dpr) || overlay.height !== Math.round(h * dpr)) resized();

    drawRadius();
    drawTrack();
    drawStations();
    drawMyPosition();
    if (hovered) drawTooltip();
  }

  function drawRadius() {
    if (!myPos || !radiusKm) return;
    var c = map.project([toDisp(myPos.lat, myPos.lon)[1], toDisp(myPos.lat, myPos.lon)[0]]);
    var edge = destination(myPos.lat, myPos.lon, 90, radiusKm);
    var e = map.project([toDisp(edge[0], edge[1])[1], toDisp(edge[0], edge[1])[0]]);
    var rx = Math.abs(e.x - c.x);
    var ry = Math.abs(e.y - c.y);
    if (rx < 3 || ry < 3) return;
    ctx.save();
    var light = document.body.classList.contains('light');
    ctx.beginPath();
    ctx.ellipse(c.x, c.y, rx, ry, 0, 0, Math.PI * 2);
    ctx.fillStyle = light ? 'rgba(0,0,0,0.035)' : 'rgba(255,255,255,0.035)';
    ctx.fill();
    ctx.setLineDash([5, 6]);
    ctx.strokeStyle = light ? 'rgba(0,0,0,0.28)' : 'rgba(255,255,255,0.28)';
    ctx.lineWidth = 1;
    ctx.stroke();
    ctx.restore();
  }

  function drawTrack() {
    if (!track || track.length < 2) return;
    ctx.save();
    ctx.beginPath();
    var started = false;
    for (var i = 0; i < track.length; i++) {
      var p = toDisp(track[i][0], track[i][1]);
      var q = map.project([p[1], p[0]]);
      if (!started) { ctx.moveTo(q.x, q.y); started = true; }
      else ctx.lineTo(q.x, q.y);
    }
    ctx.strokeStyle = document.body.classList.contains('light') ? 'rgba(9,9,11,0.8)' : 'rgba(255,255,255,0.8)';
    ctx.lineWidth = 2.2;
    ctx.lineJoin = 'round';
    ctx.shadowColor = document.body.classList.contains('light') ? 'rgba(0,0,0,0.3)' : 'rgba(255,255,255,0.35)';
    ctx.shadowBlur = 6;
    ctx.stroke();
    ctx.shadowBlur = 0;
    // 轨迹点
    ctx.fillStyle = 'rgba(255,255,255,0.9)';
    for (var j = 0; j < track.length; j += Math.max(1, Math.floor(track.length / 120))) {
      var pp = toDisp(track[j][0], track[j][1]);
      var qq = map.project([pp[1], pp[0]]);
      ctx.beginPath();
      ctx.arc(qq.x, qq.y, 1.6, 0, Math.PI * 2);
      ctx.fill();
    }
    ctx.restore();
  }

  function drawStations() {
    hitList = [];
    if (!stations.size) return;
    var w = overlay.clientWidth, h = overlay.clientHeight;
    var zoom = map.getZoom();
    var cluster = opts.clustering && zoom < 8.5;
    var groups = null;
    if (cluster) groups = new Map();

    stations.forEach(function (s) {
      var d = toDisp(s.lat, s.lon);
      var p = map.project([d[1], d[0]]);
      if (p.x < -40 || p.y < -40 || p.x > w + 40 || p.y > h + 40) return;
      if (cluster) {
        var cell = 58;
        var key = Math.floor(p.x / cell) + ':' + Math.floor(p.y / cell);
        var g = groups.get(key);
        if (!g) { g = { x: 0, y: 0, n: 0, list: [] }; groups.set(key, g); }
        g.x += p.x; g.y += p.y; g.n++; g.list.push(s);
      } else {
        drawMarker(s, p.x, p.y, zoom);
      }
    });

    if (groups) {
      groups.forEach(function (g) {
        if (g.n === 1) { drawMarker(g.list[0], g.x, g.y, zoom); return; }
        var x = g.x / g.n, y = g.y / g.n;
        var r = Math.min(26, 12 + Math.log(g.n + 1) * 3.2);
        ctx.save();
        ctx.beginPath();
        ctx.arc(x, y, r, 0, Math.PI * 2);
        var lc = document.body.classList.contains('light');
        ctx.fillStyle = lc ? 'rgba(9,9,11,0.06)' : 'rgba(255,255,255,0.18)';
        ctx.fill();
        ctx.strokeStyle = lc ? 'rgba(9,9,11,0.5)' : 'rgba(255,255,255,0.75)';
        ctx.lineWidth = 1.5;
        ctx.stroke();
        ctx.fillStyle = '#fafafa';
        ctx.font = '600 ' + Math.max(11, Math.min(15, r * 0.72)) + 'px "Segoe UI", sans-serif';
        ctx.textAlign = 'center';
        ctx.textBaseline = 'middle';
        ctx.fillText(g.n > 999 ? '999+' : String(g.n), x, y + 0.5);
        ctx.restore();
        hitList.push({ x: x, y: y, r: r + 4, cluster: g.list, call: null });
      });
    }
  }

  function drawMarker(s, x, y, zoom) {
    var isSel = selected === s.call;
    var isHover = hovered && hovered.call === s.call;
    var size = isSel ? 30 : 25;
    ctx.save();
    if (s.status === 'offline') ctx.globalAlpha = 0.55;

    if (isSel) {
      ctx.beginPath();
      ctx.arc(x, y, size / 2 + 7, 0, Math.PI * 2);
      ctx.fillStyle = 'rgba(255,255,255,0.14)';
      ctx.fill();
      ctx.strokeStyle = 'rgba(255,255,255,0.92)';
      ctx.lineWidth = 2;
      ctx.stroke();
    }

    ctx.beginPath();
    ctx.arc(x, y + 1.5, size / 2 + 1, 0, Math.PI * 2);
    ctx.fillStyle = 'rgba(0,0,0,0.55)';
    ctx.fill();

    ctx.beginPath();
    ctx.arc(x, y, size / 2, 0, Math.PI * 2);
    ctx.fillStyle = '#fafafa';
    ctx.fill();
    ctx.strokeStyle = (isHover || isSel) ? '#ffffff' : '#09090b';
    ctx.lineWidth = isSel ? 2.5 : 1.2;
    ctx.stroke();

    var icon = getIcon(s);
    if (icon && icon.complete && icon.naturalWidth) {
      var isz = size * 0.80;
      ctx.drawImage(icon, x - isz / 2, y - isz / 2, isz, isz);
    } else {
      var emoji = EMOJI[s.symbol] || '●';
      ctx.font = Math.round(size * 0.52) + 'px "Segoe UI Emoji", "Microsoft YaHei UI", sans-serif';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.fillStyle = '#09090b';
      ctx.fillText(emoji, x, y + 0.5);
    }

    // status dot
    ctx.beginPath();
    ctx.arc(x + size * 0.40, y - size * 0.40, 3.4, 0, Math.PI * 2);
    ctx.fillStyle = statusColor(s.status);
    ctx.fill();
    ctx.strokeStyle = '#09090b';
    ctx.lineWidth = 1.2;
    ctx.stroke();

    if (s.fav) {
      ctx.font = '11px "Segoe UI Symbol", sans-serif';
      ctx.fillStyle = '#fafafa';
      ctx.textAlign = 'center';
      ctx.fillText('★', x - size * 0.58, y - size * 0.38);
    }

    var showLabel = isSel || isHover ||
      (opts.labels && (zoom >= 6.5 || (s.locus && zoom >= 5)));
    if (showLabel) {
      var text = s.label || s.call;
      ctx.font = '600 11px "Microsoft YaHei UI", "Segoe UI", sans-serif';
      var tw = ctx.measureText(text).width;
      var ly = y + size / 2 + 5;
      roundRect(x - tw / 2 - 5, ly, tw + 10, 17, 5);
      ctx.fillStyle = isSel ? 'rgba(20,20,22,0.96)' : 'rgba(9,9,11,0.84)';
      ctx.fill();
      ctx.strokeStyle = isSel ? 'rgba(255,255,255,0.75)' : 'rgba(255,255,255,0.16)';
      ctx.lineWidth = 1;
      ctx.stroke();
      ctx.fillStyle = '#fafafa';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.fillText(text, x, ly + 9);
    }
    ctx.restore();

    hitList.push({ x: x, y: y, r: size / 2 + 4, call: s.call, s: s });
  }

  function drawMyPosition() {
    if (!myPos) return;
    var d = toDisp(myPos.lat, myPos.lon);
    var p = map.project([d[1], d[0]]);
    var pulse = (Math.sin(Date.now() / 450) + 1) / 2;
    ctx.save();
    ctx.beginPath();
    ctx.arc(p.x, p.y, 12 + pulse * 10, 0, Math.PI * 2);
    ctx.fillStyle = 'rgba(255,255,255,' + (0.16 - pulse * 0.08) + ')';
    ctx.fill();
    ctx.beginPath();
    ctx.arc(p.x, p.y, 6.5, 0, Math.PI * 2);
    ctx.fillStyle = '#fafafa';
    ctx.fill();
    ctx.strokeStyle = '#09090b';
    ctx.lineWidth = 2;
    ctx.stroke();
    ctx.restore();
  }

  function drawTooltip() {
    if (!hov) return;
    var s = hovered;
    if (!s) return;
    var d = toDisp(s.lat, s.lon);
    var p = map.project([d[1], d[0]]);
    tip.style.display = 'block';
    var dist = myPos ? haversine(myPos.lat, myPos.lon, s.lat, s.lon) : null;
    var html = '<div class="c">' + esc(s.call) + '</div>' +
      '<div class="m">' + esc(s.type || '') + ' · ' + esc(statusText(s.status)) +
      (dist != null ? ' · ' + (dist < 1 ? Math.round(dist * 1000) + ' m' : dist.toFixed(1) + ' km') : '') + '</div>';
    if (s.comment) html += '<div class="m">' + esc(s.comment) + '</div>';
    if (s.speed != null) html += '<div class="m">' + Math.round(s.speed) + ' km/h' + (s.alt != null ? ' · ' + Math.round(s.alt) + ' m' : '') + '</div>';
    if (s.age != null) html += '<div class="m">' + ageText(s.age) + '</div>';
    tip.innerHTML = html;
    var left = p.x + 16, top = p.y - 10;
    if (left + 330 > overlay.clientWidth) left = p.x - 336;
    if (top + 90 > overlay.clientHeight) top = overlay.clientHeight - 96;
    tip.style.left = Math.max(4, left) + 'px';
    tip.style.top = Math.max(4, top) + 'px';
  }

  var hov = null;
  function drawTooltipLegacy() {}

  // ───────────── 交互 ─────────────
  function hitTest(x, y) {
    var best = null, bestD = 1e9;
    for (var i = 0; i < hitList.length; i++) {
      var h = hitList[i];
      var dx = x - h.x, dy = y - h.y;
      var d = Math.sqrt(dx * dx + dy * dy);
      if (d <= h.r && d < bestD) { best = h; bestD = d; }
    }
    return best;
  }

  function onMapClick(e) {
    hideMenu();
    var h = hitTest(e.point.x, e.point.y);
    if (h) {
      if (h.cluster) {
        var lat = 0, lon = 0;
        h.cluster.forEach(function (s) { lat += s.lat; lon += s.lon; });
        lat /= h.cluster.length; lon /= h.cluster.length;
        map.flyTo({ center: [toDisp(lat, lon)[1], toDisp(lat, lon)[0]], zoom: Math.min(15, map.getZoom() + 2) });
      } else if (h.call) {
        selectStation(h.call, false);
      }
      return;
    }
    selected = selected;
    var w = fromDisp(e.lngLat.lat, e.lngLat.lng);
    post({ type: 'mapclick', lat: w[0], lng: w[1] });
  }

  function onMouseMove(e) {
    if (!map) return;
    var h = hitTest(e.point.x, e.point.y);
    var call = h && h.call ? h.call : null;
    if (hovered && hovered.call === call) { drawTooltip(); return; }
    hovered = call ? stations.get(call) : null;
    map.getCanvas().style.cursor = h ? 'pointer' : '';
    if (!hovered) hideTip();
    scheduleDraw();
  }

  function hideTip() { tip.style.display = 'none'; }

  function onContextMenu(e) {
    e.preventDefault();
    var w = fromDisp(e.lngLat.lat, e.lngLat.lng);
    var h = hitTest(e.point.x, e.point.y);
    var call = h && h.call ? h.call : null;
    menu.innerHTML = '';
    addItem(call ? L('台站：', 'Station: ') + call : L('地图操作', 'Map actions'), null);
    if (call) {
      addItem(L('聚焦此台站', 'Focus this station'), function () {
        selectStation(call, false);
        map.flyTo({ center: [e.lngLat.lng, e.lngLat.lat], zoom: Math.max(10, map.getZoom()) });
      });
      addItem(L('复制呼号', 'Copy callsign'), function () { post({ type: 'copy', text: call }); });
    }
    addItem(L('复制坐标', 'Copy coordinates'), function () { post({ type: 'copy', text: w[0].toFixed(5) + ', ' + w[1].toFixed(5) }); });
    addItem(L('设为中心', 'Center here'), function () {
      map.flyTo({ center: [e.lngLat.lng, e.lngLat.lat], zoom: map.getZoom() });
    });
    addItem(L('设为我的位置', 'Set as my position'), function () { post({ type: 'setmy', lat: w[0], lng: w[1] }); });
    menu.style.display = 'block';
    var x = Math.min(e.point.x, overlay.clientWidth - 180);
    var y = Math.min(e.point.y, overlay.clientHeight - 220);
    menu.style.left = Math.max(4, x) + 'px';
    menu.style.top = Math.max(4, y) + 'px';
    menu.onmouseleave = function () { };
  }

  function addItem(text, fn) {
    var d = document.createElement('div');
    d.textContent = text;
    if (fn) d.onclick = function () { fn(); hideMenu(); };
    else { d.style.color = '#71717a'; d.style.cursor = 'default'; d.style.fontSize = '11px'; }
    menu.appendChild(d);
  }

  function hideMenu() { menu.style.display = 'none'; }
  document.addEventListener('click', function (e) {
    if (!menu.contains(e.target)) hideMenu();
  });

  // ───────────── 工具函数 ─────────────
  function roundRect(x, y, w, h, r) {
    ctx.beginPath();
    ctx.moveTo(x + r, y);
    ctx.arcTo(x + w, y, x + w, y + h, r);
    ctx.arcTo(x + w, y + h, x, y + h, r);
    ctx.arcTo(x, y + h, x, y, r);
    ctx.arcTo(x, y, x + w, y, r);
    ctx.closePath();
  }

  function statusText(s) {
    var m = {
      online: L('在线', 'Online'), moving: L('移动', 'Moving'),
      stopped: L('静止', 'Stopped'), emergency: L('紧急', 'Emergency'),
      offline: L('离线', 'Offline')
    };
    return m[s] || s;
  }

  function ageText(sec) {
    if (sec < 60) return L(sec + ' 秒前', sec + 's ago');
    if (sec < 3600) return L(Math.floor(sec / 60) + ' 分钟前', Math.floor(sec / 60) + 'm ago');
    if (sec < 86400) return L(Math.floor(sec / 3600) + ' 小时前', Math.floor(sec / 3600) + 'h ago');
    return L(Math.floor(sec / 86400) + ' 天前', Math.floor(sec / 86400) + 'd ago');
  }

  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;');
  }

  function haversine(lat1, lon1, lat2, lon2) {
    var R = 6371.0088, r = Math.PI / 180;
    var dLat = (lat2 - lat1) * r, dLon = (lon2 - lon1) * r;
    var a = Math.sin(dLat / 2) * Math.sin(dLat / 2) +
      Math.cos(lat1 * r) * Math.cos(lat2 * r) * Math.sin(dLon / 2) * Math.sin(dLon / 2);
    return 2 * R * Math.asin(Math.min(1, Math.sqrt(a)));
  }

  function destination(lat, lon, bearing, km) {
    var R = 6371.0088, d = km / R, b = bearing * Math.PI / 180;
    var p1 = lat * Math.PI / 180, l1 = lon * Math.PI / 180;
    var p2 = Math.asin(Math.sin(p1) * Math.cos(d) + Math.cos(p1) * Math.sin(d) * Math.cos(b));
    var l2 = l1 + Math.atan2(Math.sin(b) * Math.sin(d) * Math.cos(p1), Math.cos(d) - Math.sin(p1) * Math.sin(p2));
    return [p2 * 180 / Math.PI, l2 * 180 / Math.PI];
  }

  // 修正 drawTooltip 中未定义的 hov 引用
  drawTooltip = function () {
    if (!hovered) return;
    var s = hovered;
    var d = toDisp(s.lat, s.lon);
    var p = map.project([d[1], d[0]]);
    tip.style.display = 'block';
    var dist = myPos ? haversine(myPos.lat, myPos.lon, s.lat, s.lon) : null;
    var html = '<div class="c">' + esc(s.call) + '</div>' +
      '<div class="m">' + esc(s.type || '') + ' · ' + esc(statusText(s.status)) +
      (dist != null ? ' · ' + (dist < 1 ? Math.round(dist * 1000) + ' m' : dist.toFixed(1) + ' km') : '') + '</div>';
    if (s.comment) html += '<div class="m">' + esc(s.comment) + '</div>';
    if (s.speed != null) html += '<div class="m">' + Math.round(s.speed) + ' km/h' + (s.alt != null ? ' · ' + Math.round(s.alt) + ' m' : '') + '</div>';
    if (s.age != null) html += '<div class="m">' + ageText(s.age) + '</div>';
    tip.innerHTML = html;
    var left = p.x + 16, top = p.y - 10;
    if (left + 330 > overlay.clientWidth) left = p.x - 336;
    if (top + 90 > overlay.clientHeight) top = overlay.clientHeight - 96;
    tip.style.left = Math.max(4, left) + 'px';
    tip.style.top = Math.max(4, top) + 'px';
    tip.style.display = 'block';
  };

  // ───────────── 侧栏 UI ─────────────
  var uiFilter = 'all';
  var uiSearch = '';
  var uiSort = 'heard';
  var uiFollow = true;
  var listEl, searchEl, shownEl, statInline, detailEl, toastEl;

  function applyLanguage() {
    var en = lang === 'en-US';
    document.documentElement.lang = en ? 'en' : 'zh-CN';
    document.querySelectorAll('[data-en]').forEach(function (el) {
      if (!el.dataset.zh) el.dataset.zh = el.textContent;
      el.textContent = en ? el.dataset.en : el.dataset.zh;
    });
    document.querySelectorAll('[data-en-placeholder]').forEach(function (el) {
      if (!el.dataset.zhPlaceholder) el.dataset.zhPlaceholder = el.getAttribute('placeholder') || '';
      el.setAttribute('placeholder', en ? (el.getAttribute('data-en-placeholder') || '') : el.dataset.zhPlaceholder);
    });
  }

  function initUI(msg) {
    listEl = document.getElementById('list');
    searchEl = document.getElementById('search');
    shownEl = document.getElementById('shown');
    statInline = document.getElementById('stat-inline');
    detailEl = document.getElementById('detail');
    toastEl = document.getElementById('toast');

    document.getElementById('styleSel').value = msg.style || 'dark';
    document.getElementById('clusterBtn').classList.toggle('on', msg.clustering !== false);
    document.getElementById('labelsBtn').classList.toggle('on', msg.labels !== false);

    document.querySelectorAll('.chip').forEach(function (c) {
      c.addEventListener('click', function () {
        uiFilter = c.getAttribute('data-f');
        document.querySelectorAll('.chip').forEach(function (x) { x.classList.remove('on'); });
        c.classList.add('on');
        renderList();
      });
    });
    searchEl.addEventListener('input', function () { uiSearch = searchEl.value.trim(); renderList(); });
    document.getElementById('styleSel').addEventListener('change', function () {
      styleName = this.value;
      datum = (STYLES[styleName] && STYLES[styleName].datum) || 'wgs84';
      if (map) { map.setStyle(makeStyle(styleName)); applyMapFilter(); }
      postOptions();
      scheduleDraw();
    });
    document.getElementById('clusterBtn').addEventListener('click', function () {
      opts.clustering = !opts.clustering;
      this.classList.toggle('on', opts.clustering);
      postOptions(); scheduleDraw();
    });
    document.getElementById('labelsBtn').addEventListener('click', function () {
      opts.labels = !opts.labels;
      this.classList.toggle('on', opts.labels);
      postOptions(); scheduleDraw();
    });
    document.getElementById('zoomIn').addEventListener('click', function () { if (map) map.zoomIn({ duration: 220 }); });
    document.getElementById('zoomOut').addEventListener('click', function () { if (map) map.zoomOut({ duration: 220 }); });
    document.getElementById('locateBtn').addEventListener('click', locate);
    document.getElementById('followBtn').addEventListener('click', function () {
      uiFollow = !uiFollow;
      this.classList.toggle('on', uiFollow);
      toast(uiFollow ? L('跟随选中台站', 'Following selection') : L('已关闭跟随', 'Follow disabled'));
    });
    document.getElementById('d-msg').addEventListener('click', function () {
      if (selected) post({ type: 'message', call: selected });
    });
    document.getElementById('d-fav').addEventListener('click', toggleFav);
    document.getElementById('d-my').addEventListener('click', function () {
      if (selected) post({ type: 'command', name: 'mystation', call: selected });
    });
    document.getElementById('d-copy').addEventListener('click', function () {
      var s = stations.get(selected);
      if (s) post({ type: 'copy', text: s.lat.toFixed(5) + ', ' + s.lon.toFixed(5) });
    });
    document.getElementById('d-fi').addEventListener('click', function () {
      if (selected) post({ type: 'command', name: 'aprsfi', call: selected });
    });
    listEl.addEventListener('click', function (e) {
      var row = e.target.closest('.row');
      if (!row) return;
      selectStation(row.getAttribute('data-call'), true, false);
    });
    listEl.addEventListener('dblclick', function (e) {
      var row = e.target.closest('.row');
      if (!row || !map) return;
      var s = stations.get(row.getAttribute('data-call'));
      if (!s) return;
      var d = toDisp(s.lat, s.lon);
      map.flyTo({ center: [d[1], d[0]], zoom: 13, duration: 600 });
    });
    renderUI();
  }

  function postOptions() {
    post({ type: 'options', style: styleName, clustering: opts.clustering, labels: opts.labels });
  }

  function applyMapFilter() {
    if (!map) return;
    var c = map.getContainer();
    c.classList.toggle('darkmap', styleName === 'dark');
    c.classList.toggle('graymap', styleName === 'light');
  }

  function toast(text) {
    if (!toastEl) return;
    toastEl.textContent = text;
    toastEl.style.opacity = '1';
    clearTimeout(toastEl._t);
    toastEl._t = setTimeout(function () { toastEl.style.opacity = '0'; }, 2000);
  }

  function locate() {
    if (myPos && map) {
      var d = toDisp(myPos.lat, myPos.lon);
      map.flyTo({ center: [d[1], d[0]], zoom: Math.max(10, map.getZoom()), duration: 650 });
      return;
    }
    if (selected) {
      var s = stations.get(selected);
      if (s) {
        var p = toDisp(s.lat, s.lon);
        map.flyTo({ center: [p[1], p[0]], zoom: 12, duration: 650 });
        return;
      }
    }
    toast(L('尚未设置本机位置', 'No position configured'));
  }

  function selectStation(call, fly, fromCSharp) {
    selected = call || null;
    if (fly && selected && uiFollow && map) {
      var s = stations.get(selected);
      if (s) {
        var d = toDisp(s.lat, s.lon);
        map.flyTo({ center: [d[1], d[0]], zoom: Math.max(10, map.getZoom()), duration: 550 });
      }
    }
    if (!fromCSharp) post({ type: 'select', call: selected });
    renderUI();
    scheduleDraw();
  }

  function closeDetail() {
    selected = null;
    post({ type: 'select', call: null });
    renderUI();
    scheduleDraw();
  }
  window.closeDetail = closeDetail;

  function toggleFav() {
    if (!selected) return;
    var s = stations.get(selected);
    if (!s) return;
    s.fav = !s.fav;
    post({ type: 'favorite', call: selected });
    renderDetail();
    renderList();
    scheduleDraw();
  }

  function distTo(s) {
    return myPos ? haversine(myPos.lat, myPos.lon, s.lat, s.lon) : null;
  }

  function renderUI() {
    updateStats();
    renderList();
    renderDetail();
  }

  function updateStats() {
    if (!statInline) return;
    var online = 0, moving = 0;
    stations.forEach(function (s) {
      if (s.status !== 'offline') online++;
      if (s.status === 'moving') moving++;
    });
    document.getElementById('s-online').textContent = online;
    document.getElementById('s-moving').textContent = moving;
    document.getElementById('s-total').textContent = L(stations.size + ' 台站', stations.size + ' stations');
    statInline.textContent = L(online + ' 在线', online + ' online');
  }

  function filtered() {
    var arr = [];
    stations.forEach(function (s) {
      if (uiFilter === 'online' && s.status === 'offline') return;
      if (uiFilter === 'moving' && s.status !== 'moving') return;
      if (uiFilter === 'fav' && !s.fav) return;
      if (uiFilter === 'locus' && !s.locus) return;
      if (uiSearch) {
        var q = uiSearch.toLowerCase();
        if ((s.call || '').toLowerCase().indexOf(q) < 0 &&
            (s.comment || '').toLowerCase().indexOf(q) < 0 &&
            (s.grid || '').toLowerCase().indexOf(q) < 0 &&
            (s.type || '').toLowerCase().indexOf(q) < 0) return;
      }
      arr.push(s);
    });
    arr.sort(function (a, b) {
      if (uiSort === 'call') return a.call.localeCompare(b.call);
      if (uiSort === 'distance') {
        var da = distTo(a), db = distTo(b);
        return (da == null ? 1e9 : da) - (db == null ? 1e9 : db);
      }
      return (a.age == null ? 1e9 : a.age) - (b.age == null ? 1e9 : b.age);
    });
    return arr;
  }

  function statusClass(s) { return s; }

  function renderList() {
    if (!listEl) return;
    var arr = filtered();
    var shown = Math.min(400, arr.length);
    var scroll = listEl.scrollTop;
    var html = '';
    for (var i = 0; i < shown; i++) {
      var s = arr[i];
      var dist = distTo(s);
      html += '<div class="row' + (selected === s.call ? ' sel' : '') + '" data-call="' + esc(s.call) + '">' +
        '<span class="dot" style="background:' + statusColor(s.status) + '"></span>' +
        '<img class="ricon" src="' + iconSrc(s) + '" />' +
        '<div class="row-main">' +
          '<div class="row-top"><span class="call">' + esc(s.call) + '</span>' +
            (s.fav ? '<span class="star">★</span>' : '') +
            (s.locus ? '<span class="tag">LOCUS</span>' : '') +
          '</div>' +
          '<div class="sub">' + esc(s.comment || '') + '</div>' +
          '<div class="meta">' + esc(s.type || '') + ' · ' + esc(s.grid || '') + '</div>' +
        '</div>' +
        '<div class="row-right"><div>' + (dist == null ? '--' : (dist < 1 ? Math.round(dist * 1000) + ' m' : dist.toFixed(1) + ' km')) + '</div>' +
          '<small>' + ageText(s.age || 0) + '</small></div>' +
      '</div>';
    }
    listEl.innerHTML = html;
    listEl.scrollTop = scroll;
    shownEl.textContent = L('显示 ' + arr.length + ' 个', 'Showing ' + arr.length);
  }

  function renderDetail() {
    if (!detailEl) return;
    var s = selected ? stations.get(selected) : null;
    if (!s) {
      detailEl.classList.add('hidden');
      return;
    }
    detailEl.classList.remove('hidden');
    var di = document.getElementById('d-icon');
    if (di) { di.src = iconSrc(s); di.style.display = ''; }
    document.getElementById('d-call').textContent = s.call + (s.fav ? '  ★' : '');
    document.getElementById('d-sub').textContent = statusText(s.status) + ' · ' + (s.type || L('其他', 'Other')) +
      (s.locus ? ' · APRSlocus' : '');
    document.getElementById('d-dist').textContent = (function () {
      var d = distTo(s);
      return d == null ? '--' : (d < 1 ? Math.round(d * 1000) + ' m' : d.toFixed(1) + ' km');
    })();
    document.getElementById('d-speed').textContent = s.speed == null ? '--' : Math.round(s.speed) + ' km/h';
    document.getElementById('d-alt').textContent = s.alt == null ? '--' : Math.round(s.alt) + ' m';
    document.getElementById('d-fav').textContent = s.fav ? L('取消收藏', 'Unfavorite') : L('收藏', 'Favorite');

    var body = '';
    body += '<div class="k">' + L('坐标', 'Coordinates') + '</div><div class="v mono">' + s.lat.toFixed(5) + ', ' + s.lon.toFixed(5) +
      (s.grid ? '   ' + esc(s.grid) : '') + '</div>';
    if (s.comment) body += '<div class="k">' + L('备注', 'Comment') + '</div><div class="v">' + esc(s.comment) + '</div>';
    if (s.path) body += '<div class="k">' + L('路径', 'Path') + '</div><div class="v mono">' + esc(s.path) + '</div>';
    if (s.tocall) body += '<div class="k">tocall</div><div class="v mono">' + esc(s.tocall) + '</div>';
    body += '<div class="k">' + L('报文', 'Packets') + '</div><div class="v">' + L((s.packets || 0) + ' 条 · ' + ageText(s.age || 0), (s.packets || 0) + ' packets · ' + ageText(s.age || 0)) + '</div>';
    document.getElementById('d-body').innerHTML = body;
  }

  // 入口
  window.addEventListener('message', function (e) { handle(e.data); });
  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.addEventListener('message', function (e) { handle(e.data); });
  }
  // 由 C# 发送 init；在此之前只报告就绪
  post({ type: 'hello' });
})();
