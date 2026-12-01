// 用法：node exportmap.js <map.js 路徑> <輸出 mapdata.json 路徑>
// 例：  node exportmap.js ../../server/map.js Assets/Resources/mapdata.json
// 改了 map.js（新增地圖、改格子、改地名）之後重新執行一次，Unity 端就會跟著更新。
const path = require('path'), fs = require('fs');
const MAP = require(path.resolve(process.argv[2] || '../../server/map.js'));
const outFile = process.argv[3] || 'Assets/Resources/mapdata.json';
const out = { regions: {}, regionsTW: {}, gems: MAP.GEMS, palette: MAP.PALETTE, levels: MAP.LEVELS, levelNames: MAP.LEVEL_NAMES,
  winAssets: MAP.WIN_ASSETS, picNames: MAP.PIC_NAMES, maps: {} };
Object.keys(MAP.REGIONS).forEach(r => { out.regions[r] = { name: MAP.REGIONS[r].name, color: MAP.REGIONS[r].color }; out.regionsTW[r] = MAP.TW.regions[r]; });
MAP.LIST.forEach(m => {
  MAP.use(m.id);
  const tiles = MAP.TILES.map(t => ({ id: t.id, name: t.name, x: t.x, y: t.y, type: t.type, region: t.region || null, price: t.price || 0, toll: t.toll || 0, gem: t.gem || null, icon: t.icon || null, sub: t.sub || null }));
  MAP.setLocale(true);  const tw = MAP.TILES.map(t => t.name);
  MAP.setLocale(false);
  tiles.forEach((t, i) => (t.nameTW = tw[i]));
  out.maps[m.id] = { id: m.id, name: m.name, desc: m.desc, bounds: m.bounds, tiles, adj: MAP.ADJ.map(a => a.slice()) };
});
fs.mkdirSync(path.dirname(outFile), { recursive: true });
fs.writeFileSync(outFile, JSON.stringify(out, null, 1));
console.log('exported', Object.keys(out.maps).join(', '), '->', outFile);
