// Makes src/data/scores.json: what magazines gave to games, by console and by the article that describes the game.
//   node tools/scores.js <checkout of github.com/libretro/libretro-database>
// The scores are from its folder metadat/magazine, CC BY-SA 4.0.
const fs = require('fs'), path = require('path'), zlib = require('zlib');
const [, , db] = process.argv, here = path.join(__dirname, '../src/data');
const systems = { snes: 'Nintendo - Super Nintendo Entertainment System', n64: 'Nintendo - Nintendo 64', psx: 'Sony - PlayStation' };
const found = {};
for (const [id, name] of Object.entries(systems)) {
    const facts = JSON.parse(zlib.gunzipSync(fs.readFileSync(path.join(here, id + '.json.gz'))));
    for (const [folder, magazine, of] of [['edge', 'Edge', 10], ['famitsu', 'Famitsu', 40]]) {
        const file = path.join(db, 'metadat/magazine', folder, name + '.dat');
        if (!fs.existsSync(file)) continue;
        for (const game of fs.readFileSync(file, 'utf8').split(/\ngame \(/).slice(1)) {
            const score = game.match(/_rating (\d+)/), rom = game.match(/crc ([0-9A-F]{8})/i) ?? game.match(/serial "([^"]+)"/);
            const text = score && rom && facts.games[rom[1].toUpperCase()]?.t;
            if (text == null) continue;
            const key = id + ' ' + facts.texts[text][0], said = score[1] + '/' + of + ' in ' + magazine;
            if (!(found[key] ??= []).includes(said)) found[key].push(said);
        }
    }
}
fs.writeFileSync(path.join(here, 'scores.json'), JSON.stringify(Object.fromEntries(Object.entries(found).sort()), null, 1) + '\n');
console.log(Object.keys(found).length + ' games');
