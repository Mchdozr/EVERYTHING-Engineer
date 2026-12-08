// Bağımlılıksız, minimal ZIP/XLSX yardımcıları:
//  - readZipEntries: arşivdeki dosyaları (adı + açılmış içerik) okur
//  - replaceZipEntry: tek bir dosyanın içeriğini değiştirip arşivi yeniden yazar
// Amaç: indirilen ürün içe aktarma şablonunun örnek satırını UI-E2E- önekli değerlerle
// değiştirmek (paylaşılan veritabanında önek dışı veri oluşturmamak için).

import zlib from 'node:zlib';

const CRC_TABLE = (() => {
    const table = new Uint32Array(256);
    for (let n = 0; n < 256; n += 1) {
        let c = n;
        for (let k = 0; k < 8; k += 1) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
        table[n] = c >>> 0;
    }
    return table;
})();

export function crc32(buf) {
    let c = 0xffffffff;
    for (let i = 0; i < buf.length; i += 1) c = CRC_TABLE[(c ^ buf[i]) & 0xff] ^ (c >>> 8);
    return (c ^ 0xffffffff) >>> 0;
}

function findEocd(buf) {
    for (let i = buf.length - 22; i >= Math.max(0, buf.length - 65557); i -= 1) {
        if (buf.readUInt32LE(i) === 0x06054b50) return i;
    }
    throw new Error('ZIP: EOCD bulunamadı (geçerli bir xlsx değil)');
}

function parseCentralDirectory(buf) {
    const eocd = findEocd(buf);
    const total = buf.readUInt16LE(eocd + 10);
    let p = buf.readUInt32LE(eocd + 16);
    const entries = [];
    for (let i = 0; i < total; i += 1) {
        if (buf.readUInt32LE(p) !== 0x02014b50) throw new Error('ZIP: bozuk merkez dizin');
        const e = {
            versionMadeBy: buf.readUInt16LE(p + 4),
            versionNeeded: buf.readUInt16LE(p + 6),
            flags: buf.readUInt16LE(p + 8),
            method: buf.readUInt16LE(p + 10),
            time: buf.readUInt16LE(p + 12),
            date: buf.readUInt16LE(p + 14),
            crc: buf.readUInt32LE(p + 16),
            compSize: buf.readUInt32LE(p + 20),
            size: buf.readUInt32LE(p + 24),
            nameLen: buf.readUInt16LE(p + 28),
            extraLen: buf.readUInt16LE(p + 30),
            commentLen: buf.readUInt16LE(p + 32),
            internalAttr: buf.readUInt16LE(p + 36),
            externalAttr: buf.readUInt32LE(p + 38),
            localOffset: buf.readUInt32LE(p + 42),
        };
        e.name = buf.subarray(p + 46, p + 46 + e.nameLen).toString('utf8');
        const lh = e.localOffset;
        if (buf.readUInt32LE(lh) !== 0x04034b50) throw new Error('ZIP: bozuk yerel başlık');
        const dataStart = lh + 30 + buf.readUInt16LE(lh + 26) + buf.readUInt16LE(lh + 28);
        e.compressed = buf.subarray(dataStart, dataStart + e.compSize);
        entries.push(e);
        p += 46 + e.nameLen + e.extraLen + e.commentLen;
    }
    return entries;
}

function inflate(e) {
    if (e.method === 0) return Buffer.from(e.compressed);
    if (e.method === 8) return zlib.inflateRawSync(e.compressed);
    throw new Error(`ZIP: desteklenmeyen sıkıştırma yöntemi ${e.method} (${e.name})`);
}

/** { [name]: Buffer } */
export function readZipEntries(buf) {
    const out = {};
    for (const e of parseCentralDirectory(buf)) out[e.name] = inflate(e);
    return out;
}

/** Bir girdinin içeriğini değiştirip yeni ZIP buffer'ı döner (diğer girdiler aynen kopyalanır). */
export function replaceZipEntry(buf, entryName, newContent) {
    const entries = parseCentralDirectory(buf);
    if (!entries.some((e) => e.name === entryName)) throw new Error(`ZIP: girdi yok: ${entryName}`);
    const locals = [];
    const centrals = [];
    let offset = 0;
    for (const e of entries) {
        let { method, crc, compSize, size, compressed } = e;
        if (e.name === entryName) {
            const raw = Buffer.from(newContent);
            compressed = zlib.deflateRawSync(raw);
            method = 8;
            crc = crc32(raw);
            compSize = compressed.length;
            size = raw.length;
        }
        const name = Buffer.from(e.name, 'utf8');
        const flags = e.flags & ~0x0008; // veri tanımlayıcı (data descriptor) kullanılmıyor
        const lh = Buffer.alloc(30);
        lh.writeUInt32LE(0x04034b50, 0);
        lh.writeUInt16LE(e.versionNeeded, 4);
        lh.writeUInt16LE(flags, 6);
        lh.writeUInt16LE(method, 8);
        lh.writeUInt16LE(e.time, 10);
        lh.writeUInt16LE(e.date, 12);
        lh.writeUInt32LE(crc, 14);
        lh.writeUInt32LE(compSize, 18);
        lh.writeUInt32LE(size, 22);
        lh.writeUInt16LE(name.length, 26);
        lh.writeUInt16LE(0, 28);
        locals.push(lh, name, compressed);

        const ch = Buffer.alloc(46);
        ch.writeUInt32LE(0x02014b50, 0);
        ch.writeUInt16LE(e.versionMadeBy, 4);
        ch.writeUInt16LE(e.versionNeeded, 6);
        ch.writeUInt16LE(flags, 8);
        ch.writeUInt16LE(method, 10);
        ch.writeUInt16LE(e.time, 12);
        ch.writeUInt16LE(e.date, 14);
        ch.writeUInt32LE(crc, 16);
        ch.writeUInt32LE(compSize, 20);
        ch.writeUInt32LE(size, 24);
        ch.writeUInt16LE(name.length, 28);
        ch.writeUInt16LE(0, 30);
        ch.writeUInt16LE(0, 32);
        ch.writeUInt16LE(0, 34);
        ch.writeUInt16LE(e.internalAttr, 36);
        ch.writeUInt32LE(e.externalAttr, 38);
        ch.writeUInt32LE(offset, 42);
        centrals.push(ch, name);
        offset += lh.length + name.length + compressed.length;
    }
    const cd = Buffer.concat(centrals);
    const eocd = Buffer.alloc(22);
    eocd.writeUInt32LE(0x06054b50, 0);
    eocd.writeUInt16LE(entries.length, 8);
    eocd.writeUInt16LE(entries.length, 10);
    eocd.writeUInt32LE(cd.length, 12);
    eocd.writeUInt32LE(offset, 16);
    return Buffer.concat([...locals, cd, eocd]);
}

/** sharedStrings.xml içindeki <t> metinleri. */
export function sharedStrings(entries) {
    const xml = (entries['xl/sharedStrings.xml'] || Buffer.alloc(0)).toString('utf8');
    return [...xml.matchAll(/<(?:\w+:)?t(?:\s[^>]*)?>([^<]*)<\/(?:\w+:)?t>/g)].map((m) => m[1]);
}

function xmlEscape(s) {
    return String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
}

/** sharedStrings.xml içinde birebir metin değişimi yapılmış yeni xlsx buffer'ı. */
export function patchSharedStrings(buf, replacements) {
    const entries = readZipEntries(buf);
    let xml = entries['xl/sharedStrings.xml'].toString('utf8');
    for (const [from, to] of Object.entries(replacements)) {
        const re = new RegExp(`(<(?:\\w+:)?t(?:\\s[^>]*)?>)${from.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}(</(?:\\w+:)?t>)`, 'g');
        if (!re.test(xml)) throw new Error(`Şablonda beklenen metin yok: ${from}`);
        xml = xml.replace(re, `$1${xmlEscape(to)}$2`);
    }
    return replaceZipEntry(buf, 'xl/sharedStrings.xml', Buffer.from(xml, 'utf8'));
}
